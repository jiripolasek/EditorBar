// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal static class LayoutElementTestData
{
    internal static LayoutElement Find(EditorBarProfile profile, string elementId)
    {
        foreach (var surface in new[] { profile.Layouts.Top, profile.Layouts.Bottom, profile.Layouts.BottomControl })
        {
            var match = surface.Elements
                .FirstOrDefault(element => string.Equals(element.ElementId, elementId, StringComparison.Ordinal));
            if (match != null)
            {
                return match;
            }
        }

        throw new InvalidOperationException("The profile does not contain the requested element.");
    }

    internal static LayoutElement Find(EditorBarProfile profile, string elementId, EditorBarSurface surface)
    {
        var layout = surface switch
        {
            EditorBarSurface.Top => profile.Layouts.Top,
            EditorBarSurface.Bottom => profile.Layouts.Bottom,
            EditorBarSurface.BottomControl => profile.Layouts.BottomControl,
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };
        return layout.Elements
            .Single(element => string.Equals(element.ElementId, elementId, StringComparison.Ordinal));
    }

    internal static TSettings Settings<TSettings>(EditorBarProfile profile, string elementId)
        where TSettings : LayoutElementSettings =>
        Find(profile, elementId).Settings as TSettings ??
        throw new InvalidOperationException("The element settings do not match the requested type.");

    internal static TSettings Settings<TSettings>(EditorBarProfile profile, string elementId, EditorBarSurface surface)
        where TSettings : LayoutElementSettings =>
        Find(profile, elementId, surface).Settings as TSettings ??
        throw new InvalidOperationException("The element settings do not match the requested type.");

    internal static FileLabel LegacyFileLabel(EditorBarProfile profile)
    {
        var element = new[] { profile.Layouts.Top, profile.Layouts.Bottom, profile.Layouts.BottomControl }
            .SelectMany(surface => surface.Elements)
            .FirstOrDefault(candidate => string.Equals(candidate.ElementId, BuiltInElementIds.FileLabel, StringComparison.Ordinal));
        if (element == null)
        {
            return FileLabel.Hidden;
        }

        return ((FileLabelElementSettings)element.Settings).Display switch
        {
            FileLabelDisplay.FileName => FileLabel.FileName,
            FileLabelDisplay.RelativePathInProject => FileLabel.RelativePathInProject,
            FileLabelDisplay.RelativePathInSolution => FileLabel.RelativePathInSolution,
            FileLabelDisplay.AbsolutePath => FileLabel.AbsolutePath,
            _ => throw new ArgumentOutOfRangeException(),
        };
    }
}
