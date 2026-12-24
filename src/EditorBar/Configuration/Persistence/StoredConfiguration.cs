// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed record StoredConfiguration(
    string CommitJson,
    ConfigurationCommit Commit,
    ConfigurationSnapshot Snapshot,
    string? PreUpgradePortable);
