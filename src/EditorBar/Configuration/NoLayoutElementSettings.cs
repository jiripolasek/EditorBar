// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Explicitly represents a built-in element that has no configurable behavior.
/// </summary>
internal sealed record NoLayoutElementSettings : LayoutElementSettings
{
    internal static NoLayoutElementSettings Instance { get; } = new();

    private NoLayoutElementSettings()
    {
    }
}
