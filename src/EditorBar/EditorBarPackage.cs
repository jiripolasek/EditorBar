// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.LocationProviders;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar;

/// <summary>
/// This is the class that implements the package exposed by this assembly.
/// </summary>
/// <remarks>
/// <para>
/// The minimum requirement for a class to be considered a valid package for Visual Studio
/// is to implement the IVsPackage interface and register itself with the shell.
/// This package uses the helper classes defined inside the Managed Package Framework (MPF)
/// to do it: it derives from the Package class that provides the implementation of the
/// IVsPackage interface and uses the registration attributes defined in the framework to
/// register itself and its components with the shell. These attributes tell the pkgdef creation
/// utility what data to put into .pkgdef file.
/// </para>
/// <para>
/// To get loaded into VS, the package must be referred by &lt;Asset Type="Microsoft.VisualStudio.VsPackage" ...
/// &gt; in .vsixmanifest file.
/// </para>
/// </remarks>
[InstalledProductRegistration(Vsix.Name, Vsix.Description, Vsix.Version)]
[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[Guid(PackageGuids.EditorBarString)]
[ProvideSettingsManifest(PackageRelativeManifestFile = @"UnifiedSettings\registration.json")]
[ProvideSetting(RoamingSettings.PortableKey, SettingScope.RoamedNotShared, SettingStorage.Disk)]
[ProvideSetting(RoamingSettings.BaselineKey, SettingScope.Private, SettingStorage.Registry)]
[ProvideOptionPage(typeof(GeneralOptionPage), "Editor Bar", "General", 1000, 1001, true, IsInUnifiedSettings = true)]
[ProvideProfile(typeof(GeneralOptionPage), "Editor Bar", "Settings", 1000, 1002, true, DescriptionResourceID = 1003)]
[ProvideMenuResource("Menus.ctmenu", 1)]
[ProvideService(typeof(IMenuContextService), IsAsyncQueryable = true)]
[ProvideService(typeof(ILocationProvider), IsAsyncQueryable = true)]
[ProvideAutoLoad(PackageGuids.EditorBarAutoloadUIContextGuidString, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideUIContextRule(
    PackageGuids.EditorBarAutoloadUIContextGuidString, // we've to load the package to provide Checked status for the ToggleEditorBarCommand
    "Auto load when Editor Bar is Enabled",
    "editorBarEnabled",
    ["editorBarEnabled"],
    ["UserSettingsStoreQuery:" + LegacySettingsKeys.EnabledPath],
    100)]
public sealed class EditorBarPackage : AsyncPackage
{
    /// <inheritdoc />
    /// <exception cref="OperationCanceledException">
    /// Thrown back at the awaiting caller if
    /// <paramref name="cancellationToken" /> is canceled, even if the caller is already on the main thread.
    /// </exception>
    protected override async Task InitializeAsync(
        CancellationToken cancellationToken,
        IProgress<ServiceProgressData> progress)
    {
        this.AddService(typeof(IMenuContextService), static (_, _, _) => Task.FromResult<object?>(new MenuContextService()), true);

        this.AddService(typeof(ILocationProvider), static (_, _, _) => Task.FromResult<object?>(new ToolkitLocationProvider()), true);

        // When initialized asynchronously, the current thread may be a background thread at this point.
        // Do any initialization that requires the UI thread after switching to the UI thread.
        await this.JoinableTaskFactory!.SwitchToMainThreadAsync(cancellationToken);

        try
        {
            await ConfigurationHost.InitializeAsync(this, cancellationToken);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException))
        {
            await exception.LogAsync();
            await VS.MessageBox.ShowErrorAsync("Editor Bar", "Settings could not be loaded. Open Editor Bar Options to retry. Existing settings have been retained.");
        }

        await this.RegisterCommandsAsync();
        if (ConfigurationHost.IsReady)
        {
            var state = ConfigurationHost.Current.State;
            if (WhatsNewService.HasPendingRelease(state))
            {
                this.ScheduleWhatsNew();
            }

            RatingService.RegisterSuccessfulUsage();
        }
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ConfigurationHost.Shutdown();
        }

        base.Dispose(disposing);
    }

    private void ScheduleWhatsNew()
    {
        var isScheduled = 0;
        Action scheduleWhatsNew =
            () => this.JoinableTaskFactory!.RunAsync(
                async () =>
                {
                    if (Interlocked.Exchange(ref isScheduled, 1) != 0)
                    {
                        return;
                    }

                    await this.JoinableTaskFactory.SwitchToMainThreadAsync();

                    // End the solution-load task before opening modal UI. Otherwise Visual Studio
                    // attributes all the time the user keeps the dialog open to Editor Bar.
                    var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
                    {
                        Interval = TimeSpan.FromSeconds(1),
                    };

                    timer.Tick += (_, _) =>
                    {
                        timer.Stop();
                        WhatsNewService.ShowIfPendingAsync().FireAndForget();
                    };
                    timer.Start();
                }).FireAndForget();

        KnownUIContexts.SolutionExistsAndFullyLoadedContext.WhenActivated(scheduleWhatsNew);
        KnownUIContexts.FolderOpened.WhenActivated(scheduleWhatsNew);
    }
}
