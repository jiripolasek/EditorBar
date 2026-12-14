// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Immutable configuration documents. Only the configuration service publishes committed snapshots.
/// </summary>
internal sealed record EditorBarConfiguration(
    PortableConfiguration Portable,
    MachineConfiguration Machine,
    ApplicationState State);
