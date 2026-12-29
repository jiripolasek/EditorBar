// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Dialogs.WhatsNewPages;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using JPSoftworks.EditorBar.Options;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class WhatsNewDialog : DialogWindow
{
    private const string ChangelogUrl = "https://github.com/jiripolasek/EditorBar/blob/master/CHANGELOG.md";
    private const string LightHeaderArtworkFileName = "WhatsNewHeader.Light.png";
    private const string DarkHeaderArtworkFileName = "WhatsNewHeader.Dark.png";
    private const string CompactPositionArtworkFileName = "WhatsNewCompactPosition.png";
    private const string SearchResultsArtworkFileName = "WhatsNewSearchResults.png";

    private readonly WhatsNewPageControl[] _pages;
    private readonly Border[] _pageIndicators;
    private int _pageIndex;

    internal bool OpenOptionsRequested { get; private set; }

    internal bool? SyncSettingsChoice { get; private set; }

    internal bool HasPages => this._pages.Length > 0;

    internal WhatsNewDialog(WhatsNewDisplayContext context)
    {
        this.InitializeComponent();
        this.LoadEditorBarIcon();
        this.LoadHeaderArtwork();

        var caption = context.Audience == WhatsNewPageAudience.FirstRun ? $"Welcome to {Vsix.Name}" : $"What's New in {Vsix.Name}";
        this.Title = $"{caption} {context.CurrentVersion.ToString(2)}";
        this.DialogMonikerTextBlock.Text = caption.ToUpperInvariant();

        this._pages = WhatsNewPageDefinition.For(context).Select(page => this.CreatePage(page, context)).ToArray();
        this._pageIndicators = this.CreatePageIndicators();
        if (this.HasPages)
        {
            this.UpdatePage();
        }
    }

    /// <inheritdoc />
    protected override void OnDialogThemeChanged()
    {
        base.OnDialogThemeChanged();
        this.LoadHeaderArtwork();
        switch (this.PageHost.Content)
        {
            case WhatsNewBreadcrumbsPage breadcrumbs:
                breadcrumbs.Preview.UpdateDefaultColors();
                break;
            case WhatsNewLayoutsPage layouts:
                layouts.Preview.UpdateDefaultColors();
                break;
        }
    }

    private WhatsNewPageControl CreatePage(WhatsNewPage page, WhatsNewDisplayContext context)
    {
        switch (page)
        {
            case WhatsNewPage.Breadcrumbs:
                return new WhatsNewBreadcrumbsPage();
            case WhatsNewPage.Outline:
                return new WhatsNewOutlinePage();
            case WhatsNewPage.Languages:
                return new WhatsNewLanguagesPage();
            case WhatsNewPage.Git:
                return new WhatsNewGitPage();
            case WhatsNewPage.CustomLabels:
                return new WhatsNewCustomLabelsPage();
            case WhatsNewPage.CompactPosition:
                var position = new WhatsNewCompactPositionPage();
                this.LoadFeatureArtwork(position.ArtworkBrush, position.ArtworkBorder, CompactPositionArtworkFileName);
                return position;
            case WhatsNewPage.SearchResults:
                var search = new WhatsNewSearchResultsPage();
                this.LoadFeatureArtwork(search.ArtworkBrush, search.ArtworkBorder, SearchResultsArtworkFileName);
                return search;
            case WhatsNewPage.Layouts:
                var layouts = new WhatsNewLayoutsPage();
                if (context.Audience == WhatsNewPageAudience.Upgrade)
                {
                    layouts.Subheading = "Your bar is now the Default layout. Switch sample files to see two other layouts.";
                }

                return layouts;
            case WhatsNewPage.Customization:
                return new WhatsNewCustomizationPage();
            case WhatsNewPage.Sync:
                return new WhatsNewSyncPage { SyncSettings = context.SyncSettings };
            default:
                throw new ArgumentOutOfRangeException(nameof(page));
        }
    }

    private void LoadEditorBarIcon()
    {
        try
        {
            var iconPath = GetResourcePath("Icon.png");
            if (iconPath == null || !File.Exists(iconPath))
            {
                this.EditorBarIconImage.Visibility = Visibility.Collapsed;
                return;
            }

            this.EditorBarIconImage.Source = LoadBitmapImage(iconPath);
        }
        catch (Exception ex)
        {
            this.EditorBarIconImage.Visibility = Visibility.Collapsed;
            ex.Log();
        }
    }

    private void LoadHeaderArtwork()
    {
        try
        {
            var fileName = EditorAppearanceHelper.GetCurrentMode() == EditorColorMode.Dark
                ? DarkHeaderArtworkFileName
                : LightHeaderArtworkFileName;
            var artworkPath = GetResourcePath(fileName);
            if (artworkPath == null || !File.Exists(artworkPath))
            {
                this.HeaderArtworkBrush.ImageSource = null;
                this.HeaderArtworkBorder.Visibility = Visibility.Collapsed;
                return;
            }

            this.HeaderArtworkBrush.ImageSource = LoadBitmapImage(artworkPath);
            this.HeaderArtworkBorder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            this.HeaderArtworkBrush.ImageSource = null;
            this.HeaderArtworkBorder.Visibility = Visibility.Collapsed;
            ex.Log();
        }
    }

    private void LoadFeatureArtwork(ImageBrush artworkBrush, Border artworkBorder, string fileName)
    {
        try
        {
            var artworkPath = GetResourcePath(fileName);
            if (artworkPath == null || !File.Exists(artworkPath))
            {
                artworkBrush.ImageSource = null;
                artworkBorder.Visibility = Visibility.Collapsed;
                return;
            }

            artworkBrush.ImageSource = LoadBitmapImage(artworkPath);
            artworkBorder.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            artworkBrush.ImageSource = null;
            artworkBorder.Visibility = Visibility.Collapsed;
            ex.Log();
        }
    }

    private static string? GetResourcePath(string fileName)
    {
        var assemblyDirectory = Path.GetDirectoryName(typeof(WhatsNewDialog).Assembly.Location);
        return assemblyDirectory == null ? null : Path.Combine(assemblyDirectory, "Resources", fileName);
    }

    private static BitmapImage LoadBitmapImage(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.UriSource = new Uri(path, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private Border[] CreatePageIndicators()
    {
        var indicators = new Border[this._pages.Length];
        for (var index = 0; index < indicators.Length; index++)
        {
            var indicator = new Border
            {
                Width = 18,
                Height = 4,
                Margin = index == indicators.Length - 1 ? default : new Thickness(0, 0, 5, 0),
                CornerRadius = new CornerRadius(2)
            };
            indicator.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.SystemHighlightBrushKey);
            this.PageIndicatorsPanel.Children.Add(indicator);
            indicators[index] = indicator;
        }

        return indicators;
    }

    private void BackButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (this._pageIndex == 0)
        {
            return;
        }

        if (this._pageIndex == 1)
        {
            this.NextButton.Focus();
        }

        this._pageIndex--;
        this.UpdatePage();
    }

    private void TitleBar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            this.DragMove();
        }
    }

    private void CaptionCloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        this.Close();
    }

    private void NextButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (this._pageIndex == this._pages.Length - 1)
        {
            this.Finish();
            return;
        }

        this._pageIndex++;
        this.UpdatePage();
    }

    private void OpenOptionsButton_OnClick(object sender, RoutedEventArgs e)
    {
        this.OpenOptionsRequested = true;
        this.Finish();
    }

    private void Finish()
    {
        if (this.PageHost.Content is WhatsNewSyncPage page)
        {
            this.SyncSettingsChoice = page.SyncSettings;
        }

        this.Close();
    }

    private void ViewChangelogButton_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Microsoft.VisualStudio.Shell.VsShellUtilities.OpenSystemBrowser(ChangelogUrl);
        }
        catch (Exception ex)
        {
            ex.Log();
        }
    }

    private void UpdatePage()
    {
        var currentPage = this._pages[this._pageIndex];
        this.PageHost.Content = currentPage;
        this.PageScrollViewer.ScrollToTop();
        this.HeadingTextBlock.Text = currentPage.Heading;
        this.SubheadingTextBlock.Text = currentPage.Subheading;
        this.PageStatusTextBlock.Text = $"Page {this._pageIndex + 1} of {this._pages.Length}";

        this.BackButton.Visibility = this._pageIndex == 0 ? Visibility.Collapsed : Visibility.Visible;
        this.OpenOptionsButton.Visibility =
            this._pageIndex == this._pages.Length - 1 ? Visibility.Visible : Visibility.Collapsed;
        this.NextButton.Content = this._pageIndex == this._pages.Length - 1 ? "_Done" : "_Next";

        for (var index = 0; index < this._pageIndicators.Length; index++)
        {
            this._pageIndicators[index].Opacity = index == this._pageIndex ? 1 : 0.35;
        }
    }
}
