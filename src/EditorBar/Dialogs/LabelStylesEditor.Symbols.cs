// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Controls;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class LabelStylesEditor
{
    private readonly Dictionary<string, RadioButton> _choices = new(StringComparer.Ordinal);
    private readonly RadioButton _customChoice = new();
    private bool _changingRule;
    private Color _shapeColor;

    private void InitializeSymbols()
    {
        var branch = this._elementId == BuiltInElementIds.GitBranchLabel;
        this.DefaultSymbol.Content = branch ? "In_herit" : "_Default";
        this.DefaultSymbol.ToolTip = branch ? "Use the next matching icon or the default branch icon" : "Use the label's default icon";
        this.DefaultSymbol.Checked += this.Symbol_OnChecked;
        this.RegisterChoice(this.NoSymbol, string.Empty);

        foreach (var shape in LabelSymbols.Shapes)
        {
            this.AddChoice(shape.Name, shape.Text);
        }

        this.AddChoice("Rocket", "\U0001F680");
        this.AddChoice("Bug fix", "\U0001F41B");
        this.AddChoice("Fire", "\U0001F525");
        this.AddChoice("Experiment", "\U0001F9EA");
        this.AddChoice("Work in progress", "\U0001F6A7");
        this.AddChoice("Idea", "\U0001F4A1");
        this.AddChoice("Pin", "\U0001F4CC");
        this._customChoice.Content = "\u2026";
        this._customChoice.ToolTip = "Custom emoji";
        this._customChoice.Checked += this.Symbol_OnChecked;
        this.AddTile(this._customChoice);
    }

    private void RegisterChoice(RadioButton button, string icon)
    {
        button.Tag = icon;
        button.Checked += this.Symbol_OnChecked;
        this._choices.Add(icon, button);
    }

    private void AddChoice(string name, string icon)
    {
        var button = new RadioButton { ToolTip = name, Content = LabelSymbols.Create(icon, default) };
        this.RegisterChoice(button, icon);
        this.AddTile(button);
    }

    private void AddTile(RadioButton button)
    {
        button.Style = (Style)this.FindResource("SymbolChoice");
        AutomationProperties.SetName(button, (string)button.ToolTip);
        this.Symbols.Children.Add(button);
    }

    private void UpdateShapeColor(Color color)
    {
        if (this._shapeColor == color)
        {
            return;
        }

        this._shapeColor = color;
        foreach (var shape in LabelSymbols.Shapes)
        {
            this._choices[shape.Text].Content = LabelSymbols.Create(shape.Text, color);
        }
    }

    private void SelectSymbol(Rule? rule)
    {
        this._changingRule = true;
        try
        {
            var icon = rule?.Icon;
            var choice = icon == null ? this.DefaultSymbol :
                this._choices.TryGetValue(icon, out var button) ? button : this._customChoice;
            choice.IsChecked = true;
            this.CustomEmoji.Text = choice == this._customChoice ? icon : string.Empty;
            this.ShowChoice(choice);
        }
        finally
        {
            this._changingRule = false;
        }
    }

    private void ShowChoice(RadioButton choice)
    {
        this.CustomRow.Visibility = choice == this._customChoice ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Symbol_OnChecked(object sender, RoutedEventArgs e)
    {
        if (this._changingRule || this.Rules.SelectedItem is not Rule rule)
        {
            return;
        }

        var choice = (RadioButton)sender;
        this.ShowChoice(choice);
        if (choice == this._customChoice)
        {
            this.CustomEmoji.Focus();
            this.CustomEmoji.SelectAll();
            this.ApplyCustomEmoji(rule);
        }
        else
        {
            rule.Icon = (string?)choice.Tag;
        }
    }

    private void CustomEmoji_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!this._changingRule && this._customChoice.IsChecked == true && this.Rules.SelectedItem is Rule rule)
        {
            this.ApplyCustomEmoji(rule);
        }
    }

    private void ApplyCustomEmoji(Rule rule)
    {
        var text = this.CustomEmoji.Text.Trim();
        if (text.Length == 0)
        {
            this.Refresh();
            return;
        }

        rule.Icon = text;
    }
}
