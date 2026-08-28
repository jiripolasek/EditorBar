// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// An immutable configuration snapshot. Only the future configuration service will publish it.
/// </summary>
internal sealed record EditorBarConfiguration(
    PortableConfiguration Portable,
    MachineConfiguration Machine,
    ApplicationState State);
