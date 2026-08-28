// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Decoded, actually persisted scalar values. Missing keys are not default-valued properties.
/// No Visual Studio services or writable legacy model are retained.
/// </summary>
internal sealed class LegacySettingsSnapshot
{
    internal LegacySettingsSnapshot(
        IReadOnlyDictionary<string, object?> localValues,
        IReadOnlyDictionary<string, object?> profileValues)
    {
        if (localValues == null)
        {
            throw new ArgumentNullException(nameof(localValues));
        }

        if (profileValues == null)
        {
            throw new ArgumentNullException(nameof(profileValues));
        }

        this.LocalValues = localValues.ToImmutableDictionary(StringComparer.Ordinal);
        this.ProfileValues = profileValues.ToImmutableDictionary(StringComparer.Ordinal);
    }

    internal ImmutableDictionary<string, object?> LocalValues { get; }

    internal ImmutableDictionary<string, object?> ProfileValues { get; }

    // Portable-only imports must not suppress first-run welcome in a fresh local installation.
    internal bool HasPriorLocalInstallation => !this.LocalValues.IsEmpty;
}
