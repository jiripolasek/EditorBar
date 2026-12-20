// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using JPSoftworks.EditorBar.Options;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Dialogs;

internal sealed class ThemedDialogWindow : DialogWindow
{
    private const int UseImmersiveDarkMode = 20;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int DefaultColor = -1;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        this.UpdateCaption();
    }

    protected override void OnDialogThemeChanged()
    {
        base.OnDialogThemeChanged();
        this.UpdateCaption();
    }

    private void UpdateCaption()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var useSystemColors = SystemParameters.HighContrast;
        var dark = !useSystemColors && EditorAppearanceHelper.GetCurrentMode() == EditorColorMode.Dark ? 1 : 0;
        var background = useSystemColors ? DefaultColor : ColorTranslator.ToWin32(VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey));
        var text = useSystemColors ? DefaultColor : ColorTranslator.ToWin32(VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowTextColorKey));

        // Older Windows versions ignore unsupported caption attributes.
        _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, in dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, CaptionColor, in background, sizeof(int));
        _ = DwmSetWindowAttribute(handle, TextColor, in text, sizeof(int));
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);
}
