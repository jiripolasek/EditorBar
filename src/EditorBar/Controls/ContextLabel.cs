// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class ContextLabel(LayoutElement element) : ContentPresenter
{
    internal MemberListItemViewModel? OverflowItem { get; private set; }

    internal LabelStyleRule? LocalMark { get; set; }

    internal ICommand? EditMarksCommand { get; set; }

    internal void ShowCustomText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            this.Content = null;
            this.OverflowItem = null;
            return;
        }

        var label = CreateTextBlock(text);
        label.Margin = new Thickness(6, 0, 6, 0);
        label.ToolTip = text;
        label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.CommandBarTextActiveBrushKey);
        this.Content = label;

        var title = LayoutElementCatalog.Find(element.ElementId)!.DisplayName;
        this.OverflowItem = new MemberListItemViewModel
        {
            PrimaryName = text,
            SecondaryName = title,
            ToolTip = text,
            SearchText = $"{title} {text}",
            ImageMoniker = KnownMonikers.Label,
        };
    }

    internal bool UpdateAgent(WorktreeChat? chat, ICommand? command)
    {
        if (chat == null)
        {
            this.Content = null;
            this.OverflowItem = null;
            return true;
        }

        if (this.Content is Button { Content: WorktreeChat previous } current && previous.Link == chat.Link && previous.State == chat.State)
        {
            current.ToolTip = chat.Tooltip;
            return false;
        }

        var button = new Button { Command = command, Content = chat, ToolTip = chat.Tooltip };
        AutomationProperties.SetName(button, chat.Label);
        button.SetResourceReference(StyleProperty, "NoBorderButtonStyle");
        var template = element.Settings is AgentStatusElementSettings { ShowText: false } ? "AgentIconOnly" : "AgentLabel";
        button.SetResourceReference(ContentControl.ContentTemplateProperty, template);
        this.Content = button;
        this.OverflowItem = new MemberListItemViewModel
        {
            PrimaryName = chat.App,
            SecondaryName = chat.StatusText,
            SearchText = $"Agent status {chat.App} {chat.StatusText}",
            ImageMoniker = KnownMonikers.Comment,
            Command = command,
        };
        return true;
    }

    internal void Update(string? name, string? path, ICommand? command)
    {
        if (string.IsNullOrEmpty(name))
        {
            this.Content = null;
            this.OverflowItem = null;
            return;
        }

        var settings = (ContextLabelSettings)element.Settings;
        var style = (element.ElementId == BuiltInElementIds.GitBranchLabel
            ? settings.MatchBranch(name!, this.LocalMark)
            : settings.Match(name!)) ?? LabelStyleRule.Default;
        var title = LayoutElementCatalog.Find(element.ElementId)!.DisplayName;
        var button = new Button
        {
            Command = command,
            Content = CreateContent(element.ElementId, name!, style),
            ToolTip = $"{title} - {name}{Environment.NewLine}{path}",
        };
        AutomationProperties.SetName(button, $"{title} - {name}");
        if (this.EditMarksCommand is { } edit)
        {
            const string help = "Click to open the Git menu. Right-click to edit solution branch marks.";
            button.ToolTip += Environment.NewLine + help;
            AutomationProperties.SetHelpText(button, help);
            button.ContextMenuOpening += (_, args) =>
            {
                args.Handled = true;
                edit.Execute(null);
            };
        }

        button.SetResourceReference(StyleProperty, "NoBorderButtonStyle");
        this.Content = button;
        this.OverflowItem = new MemberListItemViewModel
        {
            PrimaryName = (style.Emoji + " " + name).Trim(),
            SecondaryName = title,
            SearchText = $"{title} {name} {path}",
            ImageMoniker = GetIcon(element.ElementId, style.Icon),
            Command = command,
            ContextCommand = this.EditMarksCommand,
        };
    }

    internal static StackPanel CreateContent(string elementId, string name, LabelStyleRule style)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(6, 0, 6, 0),
        };
        if (style.Accent.A > 0 && !SystemParameters.HighContrast)
        {
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(style.Accent.ToMediaColor()),
                Width = 4,
                Height = 14,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 0, 5, 0),
            });
        }

        if (style.Icon != LabelIcon.None)
        {
            panel.Children.Add(new CrispImage
            {
                Moniker = GetIcon(elementId, style.Icon),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        if (!string.IsNullOrWhiteSpace(style.Emoji))
        {
            panel.Children.Add(new TextBlock
            {
                Text = style.Emoji.Trim(),
                FontFamily = new FontFamily("Segoe UI Emoji"),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 48,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        var label = CreateTextBlock(name);
        label.MaxWidth = 220;
        panel.Children.Add(label);
        return panel;
    }

    private static TextBlock CreateTextBlock(string text) => new()
    {
        Text = text,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static ImageMoniker GetIcon(string elementId, LabelIcon icon) => icon switch
    {
        LabelIcon.None => default,
        LabelIcon.Favorite => KnownMonikers.Favorite,
        LabelIcon.Flag => KnownMonikers.Flag,
        LabelIcon.Lock => KnownMonikers.Lock,
        LabelIcon.Warning => KnownMonikers.StatusWarning,
        LabelIcon.Bug => KnownMonikers.Bug,
        LabelIcon.Branch => KnownMonikers.Branch,
        LabelIcon.Repository => KnownMonikers.Repository,
        LabelIcon.Solution => KnownMonikers.Solution,
        _ when elementId == BuiltInElementIds.GitBranchLabel => KnownMonikers.Branch,
        _ when elementId == BuiltInElementIds.GitRepositoryLabel => KnownMonikers.Repository,
        _ => KnownMonikers.Solution,
    };
}
