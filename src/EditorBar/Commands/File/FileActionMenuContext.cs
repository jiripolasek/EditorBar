// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using Microsoft.VisualStudio.Text;

namespace JPSoftworks.EditorBar.Commands;

[MenuId(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileActionMenu)]
internal sealed record FileActionMenuContext(ITextDocument? CurrentDocument, string? FilePath) : MenuContext
{
    public FileActionMenuContext(ITextDocument? currentDocument)
        : this(currentDocument, currentDocument?.FilePath)
    {
    }

    public FileActionMenuContext(string? filePath)
        : this(null, filePath)
    {
    }

    internal FileActionMenuContext(GitRepository repository, Point? menuLocation)
        : this(repository.FilePath)
    {
        this.Repository = repository;
        this.ScreenLocation = menuLocation;
        this.IsGitMenu = true;
    }

    private bool IsGitMenu { get; }

    public override MenuId MenuId => this.IsGitMenu
        ? new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarGitContextMenu)
        : base.MenuId;

    public override Point? ScreenLocation { get; }

    public string? TargetFilePath => this.CurrentDocument?.FilePath ?? this.FilePath;

    internal GitRepository? Repository { get; private set; }

    public override async Task PrepareAsync()
    {
        if (this.IsGitMenu)
        {
            return;
        }

        // A slow disk should not hold up the other file actions.
        var lookup = GitRepository.FindAsync(this.TargetFilePath);
        this.Repository = await Task.WhenAny(lookup, Task.Delay(150)) == lookup ? await lookup : null;
    }

    public override bool Validate()
    {
        return !string.IsNullOrWhiteSpace(this.TargetFilePath);
    }
}
