// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// One strict, portable-only payload for settings files and future roaming transport.
/// Import requires a baseline so a received document cannot silently replace concurrent local edits.
/// </summary>
internal sealed class PortableConfigurationTransfer
{
    private readonly ConfigurationService _service;

    internal PortableConfigurationTransfer(ConfigurationService service)
    {
        this._service = service ?? throw new ArgumentNullException(nameof(service));
    }

    internal string Export() => ConfigurationJsonSerializer.SerializePortable(this._service.Current.Configuration.Portable);

    internal Task<ConfigurationSnapshot> ImportAsync(
        string contents,
        ConfigurationSnapshot baseline,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var portable = ConfigurationJsonSerializer.DeserializePortable(contents);
        return this._service.SaveAsync(new ConfigurationEdit(baseline, Portable: portable), cancellationToken);
    }
}
