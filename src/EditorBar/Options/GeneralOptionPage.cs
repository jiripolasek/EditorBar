// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace JPSoftworks.EditorBar.Options;

/// <summary>Provides a launcher and the Visual Studio settings import and export callbacks.</summary>
[ComVisible(true)]
[Guid("5ccfe329-366c-4759-9bf2-cf97fec6d28c")]
public class GeneralOptionPage : UIElementDialogPage
{
    private UIElement? _launcher;
    private bool _resetRequested;

    /// <summary>Gets an empty automation object so the shell uses the storage and XML callbacks.</summary>
    [Browsable(false)]
    public override object AutomationObject { get; } = new object();

    /// <inheritdoc />
    protected override UIElement Child => this._launcher ??= CreateLauncher();

    /// <inheritdoc />
    public override void LoadSettingsFromStorage()
    {
        this._resetRequested = false;
    }

    /// <inheritdoc />
    public override void ResetSettings()
    {
        this._resetRequested = true;
    }

    /// <inheritdoc />
    public override void SaveSettingsToStorage()
    {
        if (this._resetRequested)
        {
            this._resetRequested = false;
            ThreadHelper.JoinableTaskFactory.Run(() => ConfigurationHost.Service.UpdatePortableAsync(_ => ConfigurationDefaults.CreatePortable()));
        }
    }

    /// <inheritdoc />
    public override void LoadSettingsFromXml(IVsSettingsReader reader)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._resetRequested = false;
        var service = ConfigurationHost.Service;
        var transfer = new VisualStudioPortableSettings(service, ThreadHelper.JoinableTaskFactory);
        ThreadHelper.JoinableTaskFactory.Run(() => transfer.ImportAsync(reader, service.Current));
    }

    /// <inheritdoc />
    public override void SaveSettingsToXml(IVsSettingsWriter writer)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        new VisualStudioPortableSettings(ConfigurationHost.Service, ThreadHelper.JoinableTaskFactory).Export(writer);
    }

    private static UIElement CreateLauncher()
    {
        var open = new Button
        {
            Content = "_Open Editor Bar Settings...",
            Padding = new Thickness(12, 5, 12, 5),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        open.Click += (_, _) => EditorBarOptionsService.ShowAsync().FireAndForget();

        return new StackPanel
        {
            Margin = new Thickness(12),
            Children =
            {
                new TextBlock
                {
                    Text = "Customize Editor Bar layouts by file extension or editor type.",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 12),
                },
                open,
            },
        };
    }
}
