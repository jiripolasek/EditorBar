// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal sealed class InMemoryMigrationStore : IConfigurationMigrationStore
{
    private bool _locked;

    internal string? Backup { get; set; }

    internal string? Commit { get; set; }

    internal Dictionary<(string Generation, ConfigurationScope Scope), string> Documents { get; } = [];

    internal List<string> Writes { get; } = [];

    internal int? FailAtWrite { get; set; }

    internal bool FailAfterWrite { get; set; }

    internal bool CorruptDocumentReadback { get; set; }

    internal bool CorruptBackupReadback { get; set; }

    internal bool RefuseLock { get; set; }

    public IDisposable AcquireMigrationLock()
    {
        if (this._locked || this.RefuseLock)
        {
            throw new IOException("Locked.");
        }

        this._locked = true;
        return new Lease(() => this._locked = false);
    }

    public string? ReadCommit() => this.Commit;

    public string? ReadLegacyBackup() => this.Backup != null && this.CorruptBackupReadback ? "corrupt backup" : this.Backup;

    public void WriteLegacyBackup(string contents)
    {
        this.Write("backup", () =>
        {
            if (this.Backup != null)
            {
                throw new IOException("Already exists.");
            }

            this.Backup = contents;
        });
    }

    public string ReadDocument(string generation, ConfigurationScope scope) =>
        this.CorruptDocumentReadback ? "corrupt document" : this.Documents[(generation, scope)];

    public void WriteDocument(string generation, ConfigurationScope scope, string contents) =>
        this.Write(scope.ToString(), () => this.Documents.Add((generation, scope), contents));

    public void WriteCommit(string contents)
    {
        this.Write("commit", () =>
        {
            if (this.Commit != null)
            {
                throw new IOException("Already exists.");
            }

            this.Commit = contents;
        });
    }

    private void Write(string name, Action action)
    {
        if (!this._locked)
        {
            throw new InvalidOperationException("Missing exclusive lease.");
        }

        this.Writes.Add(name);
        if (this.Writes.Count == this.FailAtWrite && !this.FailAfterWrite)
        {
            throw new IOException("Simulated interruption before write.");
        }

        action();
        if (this.Writes.Count == this.FailAtWrite && this.FailAfterWrite)
        {
            throw new IOException("Simulated interruption after write.");
        }
    }

    private sealed class Lease(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
