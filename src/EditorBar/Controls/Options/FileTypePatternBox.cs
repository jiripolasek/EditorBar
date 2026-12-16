// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Edits the alternatives in a file type rule.</summary>
public sealed class FileTypePatternBox : TextBox
{
    private readonly ListBox _choices = new() { MaxHeight = 170, Focusable = false };
    private readonly Popup _popup;
    private Window? _owner;
    private bool _accepting;

    /// <summary>Initializes a new instance of the <see cref="FileTypePatternBox"/> class.</summary>
    public FileTypePatternBox()
    {
        this._popup = new Popup { Placement = PlacementMode.Bottom, PlacementTarget = this, Child = this._choices };
        AutomationProperties.SetName(this._choices, "File type suggestions");
        this._choices.PreviewMouseLeftButtonDown += this.ChooseWithMouse;
        this.Unloaded += this.Dismiss;
        this.LostKeyboardFocus += this.Dismiss;
    }

    internal static EnumViewModel<int>[] MatchKinds { get; } =
    [
        CreateChoice(ProfileMatchKind.FileNamePattern),
        CreateChoice(ProfileMatchKind.ContentType),
    ];

    internal FileTypeCatalog Catalog { get; set; } = FileTypeCatalog.Fallback;

    internal ProfileMatchKind Kind { get; set; } = ProfileMatchKind.FileNamePattern;

    internal string PatternHint => this.Kind switch
    {
        ProfileMatchKind.ContentType => "Separate content types with commas, such as CSharp, Basic. Press Ctrl+Space for suggestions.",
        _ => "Mix extensions, names and patterns, such as .cs, Dockerfile, *.Designer.vb. " +
            "Use * for any text and ? for one character. Press Ctrl+Space for extensions.",
    };

    private static EnumViewModel<int> CreateChoice(ProfileMatchKind kind) =>
        new((int)kind, MatchingOptionsSectionEditor.GetKindLabel(kind));

    /// <inheritdoc/>
    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        this.Dispatcher.VerifyAccess();
        base.OnTextChanged(e);
        if (!this._accepting && this.IsKeyboardFocused)
        {
            this.ShowSuggestions();
        }
    }

    /// <inheritdoc/>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        this.Dispatcher.VerifyAccess();
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
        {
            this.ShowSuggestions();
            e.Handled = true;
        }
        else if (this._popup.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Down:
                case Key.Up:
                    var count = this._choices.Items.Count;
                    var index = this._choices.SelectedIndex;
                    this._choices.SelectedIndex = e.Key == Key.Down ? (index + 1) % count : index <= 0 ? count - 1 : index - 1;
                    this._choices.ScrollIntoView(this._choices.SelectedItem);
                    e.Handled = true;
                    break;
                case Key.Enter:
                case Key.Tab:
                    if (this._choices.SelectedItem is string choice)
                    {
                        this.Accept(choice);
                        e.Handled = true;
                    }
                    else
                    {
                        this.CloseSuggestions();
                    }

                    break;
                case Key.Escape:
                    this.CloseSuggestions();
                    e.Handled = true;
                    break;
                case Key.Left:
                case Key.Right:
                case Key.Home:
                case Key.End:
                    this.CloseSuggestions();
                    break;
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        this.CloseSuggestions();
        base.OnPreviewMouseDown(e);
    }

    private void ShowSuggestions()
    {
        if (!this.IsKeyboardFocused || !this.IsVisible)
        {
            return;
        }

        var choices = this.Catalog.Suggest(this.Kind, this.Text, this.CaretIndex);
        if (choices.Length == 0)
        {
            this.CloseSuggestions();
            return;
        }

        this._choices.Style = (Style)this.FindResource("FluentListBoxStyle");
        this._choices.ItemsSource = choices;
        this._choices.SelectedIndex = -1;
        this._choices.Width = this.ActualWidth;
        if (!this._popup.IsOpen && Window.GetWindow(this) is { } owner)
        {
            this._owner = owner;
            owner.Deactivated += this.Dismiss;
            owner.LocationChanged += this.Dismiss;
            owner.SizeChanged += this.Dismiss;
            this._popup.IsOpen = true;
        }
    }

    private void ChooseWithMouse(object sender, MouseButtonEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(this._choices, source) is ListBoxItem { Content: string choice })
        {
            this.Accept(choice);
            e.Handled = true;
        }
    }

    private void Accept(string value)
    {
        var (text, caret) = FileTypeCatalog.Complete(this.Text, this.CaretIndex, value);
        this.CloseSuggestions();
        this._accepting = true;
        try
        {
            this.SetCurrentValue(TextProperty, text);
            this.CaretIndex = caret;
        }
        finally
        {
            this._accepting = false;
        }
    }

    private void Dismiss(object? sender, EventArgs e) => this.CloseSuggestions();

    private void CloseSuggestions()
    {
        if (this._owner != null)
        {
            this._owner.Deactivated -= this.Dismiss;
            this._owner.LocationChanged -= this.Dismiss;
            this._owner.SizeChanged -= this.Dismiss;
            this._owner = null;
        }

        this._popup.IsOpen = false;
    }
}
