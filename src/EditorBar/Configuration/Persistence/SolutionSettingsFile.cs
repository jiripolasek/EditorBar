// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Threading;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class SolutionSettingsFile(string path)
{
    internal string FilePath { get; } = path;

    internal string? Original { get; } = FileConfigurationStore.ReadOptional(path, path + ".lock");

    internal static string? GetPath(string? solutionPath, string name)
    {
        if (string.IsNullOrWhiteSpace(solutionPath) || !Path.IsPathRooted(solutionPath))
        {
            return null;
        }

        var extension = Path.GetExtension(solutionPath);
        if (!string.Equals(extension, ".sln", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".slnx", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".slnf", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Path.Combine(Path.GetDirectoryName(solutionPath)!, ".vs", "EditorBar", Path.GetFileName(solutionPath) + "." + name + ".json");
    }

    internal void Save(string json)
    {
        using var lease = this.AcquireWriteLock();
        this.Write(json);
    }

    internal async Task SaveAsync(string json, Func<Task> saveRelatedSettings)
    {
        using var lease = this.AcquireWriteLock();
        this.RequireUnchanged();
        await saveRelatedSettings().ConfigureAwait(false);
        this.Write(json);
    }

    internal static FileStream CreateLock(string path, Action<int> wait)
    {
        const int accessDenied = unchecked((int)0x80070005);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (UnauthorizedAccessException exception) when (exception.HResult == accessDenied && attempt < 4)
            {
                // Windows can deny CreateNew while the old lock is no longer visible to File.Exists.
                wait(5 << attempt);
            }
        }
    }

    private FileStream AcquireWriteLock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this.FilePath)!);
        return CreateLock(this.FilePath + ".lock", Thread.Sleep);
    }

    private void RequireUnchanged()
    {
        if (FileConfigurationStore.ReadOptional(this.FilePath) != this.Original)
        {
            throw new IOException("The solution settings have changed. Reopen the dialog before saving.");
        }
    }

    private void Write(string json)
    {
        this.RequireUnchanged();
        FileConfigurationStore.WriteFile(this.FilePath, json, this.Original == null ? null : this.RequireUnchanged);
    }
}
