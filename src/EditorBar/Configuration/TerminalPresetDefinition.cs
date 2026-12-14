// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Describes one supported terminal preset as presented by the runtime and options UI.
/// </summary>
internal sealed record TerminalPresetDefinition(
    TerminalProfile Profile,
    string DisplayName,
    string Command,
    string Arguments,
    string Description,
    bool IsCustom);
