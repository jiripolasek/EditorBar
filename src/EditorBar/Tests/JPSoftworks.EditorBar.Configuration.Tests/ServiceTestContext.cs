// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Concurrent;
using JPSoftworks.EditorBar.Configuration.Migration;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal sealed class ServiceTestContext
{
    private int _legacyReads;

    private ServiceTestContext(bool enabled)
    {
        this.Backup = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue>
        {
            ["Version"] = LegacyStoredValue.FromInt32(9),
            ["Enabled"] = LegacyStoredValue.FromInt32(enabled ? 1 : 0),
            ["VsixVersion"] = LegacyStoredValue.FromString("4.5.0"),
            ["RatingRequests"] = LegacyStoredValue.FromInt32(7),
            ["ExternalEditorCommand"] = LegacyStoredValue.FromString(@"C:\private\editor.exe"),
        });
        this.Bootstrap = new TestBootstrap(this.Store, enabled);
        this.Service = this.CreateService();
    }

    internal InMemoryMigrationStore Store { get; } = new();

    internal LegacySettingsBackup Backup { get; }

    internal TestBootstrap Bootstrap { get; }

    internal ConfigurationService Service { get; }

    internal ConcurrentQueue<Exception> Reports { get; } = new();

    internal List<ConfigurationChangedEventArgs> Changes { get; } = [];

    internal int LegacyReads => this._legacyReads;

    internal static async Task<ServiceTestContext> CreateAsync(bool enabled = true)
    {
        var context = new ServiceTestContext(enabled);
        await context.Service.InitializeAsync();
        context.Store.Writes.Clear();
        context.Bootstrap.Calls.Clear();
        context.Service.Changed += (_, args) => context.Changes.Add(args);
        return context;
    }

    internal ConfigurationService CreateService() => new(
        this.Store,
        _ =>
        {
            Interlocked.Increment(ref this._legacyReads);
            return Task.FromResult(this.Backup);
        },
        this.Bootstrap,
        this.Reports.Enqueue,
        threadingContext: null);

    internal static PortableConfiguration RenameProfile(PortableConfiguration portable, string name) =>
        portable with { Profiles = portable.Profiles.SetItem(0, portable.Profiles[0] with { Name = name }) };

    internal sealed class TestBootstrap(InMemoryMigrationStore store, bool enabled) : IConfigurationBootstrap
    {
        internal bool Enabled { get; set; } = enabled;

        internal List<bool> Calls { get; } = [];

        internal Func<bool, CancellationToken, Task>? OnEnsure { get; set; }

        public async Task EnsureEnabledAsync(bool value, CancellationToken cancellationToken)
        {
            if (!store.IsLocked)
            {
                throw new InvalidOperationException("Bootstrap projection must remain under the configuration lease.");
            }

            this.Calls.Add(value);
            if (this.OnEnsure != null)
            {
                await this.OnEnsure(value, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            this.Enabled = value;
        }
    }
}
