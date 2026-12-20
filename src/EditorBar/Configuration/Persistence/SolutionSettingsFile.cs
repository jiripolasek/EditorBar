// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class SolutionSettingsFile(string path)
{
    internal string FilePath { get; } = path;

    internal string? Original { get; } = FileConfigurationStore.ReadOptional(path);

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
        Directory.CreateDirectory(Path.GetDirectoryName(this.FilePath)!);
        using var lease = new FileStream(
            this.FilePath + ".lock", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        if (FileConfigurationStore.ReadOptional(this.FilePath) != this.Original)
        {
            throw new IOException("The solution settings have changed. Reopen the dialog before saving.");
        }

        FileConfigurationStore.WritePortableFile(this.FilePath, json);
    }
}
