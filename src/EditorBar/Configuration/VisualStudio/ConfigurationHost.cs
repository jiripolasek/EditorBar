// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Services.LocationProviders;
using Microsoft.Internal.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

/// <summary>Connects the package and MEF views to the same committed configuration.</summary>
internal static class ConfigurationHost
{
    private static volatile ConfigurationService? _service;
    private static AsyncPackage? _package;
    private static bool _loading;
    private static FileSystemWatcher? _watcher;
    private static int _refreshVersion;

    internal static event EventHandler? SettingsChanged;

    internal static RoamingSettings? Roaming { get; private set; }

    internal static bool IsReady => _service is { RequiresRefresh: false };

    internal static ConfigurationService Service => _service ?? throw new InvalidOperationException("Editor Bar settings are unavailable.");

    internal static EditorBarConfiguration Current => Service.Current.Configuration;

    internal static async Task EnsureLoadedAsync(IServiceProvider provider)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_service != null || _loading)
        {
            return;
        }

        _loading = true;
        try
        {
            // A fresh hive has no Enabled key to activate the package's UI context yet.
            var store = new ShellSettingsManager(provider).GetReadOnlySettingsStore(SettingsScope.UserSettings);
            const string path = LegacySettingsKeys.LocalCollectionPath;
            if (store.CollectionExists(path) &&
                store.PropertyExists(path, LegacySettingsKeys.Enabled) &&
                !store.GetBoolean(path, LegacySettingsKeys.Enabled))
            {
                return;
            }

            await VS.GetRequiredServiceAsync<ILocationProvider, ILocationProvider>();
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
        }
        finally
        {
            _loading = false;
        }
    }

    internal static async Task<ConfigurationService> GetRefreshedServiceAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_package == null)
        {
            throw new InvalidOperationException("The Editor Bar package is unavailable.");
        }

        await InitializeAsync(_package, CancellationToken.None);
        return Service;
    }

    internal static async Task InitializeAsync(AsyncPackage package, CancellationToken token)
    {
        if (_service != null)
        {
            var current = _service;
            await current.RefreshAsync(token);
            await RefreshRoamingAsync(package, current);
            return;
        }

        _package = package;
        var service = VisualStudioConfigurationFactory.Create(package, ReportFailure);
        await service.InitializeAsync(token);
        await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);
        _service = service;
        service.Changed += OnChanged;
        if (service.BootstrapRepairRequired)
        {
            WarnAboutBootstrap();
        }

        try
        {
            _watcher = new FileSystemWatcher(VisualStudioConfigurationFactory.GetDirectory(package), "current.json")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Renamed += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
            _watcher.Error += OnWatcherError;
            _watcher.EnableRaisingEvents = true;

            // Catch up on a commit between the initial read and subscription.
            RefreshAfterWriteAsync(service).FireAndForget();
        }
        catch (Exception exception)
        {
            exception.Log();
            VS.StatusBar.ShowMessageAsync("Editor Bar could not watch settings. Reopen Options to refresh changes from other windows.").FireAndForget();
        }

        await RefreshRoamingAsync(package, service);
        SettingsChanged?.Invoke(service, EventArgs.Empty);
    }

    internal static void Shutdown()
    {
        _package = null;
        if (Roaming != null)
        {
            Roaming.StatusChanged -= OnRoamingStatusChanged;
            Roaming.Dispose();
            Roaming = null;
        }

        _watcher?.Dispose();
        _watcher = null;
        Interlocked.Increment(ref _refreshVersion);
        if (_service != null)
        {
            _service.Changed -= OnChanged;
            _service = null;
        }
    }

    internal static Task ToggleAsync() => UpdateAsync(service => service.UpdatePortableAsync(
        settings => settings with { General = settings.General with { Enabled = !settings.General.Enabled } }));

    internal static async Task UpdateAsync(Func<ConfigurationService, Task> update)
    {
        try
        {
            await update(Service);
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            await VS.StatusBar.ShowMessageAsync("Editor Bar could not update settings. Open Options to refresh the current configuration.");
        }
    }

    internal static void ReportFailure(Exception exception)
    {
        exception.Log();
        if (_service?.BootstrapRepairRequired == true)
        {
            WarnAboutBootstrap();
        }
    }

    private static async Task RefreshRoamingAsync(AsyncPackage package, ConfigurationService service)
    {
        try
        {
            if (Roaming == null)
            {
                var manager = await package.GetServiceAsync(typeof(SVsSettingsPersistenceManager)) as ISettingsManager;
                await package.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (manager != null && Roaming == null && ReferenceEquals(service, _service))
                {
                    Roaming = new RoamingSettings(service, manager, message => VS.StatusBar.ShowMessageAsync(message).FireAndForget());
                    Roaming.StatusChanged += OnRoamingStatusChanged;
                }
            }

            if (Roaming is { } roaming)
            {
                await roaming.RefreshAsync();
            }
        }
        catch (Exception exception)
        {
            // Local preferences remain usable if the optional service is unavailable.
            await exception.LogAsync();
        }
    }

    private static void OnRoamingStatusChanged(object sender, EventArgs args)
    {
        if (Roaming?.Status.State == RoamingState.Conflict)
        {
            VS.StatusBar.ShowMessageAsync("Editor Bar settings differ. Choose which copy to keep in Editor Bar Settings > Advanced.").FireAndForget();
        }
    }

    private static void WarnAboutBootstrap() =>
        VS.StatusBar.ShowMessageAsync("Editor Bar settings were saved, but startup needs repair. Reopen Editor Bar Options to retry.").FireAndForget();

    private static void OnChanged(object sender, ConfigurationChangedEventArgs args)
    {
        if (args.RequiresRowRefresh())
        {
            SettingsChanged?.Invoke(sender, EventArgs.Empty);
        }
    }

    private static void OnFileChanged(object sender, FileSystemEventArgs args)
    {
        if (_service is { } service && ReferenceEquals(sender, _watcher))
        {
            RefreshAfterWriteAsync(service).FireAndForget();
        }
    }

    private static void OnWatcherError(object sender, ErrorEventArgs args)
    {
        if (_service is { } service && ReferenceEquals(sender, _watcher))
        {
            args.GetException().Log();
            RefreshAfterWriteAsync(service).FireAndForget();
        }
    }

    private static async Task RefreshAfterWriteAsync(ConfigurationService service)
    {
        var version = Interlocked.Increment(ref _refreshVersion);
        try
        {
            await Task.Delay(300).ConfigureAwait(false);
            if (version == Volatile.Read(ref _refreshVersion) && ReferenceEquals(service, _service))
            {
                await service.RefreshAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            await VS.StatusBar.ShowMessageAsync("Editor Bar could not refresh shared settings. Reopen Options to retry.");
        }
    }
}
