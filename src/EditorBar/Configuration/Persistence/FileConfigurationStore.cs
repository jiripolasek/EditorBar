// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Text;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Immutable generations with an atomic current marker. The host supplies an installation-local directory, never a roaming directory.
/// </summary>
internal sealed class FileConfigurationStore : IConfigurationStore
{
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
        if (this.ReadCommit() != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        var path = Path.Combine(this._directory, "legacy-backup.json");
        ConfigurationStoreReader.RequireEqual(ReadOptional(path), expectedContents);
        WriteFile(path, contents, replace: true);
    }

    public string ReadDocument(string generation, ConfigurationScope scope) => File.ReadAllText(this.DocumentPath(generation, scope), Utf8);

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

        WriteFile(Path.Combine(this._directory, "current.json"), contents, replace: true);
        this.TryPruneRetainedState(previous.Generation, next.Generation, obsoleteBackup);
    }

    internal static string? ReadOptional(string path)
    {
        // File.Exists would turn access/IO errors into false, incorrectly treating damaged settings as a fresh install.
        try
        {
            return File.ReadAllText(path, Utf8);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    internal static void WritePortableFile(string path, string contents) => WriteFile(path, contents, replace: File.Exists(path));

    private static void WriteNewFile(string path, string contents) => WriteFile(path, contents, replace: false);

    private static void WriteFile(string path, string contents, bool replace)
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

            if (replace)
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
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
