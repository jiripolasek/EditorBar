// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Process-local configuration storage for isolated previews and tests.
/// Nothing written here is visible to Visual Studio settings or the live Editor Bar configuration.
/// </summary>
internal sealed class InMemoryConfigurationStore : IConfigurationStore
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly Dictionary<(string Generation, ConfigurationScope Scope), string> _documents = new();
    private readonly Dictionary<string, string> _history = new(StringComparer.Ordinal);
    private string? _legacyBackup;
    private string? _commit;

    internal InMemoryConfigurationStore(EditorBarConfiguration initialConfiguration)
    {
        if (initialConfiguration == null)
        {
            throw new ArgumentNullException(nameof(initialConfiguration));
        }

        var portable = ConfigurationJsonSerializer.SerializePortable(initialConfiguration.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(initialConfiguration.Machine);
        var state = ConfigurationJsonSerializer.SerializeState(initialConfiguration.State);
        var generation = Guid.NewGuid().ToString("N");
        this._documents.Add((generation, ConfigurationScope.Portable), portable);
        this._documents.Add((generation, ConfigurationScope.Machine), machine);
        this._documents.Add((generation, ConfigurationScope.ApplicationState), state);

        this._commit = ConfigurationJsonSerializer.SerializeCommit(new ConfigurationCommit(
            ConfigurationCommit.CurrentSchemaVersion,
            generation,
            0,
            ConfigurationContentHash.Compute("Editor Bar in-memory configuration"),
            ConfigurationContentHash.Compute(portable),
            ConfigurationContentHash.Compute(machine),
            ConfigurationContentHash.Compute(state),
            ImmutableArray<string>.Empty,
            ImmutableArray<string>.Empty,
            ImmutableArray<string>.Empty));
    }

    public IDisposable AcquireWriteLock()
    {
        this._writeLock.Wait();
        return new WriteLease(this._writeLock);
    }

    public string? ReadCommit() => this._commit;

    public string? ReadLegacyBackup() => this._legacyBackup;

    public void WriteLegacyBackup(string contents)
    {
        if (this._commit != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        if (this._legacyBackup != null)
        {
            throw new IOException("The migration backup already exists.");
        }

        this._legacyBackup = contents;
    }

    public void ReplaceLegacyBackup(string expectedContents, string contents)
    {
        if (this._commit != null)
        {
            throw new InvalidOperationException("A committed migration backup is immutable.");
        }

        ConfigurationStoreReader.RequireEqual(this._legacyBackup, expectedContents);
        this._legacyBackup = contents;
    }

    public string ReadDocument(string generation, ConfigurationScope scope)
    {
        if (!this._documents.TryGetValue((generation, scope), out var contents))
        {
            throw new FileNotFoundException("The requested in-memory configuration document does not exist.");
        }

        return contents;
    }

    public void WriteDocument(string generation, ConfigurationScope scope, string contents)
    {
        var key = (generation, scope);
        if (this._documents.ContainsKey(key))
        {
            throw new IOException("Configuration documents are create-only.");
        }

        this._documents.Add(key, contents);
    }

    public bool HasCommitHistory() => this._history.Count != 0;

    public void CreateCommit(string contents)
    {
        if (this._commit != null)
        {
            throw new IOException("The current marker already exists.");
        }

        var commit = ConfigurationJsonSerializer.DeserializeCommit(contents);
        this._commit = contents;
        this.PruneDocuments(null, commit.Generation);
    }

    public void ReplaceCommit(string expectedContents, string contents)
    {
        ConfigurationStoreReader.RequireEqual(this._commit, expectedContents);
        var previous = ConfigurationJsonSerializer.DeserializeCommit(expectedContents);
        var next = ConfigurationJsonSerializer.DeserializeCommit(contents);
        if (previous.Generation == next.Generation)
        {
            throw new InvalidDataException("A replacement must use a new configuration generation.");
        }

        this._history.Clear();
        this._history.Add(previous.Generation, expectedContents);
        this._commit = contents;
        this.PruneDocuments(previous.Generation, next.Generation);
    }

    private void PruneDocuments(string? previousGeneration, string currentGeneration)
    {
        foreach (var key in this._documents.Keys.Where(key =>
                     key.Generation != previousGeneration && key.Generation != currentGeneration).ToArray())
        {
            this._documents.Remove(key);
        }
    }

    private sealed class WriteLease : IDisposable
    {
        private SemaphoreSlim? _writeLock;

        internal WriteLease(SemaphoreSlim writeLock)
        {
            this._writeLock = writeLock;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref this._writeLock, null)?.Release();
        }
    }
}
