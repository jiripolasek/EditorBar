// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class ContextLabel(LayoutElement element) : ContentPresenter
{
    internal MemberListItemViewModel? OverflowItem { get; private set; }

    internal LabelStyleRule? LocalMark { get; set; }

    internal ContextLabelSettings GlobalBranchRules { get; set; } = ContextLabelSettings.Empty;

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

    internal void ShowDialect(OutlineDialectStatus? status, ICommand command)
    {
        if (status == null)
        {
            this.Content = null;
            this.OverflowItem = null;
            return;
        }

        var title = LayoutElementCatalog.Find(element.ElementId)!.DisplayName;
        var text = $"{title} - {status.Name}";
        var help = $"{status.Description} Click to change the outline for this file.";
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 7, 0) };
        if (status.IsOverride)
        {
            panel.Children.Add(new CrispImage { Moniker = KnownMonikers.Pin, Margin = new Thickness(0, 0, 4, 0) });
        }

        panel.Children.Add(CreateTextBlock(status.Name));
        var arrow = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M1,1 L4.5,4.5 L8,1"),
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        var button = new Button { Command = command, Content = panel, ToolTip = text + Environment.NewLine + help };
        arrow.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new Binding(nameof(Button.Foreground)) { Source = button });
        panel.Children.Add(arrow);
        button.SetResourceReference(StyleProperty, "NoBorderButtonStyle");
        AutomationProperties.SetName(button, text);
        AutomationProperties.SetHelpText(button, help);
        button.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && command.CanExecute(null))
            {
                e.Handled = true;
                command.Execute(null);
            }
        };
        this.Content = button;
        this.OverflowItem = new MemberListItemViewModel
        {
            PrimaryName = status.Name,
            SecondaryName = title,
            ToolTip = help,
            SearchText = $"{title} {status.Name}",
            ImageMoniker = status.IsOverride ? KnownMonikers.Pin : KnownMonikers.LanguagePackage,
            Command = command,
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

        var style = (element.ElementId == BuiltInElementIds.GitBranchLabel
            ? this.GlobalBranchRules.MatchBranch(name!, this.LocalMark)
            : ((ContextLabelSettings)element.Settings).Match(name!)) ?? LabelStyleRule.Default;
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
            const string help = "Click to open the Git menu. Right-click to edit branch rules.";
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
            PrimaryName = string.IsNullOrEmpty(style.Icon) ? name! : $"{style.Icon} {name}",
            SecondaryName = title,
            SearchText = $"{title} {name} {path}",
            ImageMoniker = style.Icon == null ? GetDefaultIcon(element.ElementId) : null,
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
        if (style.Accent.A > 0 && !SystemParameters.HighContrast && LabelSymbols.FindShape(style.Icon) == null)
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

        if (LabelSymbols.Create(style.Icon, style.Accent.ToMediaColor(), elementId) is { } image)
        {
            image.Margin = new Thickness(0, 0, 4, 0);
            image.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(image);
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

    internal static ImageMoniker GetDefaultIcon(string elementId) => elementId switch
    {
        BuiltInElementIds.GitBranchLabel => KnownMonikers.Branch,
        BuiltInElementIds.GitRepositoryLabel => KnownMonikers.Repository,
        _ => KnownMonikers.Solution,
    };
}
