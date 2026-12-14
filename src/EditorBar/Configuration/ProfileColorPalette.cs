// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Drawing;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Performs complete immutable-style transformations over an Editor Bar color palette.
/// </summary>
internal static class ProfileColorPalette
{
    internal static Color Get(EditorBarColorSet colors, ProfileColorField field)
    {
        if (colors == null)
        {
            throw new ArgumentNullException(nameof(colors));
        }

        return field switch
        {
            ProfileColorField.SolutionBackground => colors.SolutionBackground,
            ProfileColorField.SolutionForeground => colors.SolutionForeground,
            ProfileColorField.NonSolutionRootBackground => colors.NonSolutionRootBackground,
            ProfileColorField.NonSolutionRootForeground => colors.NonSolutionRootForeground,
            ProfileColorField.ProjectBackground => colors.ProjectBackground,
            ProfileColorField.ProjectForeground => colors.ProjectForeground,
            ProfileColorField.SolutionFolderBackground => colors.SolutionFolderBackground,
            ProfileColorField.SolutionFolderForeground => colors.SolutionFolderForeground,
            ProfileColorField.ParentFolderBackground => colors.ParentFolderBackground,
            ProfileColorField.ParentFolderForeground => colors.ParentFolderForeground,
            ProfileColorField.ProjectFoldersBackground => colors.ProjectFoldersBackground,
            ProfileColorField.ProjectFoldersForeground => colors.ProjectFoldersForeground,
            ProfileColorField.FileBreadcrumbBackground => colors.FileBreadcrumbBackground,
            ProfileColorField.FileBreadcrumbForeground => colors.FileBreadcrumbForeground,
            ProfileColorField.StructureBreadcrumbBackground => colors.StructureBreadcrumbBackground,
            ProfileColorField.StructureBreadcrumbForeground => colors.StructureBreadcrumbForeground,
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
    }

    internal static EditorBarColorSet Set(EditorBarColorSet colors, ProfileColorField field, Color value)
    {
        _ = Get(colors, field);
        return new EditorBarColorSet
        {
            SolutionBackground = field == ProfileColorField.SolutionBackground ? value : colors.SolutionBackground,
            SolutionForeground = field == ProfileColorField.SolutionForeground ? value : colors.SolutionForeground,
            NonSolutionRootBackground = field == ProfileColorField.NonSolutionRootBackground ? value : colors.NonSolutionRootBackground,
            NonSolutionRootForeground = field == ProfileColorField.NonSolutionRootForeground ? value : colors.NonSolutionRootForeground,
            ProjectBackground = field == ProfileColorField.ProjectBackground ? value : colors.ProjectBackground,
            ProjectForeground = field == ProfileColorField.ProjectForeground ? value : colors.ProjectForeground,
            SolutionFolderBackground = field == ProfileColorField.SolutionFolderBackground ? value : colors.SolutionFolderBackground,
            SolutionFolderForeground = field == ProfileColorField.SolutionFolderForeground ? value : colors.SolutionFolderForeground,
            ParentFolderBackground = field == ProfileColorField.ParentFolderBackground ? value : colors.ParentFolderBackground,
            ParentFolderForeground = field == ProfileColorField.ParentFolderForeground ? value : colors.ParentFolderForeground,
            ProjectFoldersBackground = field == ProfileColorField.ProjectFoldersBackground ? value : colors.ProjectFoldersBackground,
            ProjectFoldersForeground = field == ProfileColorField.ProjectFoldersForeground ? value : colors.ProjectFoldersForeground,
            FileBreadcrumbBackground = field == ProfileColorField.FileBreadcrumbBackground ? value : colors.FileBreadcrumbBackground,
            FileBreadcrumbForeground = field == ProfileColorField.FileBreadcrumbForeground ? value : colors.FileBreadcrumbForeground,
            StructureBreadcrumbBackground = field == ProfileColorField.StructureBreadcrumbBackground ? value : colors.StructureBreadcrumbBackground,
            StructureBreadcrumbForeground = field == ProfileColorField.StructureBreadcrumbForeground ? value : colors.StructureBreadcrumbForeground,
        };
    }

    internal static EditorBarColorSet Clone(EditorBarColorSet colors)
    {
        if (colors == null)
        {
            throw new ArgumentNullException(nameof(colors));
        }

        return new EditorBarColorSet
        {
            SolutionBackground = colors.SolutionBackground,
            SolutionForeground = colors.SolutionForeground,
            NonSolutionRootBackground = colors.NonSolutionRootBackground,
            NonSolutionRootForeground = colors.NonSolutionRootForeground,
            ProjectBackground = colors.ProjectBackground,
            ProjectForeground = colors.ProjectForeground,
            SolutionFolderBackground = colors.SolutionFolderBackground,
            SolutionFolderForeground = colors.SolutionFolderForeground,
            ParentFolderBackground = colors.ParentFolderBackground,
            ParentFolderForeground = colors.ParentFolderForeground,
            ProjectFoldersBackground = colors.ProjectFoldersBackground,
            ProjectFoldersForeground = colors.ProjectFoldersForeground,
            FileBreadcrumbBackground = colors.FileBreadcrumbBackground,
            FileBreadcrumbForeground = colors.FileBreadcrumbForeground,
            StructureBreadcrumbBackground = colors.StructureBreadcrumbBackground,
            StructureBreadcrumbForeground = colors.StructureBreadcrumbForeground,
        };
    }

    internal static bool ContentEquals(EditorBarColorSet left, EditorBarColorSet right)
    {
        if (left == null || right == null)
        {
            return ReferenceEquals(left, right);
        }

        foreach (ProfileColorField field in Enum.GetValues(typeof(ProfileColorField)))
        {
            if (Get(left, field) != Get(right, field))
            {
                return false;
            }
        }

        return true;
    }
}
