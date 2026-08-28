// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

internal sealed class VisualStudioConfigurationBootstrap : IConfigurationBootstrap
{
    private const string EnabledPropertyName = "Enabled";
    private readonly WritableSettingsStore _store;
    private readonly JoinableTaskFactory _taskFactory;

    internal VisualStudioConfigurationBootstrap(WritableSettingsStore store, JoinableTaskFactory taskFactory)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
        this._taskFactory = taskFactory ?? throw new ArgumentNullException(nameof(taskFactory));
    }

    public async Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken)
    {
        await this._taskFactory.SwitchToMainThreadAsync(cancellationToken);
        var path = LegacySettingsReader.LocalCollectionPath;
        if (!this._store.CollectionExists(path))
        {
            this._store.CreateCollection(path);
        }

        if (this._store.PropertyExists(path, EnabledPropertyName) && this._store.GetBoolean(path, EnabledPropertyName) == enabled)
        {
            return;
        }

        this._store.SetBoolean(path, EnabledPropertyName, enabled);
        if (this._store.GetBoolean(path, EnabledPropertyName) != enabled)
        {
            throw new IOException("The Editor Bar bootstrap Enabled projection could not be verified.");
        }
    }
}
