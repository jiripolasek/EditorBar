// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Text;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Append-only migration storage. The host must supply an installation-local directory, never a roaming/export directory.
/// Same-directory temporary files and a final create-only rename keep partial writes invisible.
/// </summary>
internal sealed class FileConfigurationMigrationStore : IConfigurationMigrationStore
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string _directory;

    internal FileConfigurationMigrationStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory))
        {
            throw new ArgumentException("An absolute, installation-local configuration directory is required.", nameof(directory));
        }

        this._directory = Path.GetFullPath(directory);
    }

    public IDisposable AcquireMigrationLock()
    {
        Directory.CreateDirectory(this._directory);

        // No stale-lock deletion: process exit releases the handle, and the same file can then be opened again.
        return new FileStream(Path.Combine(this._directory, "migration.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public string? ReadCommit() => ReadOptional(Path.Combine(this._directory, "current.json"));

    public string? ReadLegacyBackup() => ReadOptional(Path.Combine(this._directory, "legacy-backup.json"));

    public void WriteLegacyBackup(string contents) => WriteNewFile(Path.Combine(this._directory, "legacy-backup.json"), contents);

    public string ReadDocument(string generation, ConfigurationScope scope) => File.ReadAllText(this.DocumentPath(generation, scope), Utf8);

    public void WriteDocument(string generation, ConfigurationScope scope, string contents)
    {
        var path = this.DocumentPath(generation, scope);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteNewFile(path, contents);
    }

    public void WriteCommit(string contents) => WriteNewFile(Path.Combine(this._directory, "current.json"), contents);

    private static string? ReadOptional(string path)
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

    private static void WriteNewFile(string path, string contents)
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

            // No overwrite overload: backups and the first committed generation are immutable.
            File.Move(temporaryPath, path);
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
}
