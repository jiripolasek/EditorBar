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

    // Storage and XML callbacks below own persistence. There are no per-property writers.
    [Browsable(false)]
    public override object AutomationObject { get; } = new object();

    protected override UIElement Child => this._launcher ??= CreateLauncher();

    public override void LoadSettingsFromStorage()
    {
        this._resetRequested = false;
    }

    public override void ResetSettings()
    {
        this._resetRequested = true;
    }

    public override void SaveSettingsToStorage()
    {
        if (this._resetRequested)
        {
            this._resetRequested = false;
            ThreadHelper.JoinableTaskFactory.Run(() => ConfigurationHost.Service.UpdatePortableAsync(_ => ConfigurationDefaults.CreatePortable()));
        }
    }

    public override void LoadSettingsFromXml(IVsSettingsReader reader)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._resetRequested = false;
        var service = ConfigurationHost.Service;
        var transfer = new VisualStudioPortableSettings(service, ThreadHelper.JoinableTaskFactory);
        ThreadHelper.JoinableTaskFactory.Run(() => transfer.ImportAsync(reader, service.Current));
    }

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
                    Text = "Configure profiles, editor rows, colors, and external tools in the Editor Bar Settings window.",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 12),
                },
                open,
            },
        };
    }
}
