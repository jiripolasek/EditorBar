// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

/// <summary>Lets users choose whether to sync settings on this device.</summary>
public partial class WhatsNewSyncPage : WhatsNewPageControl
{
    /// <summary>Initializes a new instance of the <see cref="WhatsNewSyncPage" /> class.</summary>
    public WhatsNewSyncPage()
    {
        this.InitializeComponent();
    }

    internal bool SyncSettings
    {
        get => this.SyncSettingsCheckBox.IsChecked == true;
        set => this.SyncSettingsCheckBox.IsChecked = value;
    }
}
