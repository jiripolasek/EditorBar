// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed record ConfigurationMigrationOutcome(
    EditorBarConfiguration Configuration,
    ConfigurationCommit Commit,
    bool WasMigrated);
