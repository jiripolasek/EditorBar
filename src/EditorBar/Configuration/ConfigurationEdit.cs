// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Whole-document proposals against a captured baseline. Null means that the document was not edited.
/// This is not per-property or profile inheritance.
/// </summary>
internal sealed record ConfigurationEdit(
    ConfigurationSnapshot Baseline,
    PortableConfiguration? Portable = null,
    MachineConfiguration? Machine = null,
    ApplicationState? State = null)
{
    internal EditorBarConfiguration ApplyTo(EditorBarConfiguration latest)
    {
        if (this.Baseline?.Configuration == null)
        {
            throw new ArgumentException("An edit requires its original configuration snapshot.");
        }

        return new EditorBarConfiguration(
            Merge(this.Baseline.Configuration.Portable, this.Portable, latest.Portable, ConfigurationJsonSerializer.SerializePortable, ConfigurationScope.Portable),
            Merge(this.Baseline.Configuration.Machine, this.Machine, latest.Machine, ConfigurationJsonSerializer.SerializeMachine, ConfigurationScope.Machine),
            Merge(this.Baseline.Configuration.State, this.State, latest.State, ConfigurationJsonSerializer.SerializeState, ConfigurationScope.ApplicationState));
    }

    private static T Merge<T>(T baseline, T? proposed, T latest, Func<T, string> serialize, ConfigurationScope scope)
        where T : class
    {
        if (proposed == null)
        {
            return latest;
        }

        // Record/ImmutableArray equality is not content equality; color identity also matters.
        // The canonical codec validates a proposal before any storage or bootstrap write.
        var proposedJson = serialize(proposed);
        var baselineJson = serialize(baseline);
        var latestJson = serialize(latest);
        if (proposedJson == baselineJson || proposedJson == latestJson)
        {
            return latest;
        }

        if (latestJson != baselineJson)
        {
            throw new ConfigurationConflictException(scope);
        }

        return proposed;
    }
}
