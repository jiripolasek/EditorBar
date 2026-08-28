// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Local, non-roaming migration storage. All operations run under the exclusive lease.
/// Writes must flush and publish atomically without replacing existing files. Null means genuinely absent, not unreadable.
/// </summary>
internal interface IConfigurationMigrationStore
{
    IDisposable AcquireMigrationLock();

    string? ReadCommit();

    string? ReadLegacyBackup();

    void WriteLegacyBackup(string contents);

    string ReadDocument(string generation, ConfigurationScope scope);

    void WriteDocument(string generation, ConfigurationScope scope, string contents);

    void WriteCommit(string contents);
}
