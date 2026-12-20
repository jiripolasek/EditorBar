// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JPSoftworks.EditorBar.Helpers;
using Microsoft.VisualStudio.Imaging;

namespace JPSoftworks.EditorBar.Dialogs;

internal sealed class AgentIcon : ContentControl
{
    private static readonly Dictionary<WorktreeChat.Agent, Task<BitmapSource?>> Icons = [];

    public AgentIcon()
    {
        this.Width = this.Height = 16;
        this.Focusable = false;
        this.DataContextChanged += (_, _) => _ = this.UpdateAsync();
    }

    private async Task UpdateAsync()
    {
        if (this.DataContext is not WorktreeChat chat)
        {
            this.Content = null;
            return;
        }

        if (!Icons.TryGetValue(chat.Provider, out var task))
        {
            Icons.Add(chat.Provider, task = Task.Run(() => LoadIcon(chat.Provider)));
        }

        BitmapSource? source;
        try
        {
            source = await task;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            source = null;
        }

        if (this.DataContext != chat)
        {
            return;
        }

        if (source == null)
        {
            this.Content = new CrispImage { Moniker = KnownMonikers.Comment };
        }
        else if (chat.Provider == WorktreeChat.Agent.Codex)
        {
            // The monochrome shell icon is white even on light backgrounds.
            var glyph = new Border { Width = 16, Height = 16, OpacityMask = new ImageBrush(source) };
            glyph.SetBinding(Border.BackgroundProperty, new Binding(nameof(this.Foreground)) { Source = this });
            this.Content = glyph;
        }
        else
        {
            this.Content = new Image { Source = source, Stretch = Stretch.Uniform, Width = 16, Height = 16 };
        }
    }

    private static BitmapSource? LoadIcon(WorktreeChat.Agent agent)
    {
        var app = agent switch
        {
            WorktreeChat.Agent.Codex => "OpenAI.Codex_2p2nqsd0c76g0!App",
            WorktreeChat.Agent.Claude => "Claude_pzs8sxrjxfjjc!Claude",
            WorktreeChat.Agent.Copilot => "com.github.githubapp",
            _ => null,
        };
        if (app == null || SHParseDisplayName(@"shell:AppsFolder\" + app, IntPtr.Zero, out var item, 0, IntPtr.Zero) < 0)
        {
            return null;
        }

        try
        {
            const uint iconFromPidl = 0x100 | 0x008;
            if (SHGetFileInfoW(item, 0, out var info, (uint)Marshal.SizeOf<FileInfo>(), iconFromPidl) == IntPtr.Zero || info.Icon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                _ = DestroyIcon(info.Icon);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(item);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr item, uint flags, IntPtr attributes);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern IntPtr SHGetFileInfoW(IntPtr item, uint attributes, out FileInfo info, uint size, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo
    {
        internal IntPtr Icon;
        internal int Index;
        internal uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        internal string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        internal string TypeName;
    }
}
