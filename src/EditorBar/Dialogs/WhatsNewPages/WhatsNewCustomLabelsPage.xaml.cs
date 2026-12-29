// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewCustomLabelsPage : WhatsNewPageControl
{
    /// <summary>Initializes a new instance of the <see cref="WhatsNewCustomLabelsPage" /> class.</summary>
    public WhatsNewCustomLabelsPage()
    {
        this.InitializeComponent();
        this.TemplateText.Text = $"{CustomLabelElementSettings.GitBranch} - {CustomLabelElementSettings.FileName}";
        this.ExpandVariables.Checked += (_, _) => this.UpdatePreview();
        this.ExpandVariables.Unchecked += (_, _) => this.UpdatePreview();
        this.UpdatePreview();
    }

    private void UpdatePreview()
    {
        var label = new CustomLabelElementSettings(this.TemplateText.Text, this.ExpandVariables.IsChecked == true);
        this.LabelPreview.Text = label.Render("orders.ts", "Store", "Store-History", "feature/order-history");
    }
}
