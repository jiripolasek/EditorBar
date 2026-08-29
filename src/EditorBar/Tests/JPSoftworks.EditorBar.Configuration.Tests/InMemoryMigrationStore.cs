// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal sealed class InMemoryMigrationStore : IConfigurationStore
{
    private bool _locked;

    internal string? Backup { get; set; }

    internal string? Commit { get; set; }

    internal Dictionary<(string Generation, ConfigurationScope Scope), string> Documents { get; } = [];

    internal List<string> Writes { get; } = [];

    internal Dictionary<string, string> History { get; } = [];

    internal Action<string>? AfterWrite { get; set; }

    internal bool FailCommitReads { get; set; }

    internal bool IsLocked => this._locked;

    internal int? FailAtWrite { get; set; }

    internal bool FailAfterWrite { get; set; }

    internal bool CorruptDocumentReadback { get; set; }

    internal bool CorruptBackupReadback { get; set; }

    internal bool RefuseLock { get; set; }

    public IDisposable AcquireWriteLock()
    {
        if (this._locked || this.RefuseLock)
        {
            throw new IOException("Locked.");
        }

        this._locked = true;
        return new Lease(() => this._locked = false);
    }

    public string? ReadCommit() => this.FailCommitReads ? throw new IOException("Unreadable marker.") : this.Commit;

    public bool HasCommitHistory() => this.History.Count != 0;

    public string? ReadLegacyBackup() => this.Backup != null && this.CorruptBackupReadback ? "corrupt backup" : this.Backup;

    public void WriteLegacyBackup(string contents)
    {
        if (this.Commit != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        this.Write("backup", () =>
        {
            if (this.Backup != null)
            {
                throw new IOException("Already exists.");
            }

            this.Backup = contents;
        });
    }

    public void ReplaceLegacyBackup(string expectedContents, string contents)
    {
        if (this.Commit != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        ConfigurationStoreReader.RequireEqual(this.Backup, expectedContents);
        this.Write("replace-backup", () => this.Backup = contents);
    }

    public string ReadDocument(string generation, ConfigurationScope scope) =>
        this.CorruptDocumentReadback ? "corrupt document" : this.Documents[(generation, scope)];

    public void WriteDocument(string generation, ConfigurationScope scope, string contents) =>
        this.Write(scope.ToString(), () => this.Documents.Add((generation, scope), contents));

    public void CreateCommit(string contents)
    {
        var commit = ConfigurationJsonSerializer.DeserializeCommit(contents);
        this.Write("commit", () =>
        {
            if (this.Commit != null)
            {
                throw new IOException("Already exists.");
            }

            this.Commit = contents;
            this.PruneDocuments(null, commit.Generation);
        });
    }

    public void ReplaceCommit(string expectedContents, string contents)
    {
        ConfigurationStoreReader.RequireEqual(this.Commit, expectedContents);
        var generation = ConfigurationJsonSerializer.DeserializeCommit(expectedContents).Generation;
        if (!this.History.TryGetValue(generation, out var archived))
        {
            this.Write("history", () =>
            {
                this.History.Clear();
                this.History.Add(generation, expectedContents);
            });
        }
        else
        {
            ConfigurationStoreReader.RequireEqual(archived, expectedContents);
        }

        var nextGeneration = ConfigurationJsonSerializer.DeserializeCommit(contents).Generation;
        this.Write("replace", () =>
        {
            this.Commit = contents;
            this.PruneDocuments(generation, nextGeneration);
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
        this.AfterWrite?.Invoke(name);
        if (this.Writes.Count == this.FailAtWrite && this.FailAfterWrite)
        {
            throw new IOException("Simulated interruption after write.");
        }
    }

    private void PruneDocuments(string? previousGeneration, string currentGeneration)
    {
        foreach (var key in this.Documents.Keys.Where(key =>
                     key.Generation != previousGeneration && key.Generation != currentGeneration).ToArray())
        {
            this.Documents.Remove(key);
        }
    }

    private sealed class Lease(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
