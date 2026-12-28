// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Controls;

internal partial class LanguagesOptionsSectionControl
{
    private LanguagesOptionsSectionEditor? _editor;
    private PortableExtras? _presentedExtras;

    internal LanguagesOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    internal override void OnAttached()
    {
        this._editor = new LanguagesOptionsSectionEditor(this.Coordinator);
        this.Defaults.Content = this._editor.Defaults;
        this._presentedExtras = this.Coordinator.Draft.Portable.Extras;
        this.ApplyFilter();
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        var extras = this.Coordinator.Draft.Portable.Extras;
        if (this._editor == null || this._presentedExtras == extras)
        {
            return;
        }

        this._presentedExtras = extras;
        this._editor.Defaults.Refresh();
        foreach (var language in this._editor.Languages)
        {
            language.Refresh();
        }

        if (this.OverridesOnly.IsChecked == true)
        {
            this.ApplyFilter();
        }
    }

    internal override void OnDetached()
    {
        this._editor = null;
        this._presentedExtras = null;
        this.Defaults.Content = null;
        this.Languages.ItemsSource = null;
        this.OverridesOnly.IsChecked = false;
        this.LanguageSearch.Clear();
    }

    private void Filter_OnChanged(object sender, RoutedEventArgs e)
    {
        if (this._editor == null)
        {
            return;
        }

        this.ApplyFilter();
        this.LanguageScroll.ScrollToTop();
    }

    private void ApplyFilter()
    {
        var filter = this.LanguageSearch.Text.Trim();
        var overridesOnly = this.OverridesOnly.IsChecked == true;
        var rows = this._editor!.Languages.Where(row => row.Matches(filter, overridesOnly)).ToArray();
        if (this.Languages.ItemsSource is not LanguagesOptionsSectionEditor.LanguageRow[] current || !current.SequenceEqual(rows))
        {
            this.Languages.ItemsSource = rows;
        }

        this.SearchHint.Visibility = this.LanguageSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        this.ClearSearch.Visibility = this.LanguageSearch.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        this.EmptyMessage.Visibility = rows.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        this.EmptyMessage.Text = overridesOnly && filter.Length == 0
            ? "All languages follow the defaults."
            : "No languages match this filter.";
    }

    private void LanguageSearch_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && this.LanguageSearch.Text.Length != 0)
        {
            this.LanguageSearch.Clear();
            e.Handled = true;
        }
    }

    private void ClearSearch_OnClick(object sender, RoutedEventArgs e)
    {
        this.LanguageSearch.Clear();
        this.LanguageSearch.Focus();
    }

    private void Reset_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: LanguagesOptionsSectionEditor.LanguageRow language })
        {
            language.Reset();
        }
    }
}
