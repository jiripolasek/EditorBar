// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Text;

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class GitRepository
{
    private const string BranchPrefix = "ref: refs/heads/";

    private GitRepository(string root, string filePath, string gitDirectory, string head)
    {
        this.GitDirectory = gitDirectory;
        this.Root = root;
        this.FilePath = filePath;
        this.HasFile = File.Exists(filePath);
        this.RelativePath = filePath.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
        this.BranchName = head.StartsWith(BranchPrefix, StringComparison.Ordinal) ? head.Substring(BranchPrefix.Length) : null;
        this.DetachedCommit = this.BranchName == null ? head : null;
        this.Revision = this.BranchName ?? $"Detached HEAD ({head.Substring(0, 8)})";
    }

    public string Root { get; }

    public string Revision { get; }

    public bool HasFile { get; }

    public bool IsFileMissing => this.RelativePath.Length != 0 && !this.HasFile;

    internal string FilePath { get; }

    internal string GitDirectory { get; }

    public bool IsMain => string.Equals(this.GitDirectory, Path.Combine(this.Root, ".git"), StringComparison.OrdinalIgnoreCase);

    internal string RelativePath { get; }

    internal string? BranchName { get; }

    internal string? DetachedCommit { get; }

    internal static Task<GitRepository?> FindWorkspaceAsync(string? path) => Task.Run(() => Find(path, workspace: true));

    internal static Task<GitRepository?> FindAsync(string? filePath) => Task.Run(() => Find(filePath));

    internal Task<IReadOnlyList<GitRepository>> GetOtherWorktreesAsync() => Task.Run(this.GetOtherWorktrees);

    internal static GitRepository? Find(string? filePath, bool workspace = false)
    {
        if (filePath == null || !IsLocalPath(filePath))
        {
            return null;
        }

        try
        {
            var fullPath = Path.GetFullPath(filePath);
            var start = Directory.Exists(fullPath) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath).Directory;
            for (var directory = start; directory != null; directory = directory.Parent)
            {
                var gitDirectory = Path.Combine(directory.FullName, ".git");
                if (File.Exists(gitDirectory))
                {
                    // Worktrees and submodules can point to metadata outside the working tree.
                    const string prefix = "gitdir: ";
                    var pointer = ReadMetadata(gitDirectory);
                    if (!pointer.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return null;
                    }

                    gitDirectory = ResolvePath(directory.FullName, pointer.Substring(prefix.Length));
                }
                else if (!Directory.Exists(gitDirectory))
                {
                    continue;
                }

                var head = ReadMetadata(Path.Combine(gitDirectory, "HEAD"));
                var onBranch = head.StartsWith(BranchPrefix, StringComparison.Ordinal) && head.Length > BranchPrefix.Length;
                return onBranch || (head.Length is 40 or 64 && head.All(Uri.IsHexDigit))
                    ? new GitRepository(directory.FullName, workspace ? directory.FullName : fullPath, gitDirectory, head)
                    : null;
            }
        }
        catch (Exception ex) when (IsMetadataError(ex))
        {
            return null;
        }

        return null;
    }

    internal string GetCommonDirectory()
    {
        var commonFile = Path.Combine(this.GitDirectory, "commondir");
        return File.Exists(commonFile)
            ? ResolvePath(this.GitDirectory, ReadMetadata(commonFile))
            : this.GitDirectory;
    }

    internal IReadOnlyList<GitRepository> GetOtherWorktrees()
    {
        var result = new List<GitRepository>();
        try
        {
            var common = this.GetCommonDirectory();
            if (string.Equals(Path.GetFileName(common), ".git", StringComparison.OrdinalIgnoreCase))
            {
                AddWorktree(common, common);
            }

            var registrations = Path.Combine(common, "worktrees");
            if (Directory.Exists(registrations))
            {
                foreach (var registration in Directory.EnumerateDirectories(registrations))
                {
                    try
                    {
                        var marker = ResolvePath(registration, ReadMetadata(Path.Combine(registration, "gitdir")));
                        AddWorktree(marker, registration);
                    }
                    catch (Exception ex) when (IsMetadataError(ex))
                    {
                        // One stale registration must not hide the other worktrees.
                    }
                }
            }
        }
        catch (Exception ex) when (IsMetadataError(ex))
        {
            // Return any accessible worktrees if enumeration was interrupted.
        }

        return result.OrderByDescending(item => item.IsMain)
            .ThenBy(item => item.Revision, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Root, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        void AddWorktree(string marker, string expectedDirectory)
        {
            if (!string.Equals(Path.GetFileName(marker), ".git", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(expectedDirectory, this.GitDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var root = Path.GetDirectoryName(marker)!;
            var worktree = Find(Path.Combine(root, this.RelativePath));

            // The folder may have been reused since Git registered it.
            if (worktree != null && string.Equals(worktree.Root, root, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(worktree.GitDirectory, expectedDirectory, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(worktree);
            }
        }
    }

    private static string ResolvePath(string directory, string target)
    {
        if (target.Length == 0 || (Path.IsPathRooted(target) && !IsLocalPath(target)))
        {
            throw new InvalidDataException("Expected a local Git path.");
        }

        return Path.GetFullPath(Path.Combine(directory, target));
    }

    private static bool IsMetadataError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool IsLocalPath(string path) =>
        path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';

    private static string ReadMetadata(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[4096];
        var count = reader.ReadBlock(buffer, 0, buffer.Length);
        var value = new string(buffer, 0, count).TrimEnd('\r', '\n');
        return count == buffer.Length || value.Any(char.IsControl) ? string.Empty : value;
    }
}
