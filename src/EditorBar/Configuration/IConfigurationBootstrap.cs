// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using System.Threading.Tasks;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// The early-queryable Enabled scalar is a projection, never an input to the canonical configuration.
/// The implementation must set and verify it, or throw.
/// </summary>
internal interface IConfigurationBootstrap
{
    Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken);
}
