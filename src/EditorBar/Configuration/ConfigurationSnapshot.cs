// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// An immutable, committed configuration and its opaque local revision.
/// </summary>
internal sealed record ConfigurationSnapshot(string Revision, EditorBarConfiguration Configuration)
{
    internal string? PreUpgradeRoamingHash { get; init; }
}
