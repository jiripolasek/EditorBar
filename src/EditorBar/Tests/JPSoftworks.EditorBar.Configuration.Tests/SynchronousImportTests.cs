// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Microsoft.VisualStudio.Threading;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class SynchronousImportTests
{
    [Fact]
    public async Task SynchronousImportAllowsPendingStartupWriterToAccessTheUIThread()
    {
        await Task.Run(RunImport).WaitAsync(TimeSpan.FromSeconds(15));
    }

    private static void RunImport()
    {
        var uiThread = Thread.CurrentThread;
        var previous = SynchronizationContext.Current;
        var ui = new SingleThreadedSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        try
        {
            using var context = new JoinableTaskContext(uiThread, ui);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var factory = context.Factory;
            var bootstrap = new DelayedBootstrap(factory, timeout.Token);
            var service = new ConfigurationService(
                new InMemoryMigrationStore(), _ => Task.FromResult(PersistenceTestData.Backup()), bootstrap, _ => { }, context);
            var original = factory.Run(() => service.InitializeAsync(timeout.Token));
            var transfer = new PortableConfigurationTransfer(service);
            var imported = ServiceTestContext.RenameProfile(original.Configuration.Portable, "Imported");
            var contents = ConfigurationJsonSerializer.SerializePortable(imported);
            bootstrap.Delay = true;
            var startup = factory.RunAsync(async () =>
            {
                await TaskScheduler.Default;
                await service.UpdateApplicationStateAsync(state => state with { RatingRequests = 12 }, timeout.Token);
            });

            // Enter the synchronous VS callback while another writer already holds the lease.
            var result = factory.Run(async () =>
            {
                await bootstrap.Entered.Task.WaitAsync(timeout.Token);
                var pending = transfer.ImportAsync(contents, original, timeout.Token);
                bootstrap.Resume.TrySetResult(true);
                return await pending;
            });

            startup.Join(timeout.Token);
            Assert.Same(uiThread, bootstrap.ResumedOn);
            Assert.Equal(12, result.Configuration.State.RatingRequests);
            Assert.Equal("Imported", result.Configuration.Portable.Profiles[0].Name);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class DelayedBootstrap(JoinableTaskFactory factory, CancellationToken timeout) : IConfigurationBootstrap
    {
        internal TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource<bool> Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal bool Delay { get; set; }

        internal Thread? ResumedOn { get; private set; }

        public async Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            if (this.Delay)
            {
                this.Delay = false;
                this.Entered.TrySetResult(true);
                await this.Resume.Task.WaitAsync(timeout).ConfigureAwait(false);
                await factory.SwitchToMainThreadAsync(timeout);
                this.ResumedOn = Thread.CurrentThread;
            }
        }
    }
}
