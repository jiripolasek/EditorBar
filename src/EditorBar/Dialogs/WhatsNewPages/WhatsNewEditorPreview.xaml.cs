// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using DrawingColor = System.Drawing.Color;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewEditorPreview : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="WhatsNewEditorPreview" /> class.</summary>
    public WhatsNewEditorPreview()
    {
        this.InitializeComponent();
        this.Loaded += (_, _) => this.UpdateDefaultColors();
    }

    internal void UpdateDefaultColors()
    {
        var colors = ConfigurationDefaults.CreatePortable().Profiles[0].Appearance.GetColorSet(EditorAppearanceHelper.GetCurrentMode());
        SetColors(this.Solution, colors.SolutionBackground, DrawingColor.White);
        SetColors(this.Project, colors.ProjectBackground, colors.ProjectForeground);
        SetColors(this.Folder, colors.ProjectFoldersBackground, colors.ProjectFoldersForeground);
    }

    private static void SetColors(Control control, DrawingColor background, DrawingColor foreground)
    {
        if (SystemParameters.HighContrast)
        {
            control.ClearValue(BackgroundProperty);
            control.ClearValue(ForegroundProperty);
            return;
        }

        control.Background = new SolidColorBrush(background.ToMediaColor());
        control.Foreground = new SolidColorBrush(foreground.ToMediaColor());
    }
}
