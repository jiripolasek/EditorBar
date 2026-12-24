// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Immutable generations with an atomic current marker. The host supplies an installation-local directory, never a roaming directory.
/// </summary>
internal sealed class FileConfigurationStore : IConfigurationStore
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private static readonly int[] ReplaceDelays = [5, 15, 40];
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string _directory;

    internal FileConfigurationStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory))
        {
            throw new ArgumentException("An absolute, installation-local configuration directory is required.", nameof(directory));
        }

        this._directory = Path.GetFullPath(directory);
    }

    public IDisposable AcquireWriteLock()
    {
        Directory.CreateDirectory(this._directory);

        // Keep the original filename so migration and ordinary saves in every instance share one lease.
        // No stale-lock deletion: process exit releases the handle.
        return new FileStream(Path.Combine(this._directory, "migration.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public string? ReadCommit() => ReadOptional(Path.Combine(this._directory, "current.json"));

    public string? ReadLegacyBackup() => ReadOptional(Path.Combine(this._directory, "legacy-backup.json"));

    public void WriteLegacyBackup(string contents)
    {
        if (this.ReadCommit() != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        WriteNewFile(Path.Combine(this._directory, "legacy-backup.json"), contents);
    }

    public void ReplaceLegacyBackup(string expectedContents, string contents)
    {
        var path = Path.Combine(this._directory, "legacy-backup.json");

        void CheckBackup()
        {
            if (this.ReadCommit() != null)
            {
                throw new InvalidOperationException("A committed migration backup is immutable.");
            }

            ConfigurationStoreReader.RequireEqual(ReadOptional(path), expectedContents);
        }

        CheckBackup();
        WriteFile(path, contents, CheckBackup);
    }

    public string ReadDocument(string generation, ConfigurationScope scope) => ReadText(this.DocumentPath(generation, scope));

    public void WriteDocument(string generation, ConfigurationScope scope, string contents)
    {
        var path = this.DocumentPath(generation, scope);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteNewFile(path, contents);
    }

    public bool HasCommitHistory()
    {
        try
        {
            using var files = Directory.EnumerateFiles(Path.Combine(this._directory, "history")).GetEnumerator();
            return files.MoveNext();
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    public void CreateCommit(string contents)
    {
        var current = ConfigurationJsonSerializer.DeserializeCommit(contents);
        WriteNewFile(Path.Combine(this._directory, "current.json"), contents);
        this.TryPruneRetainedState(null, current.Generation);
    }

    public void ReplaceCommit(string expectedContents, string contents)
    {
        var previous = ConfigurationJsonSerializer.DeserializeCommit(expectedContents);
        var next = ConfigurationJsonSerializer.DeserializeCommit(contents);
        if (previous.Generation == next.Generation)
        {
            throw new InvalidDataException("A replacement must use a new configuration generation.");
        }

        ConfigurationStoreReader.RequireEqual(this.ReadCommit(), expectedContents);
        var historyDirectory = Path.Combine(this._directory, "history");
        Directory.CreateDirectory(historyDirectory);
        var historyPath = Path.Combine(historyDirectory, previous.Generation + ".json");
        var saved = ReadOptional(historyPath);
        if (saved == null)
        {
            WriteNewFile(historyPath, expectedContents);
        }

        // A prior interrupted replacement can have archived this head already. Never overwrite a different archive.
        ConfigurationStoreReader.RequireEqual(ReadOptional(historyPath), expectedContents);
        string? obsoleteBackup = null;
        if (previous.PortableHash != next.PortableHash)
        {
            // Key the backup by the new hash so a failed commit cannot erase the active recovery copy.
            var portable = this.ReadDocument(previous.Generation, ConfigurationScope.Portable);
            ConfigurationStoreReader.RequireEqual(ConfigurationContentHash.Compute(portable), previous.PortableHash);
            var backup = Path.Combine(historyDirectory, "before-" + next.PortableHash + ".editorbar.json");
            WritePortableFile(backup, portable);
            ConfigurationStoreReader.RequireEqual(ReadOptional(backup), portable);
            obsoleteBackup = Path.Combine(historyDirectory, "before-" + previous.PortableHash + ".editorbar.json");
        }

        WriteFile(
            Path.Combine(this._directory, "current.json"),
            contents,
            () => ConfigurationStoreReader.RequireEqual(this.ReadCommit(), expectedContents));
        this.TryPruneRetainedState(previous.Generation, next.Generation, obsoleteBackup);
    }

    internal static FileStream OpenRead(string path, FileShare share = FileShare.Read | FileShare.Delete)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return File.Open(path, FileMode.Open, FileAccess.Read, share);
            }
            catch (IOException exception) when (exception.HResult == SharingViolation && attempt < 10)
            {
                // A replacement may hold the incoming file exclusively for a moment.
                Thread.Sleep(Math.Min(1 << attempt, 8));
            }
        }
    }

    internal static string? ReadOptional(string path, string? writerLock = null)
    {
        const int maxRetries = 10;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return ReadText(path);
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            catch (FileNotFoundException)
            {
                // A solution reader can see a brief gap while another window replaces the file.
                if (writerLock == null || (!File.Exists(writerLock) && !File.Exists(path)))
                {
                    return null;
                }

                if (attempt == maxRetries)
                {
                    throw;
                }
            }

            // Check between successive saves, with at most 63 ms of delays.
            Thread.Sleep(Math.Min(1 << attempt, 8));
        }
    }

    internal static void WritePortableFile(string path, string contents)
    {
        if (!File.Exists(path))
        {
            WriteNewFile(path, contents);
            return;
        }

        // A user-selected export destination can contain arbitrary bytes.
        var original = FileHash(path);
        WriteFile(path, contents, () => ConfigurationStoreReader.RequireEqual(FileHash(path), original));
    }

    internal static void ReplaceWithRetry(Action replace, Action revalidate)
    {
        const int unableToRemoveReplaced = unchecked((int)0x80070497);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                replace();
                return;
            }
            catch (IOException exception) when (attempt < ReplaceDelays.Length && exception.HResult is SharingViolation or unableToRemoveReplaced)
            {
                // Only retry failures that leave both names intact.
                Thread.Sleep(ReplaceDelays[attempt]);
                revalidate();
            }
        }
    }

    internal static void WriteFile(string path, string contents, Action? revalidate)
    {
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var ownsTemporaryFile = false;
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                ownsTemporaryFile = true;
                var bytes = Utf8.GetBytes(contents);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (revalidate == null)
            {
                File.Move(temporaryPath, path);
            }
            else
            {
                ReplaceWithRetry(() => File.Replace(temporaryPath, path, null), revalidate);
            }

            ownsTemporaryFile = false;
        }
        finally
        {
            try
            {
                if (ownsTemporaryFile)
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (IOException)
            {
                // An orphaned temporary file is harmless and never treated as committed data.
            }
            catch (UnauthorizedAccessException)
            {
                // Do not mask the original operation failure with cleanup failure.
            }
        }
    }

    private static void WriteNewFile(string path, string contents) => WriteFile(path, contents, revalidate: null);

    private static string ReadText(string path)
    {
        using var stream = OpenRead(path);
        using var reader = new StreamReader(stream, Utf8);
        return reader.ReadToEnd();
    }

    private static string FileHash(string path)
    {
        using var stream = OpenRead(path, FileShare.ReadWrite | FileShare.Delete);
        using var hash = SHA256.Create();
        return Convert.ToBase64String(hash.ComputeHash(stream));
    }

    private string DocumentPath(string generation, ConfigurationScope scope)
    {
        ConfigurationJsonSerializer.ValidateGeneration(generation);
        var name = scope switch
        {
            ConfigurationScope.Portable => "portable.json",
            ConfigurationScope.Machine => "machine.json",
            ConfigurationScope.ApplicationState => "state.json",
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        return Path.Combine(this._directory, "generations", generation, name);
    }

    private void TryPruneRetainedState(string? previousGeneration, string currentGeneration, string? obsoleteBackup = null)
    {
        try
        {
            this.PruneHistory(previousGeneration);
            this.PruneGenerations(previousGeneration, currentGeneration);
            if (obsoleteBackup != null)
            {
                File.Delete(obsoleteBackup);
            }
        }
        catch (IOException)
        {
            // Retention cleanup is not part of the commit boundary. A later save retries it.
        }
        catch (UnauthorizedAccessException)
        {
            // A confirmed configuration must remain usable even when obsolete files cannot be removed.
        }
    }

    private void PruneHistory(string? previousGeneration)
    {
        var historyDirectory = Path.Combine(this._directory, "history");
        if (!Directory.Exists(historyDirectory))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(historyDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            var generation = Path.GetFileNameWithoutExtension(path);
            if (Guid.TryParseExact(generation, "N", out _) &&
                !string.Equals(generation, previousGeneration, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
            }
        }
    }

    private void PruneGenerations(string? previousGeneration, string currentGeneration)
    {
        var generationsDirectory = Path.GetFullPath(Path.Combine(this._directory, "generations"));
        if (!Directory.Exists(generationsDirectory))
        {
            return;
        }

        var childPrefix = generationsDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var path in Directory.EnumerateDirectories(generationsDirectory, "*", SearchOption.TopDirectoryOnly))
        {
            var generation = Path.GetFileName(path);
            if (!Guid.TryParseExact(generation, "N", out _) ||
                string.Equals(generation, currentGeneration, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(generation, previousGeneration, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var resolved = Path.GetFullPath(path);
            if (!resolved.StartsWith(childPrefix, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetDirectoryName(resolved), generationsDirectory, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("A configuration generation resolved outside the generation directory.");
            }

            var attributes = File.GetAttributes(resolved);
            Directory.Delete(resolved, recursive: (attributes & FileAttributes.ReparsePoint) == 0);
        }
    }
}
