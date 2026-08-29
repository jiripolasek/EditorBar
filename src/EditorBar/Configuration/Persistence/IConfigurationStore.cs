// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Installation-local storage. All operations run under the exclusive lease.
/// Documents are create-only. A pending migration backup and the current marker can be atomically replaced.
/// Null means genuinely absent, not unreadable.
/// </summary>
internal interface IConfigurationStore
{
    IDisposable AcquireWriteLock();

    string? ReadCommit();

    string? ReadLegacyBackup();

    void WriteLegacyBackup(string contents);

    void ReplaceLegacyBackup(string expectedContents, string contents);

    string ReadDocument(string generation, ConfigurationScope scope);

    void WriteDocument(string generation, ConfigurationScope scope, string contents);

    bool HasCommitHistory();

    void CreateCommit(string contents);

    void ReplaceCommit(string expectedContents, string contents);
}
