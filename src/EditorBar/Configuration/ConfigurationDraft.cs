// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Editable preferences shared by every options page. Lifecycle state is deliberately not editable here.
/// Drafts may be invalid while the user is editing; published configuration may not.
/// </summary>
internal sealed record ConfigurationDraft(PortableConfiguration Portable, MachineConfiguration Machine)
{
    internal static ConfigurationDraft FromSnapshot(ConfigurationSnapshot snapshot) =>
        new(snapshot.Configuration.Portable, snapshot.Configuration.Machine);
}
