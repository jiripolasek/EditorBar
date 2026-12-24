// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Durable ordinary saves. The service holds the exclusive lease across read, save, and bootstrap projection.
/// </summary>
internal sealed class ConfigurationRepository
{
    private readonly IConfigurationStore _store;

    internal ConfigurationRepository(IConfigurationStore store)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
    }

    internal Task<IDisposable> AcquireWriteLockAsync(CancellationToken cancellationToken) =>
        this._store.AcquireWriteLockAsync(cancellationToken);

    internal StoredConfiguration ReadCurrent()
    {
        var contents = this._store.ReadCommit();
        if (contents == null)
        {
            throw new InvalidDataException("The current configuration marker is missing. Ordinary loads must not remigrate settings.");
        }

        return ConfigurationStoreReader.Read(this._store, contents);
    }

    internal StoredConfiguration Save(StoredConfiguration current, EditorBarConfiguration proposal, CancellationToken cancellationToken)
    {
        var portable = SerializeForSave(current, proposal.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(proposal.Machine);
        var state = ConfigurationJsonSerializer.SerializeState(proposal.State);
        var portableHash = ConfigurationContentHash.Compute(portable);
        var machineHash = ConfigurationContentHash.Compute(machine);
        var stateHash = ConfigurationContentHash.Compute(state);
        if (portableHash == current.Commit.PortableHash &&
            machineHash == current.Commit.MachineHash &&
            stateHash == current.Commit.ApplicationStateHash)
        {
            return current;
        }

        var commit = current.Commit with
        {
            Generation = Guid.NewGuid().ToString("N"),
            PortableHash = portableHash,
            MachineHash = machineHash,
            ApplicationStateHash = stateHash,
        };
        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, commit.Generation, ConfigurationScope.Portable, portable);
        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, commit.Generation, ConfigurationScope.Machine, machine);
        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, commit.Generation, ConfigurationScope.ApplicationState, state);
        var commitJson = ConfigurationJsonSerializer.SerializeCommit(commit);
        var staged = ConfigurationStoreReader.Read(this._store, commitJson);
        cancellationToken.ThrowIfCancellationRequested();

        // Cancellation ends at the commit point. A caller must not see "cancelled" for a durable save.
        Exception? writeError = null;
        try
        {
            this._store.ReplaceCommit(current.CommitJson, commitJson);
        }
        catch (Exception exception)
        {
            writeError = exception;
        }

        string? actual;
        try
        {
            actual = this._store.ReadCommit();
        }
        catch (Exception)
        {
            throw new ConfigurationCommitUncertainException();
        }

        if (actual == commitJson)
        {
            // The write can report an error after its atomic replacement succeeded.
            return staged;
        }

        if (actual != current.CommitJson)
        {
            throw new ConfigurationCommitUncertainException();
        }

        if (writeError != null)
        {
            ExceptionDispatchInfo.Capture(writeError).Throw();
        }

        throw new IOException("The configuration marker was not replaced; the previous configuration remains current.");
    }

    private static string SerializeForSave(StoredConfiguration current, PortableConfiguration proposal)
    {
        var baseline = current.Snapshot.Configuration.Portable;
        if (current.PreUpgradePortable is not { } original)
        {
            return ConfigurationJsonSerializer.SerializePortable(proposal);
        }

        if (ReferenceEquals(proposal, baseline))
        {
            return original;
        }

        // A device-only startup change must keep the original sync identity across restarts.
        var updated = ConfigurationJsonSerializer.SerializePortable(proposal);
        var enabled = proposal.General.Enabled;
        var toggled = baseline with { General = baseline.General with { Enabled = enabled } };
        if (updated != ConfigurationJsonSerializer.SerializePortable(toggled))
        {
            return updated;
        }

        var document = StrictJson.Parse(original);
        StrictJson.PreserveFractionalNumbers(document, original);
        document["general"]!["enabled"] = enabled;
        return document.ToString();
    }
}
