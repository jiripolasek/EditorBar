// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers.Presentation;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class LabelStylesEditor : UserControl
{
    internal const string BranchRulesTitle = "Git Branch Rules";

    private readonly List<Rule> _rules = [];
    private readonly List<Rule> _globalRules = [];
    private readonly string _elementId;
    private readonly string _sample;
    private bool _solutionMode;
    private RuleGroup? _solutionGroup;
    private RuleGroup? _globalGroup;
    private string? _branch;

    internal LabelStylesEditor(string elementId, ContextLabelSettings settings)
    {
        this.InitializeComponent();
        this._elementId = elementId;
        this._sample = elementId switch
        {
            BuiltInElementIds.GitBranchLabel => "feature/search",
            BuiltInElementIds.GitRepositoryLabel => "EditorBar",
            _ => "SampleSolution",
        };
        if (elementId == BuiltInElementIds.GitBranchLabel)
        {
            this.PatternLabel.Content = "_Branch name or pattern";
            this.Add.Content = "_Add global rule";
            this.Empty.Text = "Add a global rule for a branch name or pattern.";
            this.Instructions.Text = "Global rules apply to every Git branch label. Solution rules take priority.";
            this.Example.Text = "Case-insensitive. Use * for any text and ? for one character.\nTry main or feature/*.";
        }
        else
        {
            this.Example.Text = $"For example, {this._sample} or Sample*";
        }

        this.InitializeSymbols();
        foreach (var rule in settings.Rules)
        {
            this._rules.Add(new Rule(rule, this));
        }

        this.ShowRules(this._rules.FirstOrDefault());
    }

    internal ContextLabelSettings Settings => new(this._rules
        .Where(rule => !rule.IsSuggested)
        .Select(rule => rule.Value).ToImmutableArray());

    internal ContextLabelSettings GlobalRules => new(this._globalRules.Select(rule => rule.Value).ToImmutableArray());

    private List<Rule> SelectedGroup => this.Rules.SelectedItem is Rule { IsGlobal: true } ? this._globalRules : this._rules;

    internal static LabelStylesEditor ForSolution(
        SolutionBranchMarks marks, string solution, string root, string? branch, ContextLabelSettings globalRules)
    {
        var editor = new LabelStylesEditor(BuiltInElementIds.GitBranchLabel, marks.Settings) { _solutionMode = true, _branch = branch };
        editor.Instructions.Text = "Solution rules take priority. Global rules fill in a missing color or icon.";
        editor.Instructions.ToolTip = $"Repository folder{Environment.NewLine}{root}{Environment.NewLine}{Environment.NewLine}" +
            $"Solution rules file{Environment.NewLine}{marks.FilePath}";
        editor.PreviewSources.ToolTip = "A solution rule for the exact branch takes priority. " +
            "Other matching rules fill in a missing color or icon in list order.";
        editor.GlobalHint.Text = editor.Example.Text;
        editor.Example.Text = "Case-sensitive. Use * for any text and ? for one character.\n" +
            "Try feature/* or regex:^release/[0-9]+$";
        editor.Example.ToolTip = "The * wildcard also matches / in branch names.";
        System.Windows.Automation.AutomationProperties.SetName(editor.Rules, "Solution rules and global rules in priority order");
        editor._solutionGroup = new RuleGroup("Solution rules", $"This repository in {solution}");
        editor._globalGroup = new RuleGroup("Global rules", "All repositories and solutions");
        editor._globalRules.AddRange(globalRules.Rules.Select(rule => new Rule(rule, editor, isGlobal: true)));
        editor.Add.Content = "_Add solution rule";
        editor.AddGlobal.Visibility = Visibility.Visible;

        var current = editor._rules.FirstOrDefault() ?? editor._globalRules.FirstOrDefault();
        if (branch != null)
        {
            editor.AddCurrent.ToolTip = branch;

            // Opening a branch must not target a shared rule for editing by default.
            current = marks.Find(branch) is { } mark
                ? editor._rules.First(rule => rule.Pattern == mark.Pattern)
                : editor.AddRule(branch, suggested: true);
        }

        editor.ShowRules(current);
        return editor;
    }

    private void ShowRules(Rule? selected)
    {
        var view = new ListCollectionView(this._rules.Concat(this._globalRules).ToList());
        if (this._globalGroup != null)
        {
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Rule.Group))
            {
                GroupNames = { this._solutionGroup, this._globalGroup },
            });
        }

        this.Rules.ItemsSource = view;
        this.Rules.SelectedItem = selected;
        if (selected != null)
        {
            this.Rules.ScrollIntoView(selected);
        }

        this.Refresh();
    }

    private Rule AddRule(string branch, bool isGlobal = false, bool suggested = false)
    {
        var value = this._elementId == BuiltInElementIds.GitBranchLabel ? LabelStyleRule.Default with { Pattern = branch } : LabelStyleRule.Default;
        var rule = new Rule(value, this, isGlobal, suggested);
        var group = isGlobal ? this._globalRules : this._rules;
        group.Add(rule);
        return rule;
    }

    internal bool? ShowModal()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = new ThemedDialogWindow
        {
            Title = this._solutionMode ? BranchRulesTitle : this._elementId == BuiltInElementIds.GitBranchLabel
                ? "Global Git Branch Rules" : LayoutElementCatalog.Find(this._elementId)!.DisplayName + " rules",
            Width = 760,
            Height = this._elementId == BuiltInElementIds.GitBranchLabel ? 550 : 470,
            MinWidth = 570,
            MinHeight = 380,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = this,
        };
        return dialog.ShowModal();
    }

    private void Add_OnClick(object sender, RoutedEventArgs e)
    {
        this._rules.RemoveAll(item => item.IsSuggested);
        var rule = this.AddRule(sender == this.AddCurrent ? this._branch! : string.Empty, sender == this.AddGlobal);
        this.ShowRules(rule);
        this.Pattern.Focus();
        this.Pattern.SelectAll();
    }

    private void Remove_OnClick(object sender, RoutedEventArgs e)
    {
        var group = this.SelectedGroup;
        var index = group.IndexOf((Rule)this.Rules.SelectedItem);
        group.RemoveAt(index);
        var next = group.ElementAtOrDefault(index) ?? group.LastOrDefault();
        this.ShowRules(next ?? this._rules.FirstOrDefault() ?? this._globalRules.FirstOrDefault());
    }

    private void Move_OnClick(object sender, RoutedEventArgs e)
    {
        var group = this.SelectedGroup;
        var index = group.IndexOf((Rule)this.Rules.SelectedItem);
        var target = index + (sender == this.Up ? -1 : 1);
        (group[index], group[target]) = (group[target], group[index]);
        this.ShowRules(group[target]);
    }

    private void ClearColor_OnClick(object sender, RoutedEventArgs e)
    {
        if (this.Rules.SelectedItem is Rule selected)
        {
            selected.Accent = default;
        }
    }

    private void Save_OnClick(object sender, RoutedEventArgs e) => Window.GetWindow(this)!.DialogResult = true;

    private void Rules_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        this.SelectSymbol(this.Rules.SelectedItem as Rule);
        this.Refresh();
    }

    private void Refresh()
    {
        var selected = this.Rules.SelectedItem as Rule;
        var group = this.SelectedGroup;
        var index = selected == null ? -1 : group.IndexOf(selected);
        var isGlobal = selected?.IsGlobal == true;
        this.Empty.Visibility = this.Rules.HasItems || this._globalGroup != null ? Visibility.Collapsed : Visibility.Visible;
        this.Details.IsEnabled = this.Remove.IsEnabled = selected != null;
        this.ClearColor.Visibility = selected?.Accent.A > 0 ? Visibility.Visible : Visibility.Collapsed;
        this.GlobalHint.Visibility = isGlobal ? Visibility.Visible : Visibility.Collapsed;
        this.Example.Visibility = isGlobal ? Visibility.Collapsed : Visibility.Visible;
        this.Up.IsEnabled = index > 0;
        this.Down.IsEnabled = index >= 0 && index < group.Count - 1;
        if (this._solutionMode)
        {
            this.AddCurrent.Visibility = this._branch != null && !this._rules.Any(rule => rule.Pattern.Trim() == this._branch)
                ? Visibility.Visible : Visibility.Collapsed;
            var names = new HashSet<string>(StringComparer.Ordinal);
            string? error = null;
            foreach (var rule in this._rules)
            {
                var pattern = rule.Pattern.Trim();
                error = SolutionBranchMarks.PatternError(pattern);
                if (error != null || !names.Add(pattern))
                {
                    error ??= "Each branch name or pattern must be unique.";
                    break;
                }
            }

            if (this._globalRules.Any(rule => string.IsNullOrWhiteSpace(rule.Pattern)))
            {
                error ??= "Enter a pattern for each global rule.";
            }

            this.Save.IsEnabled = error == null;
            this.Message.Text = error ?? string.Empty;
        }
        else
        {
            this.Save.IsEnabled = this._rules.All(rule => !string.IsNullOrWhiteSpace(rule.Pattern));
            this.Message.Text = !this.Save.IsEnabled ? "Enter a pattern for each rule."
                : this._elementId != BuiltInElementIds.GitBranchLabel && this._rules.Take(this._rules.Count - 1).Any(rule => rule.Pattern.Trim() == "*")
                    ? "Rules after * will never match."
                    : string.Empty;
        }

        this.PreviewSources.Visibility = Visibility.Collapsed;
        if (selected == null)
        {
            this.Preview.Content = null;
            this.OverrideHint.Visibility = Visibility.Collapsed;
            return;
        }

        var sample = selected.Pattern.Trim();
        var selectedRuleOnly = false;
        var canOverride = false;
        if (this._solutionMode && this.Save.IsEnabled && this._branch != null &&
            (isGlobal ? ProfileResolver.MatchesFileName(sample, this._branch) : SolutionBranchMarks.Matches(sample, this._branch)))
        {
            sample = this._branch;
            canOverride = isGlobal && this.AddCurrent.Visibility == Visibility.Visible;
        }
        else if (this._solutionMode && !isGlobal && SolutionBranchMarks.IsRegex(sample))
        {
            // A sample name may match unrelated rules instead of this expression.
            sample = this._sample;
            selectedRuleOnly = true;
        }
        else if (sample.Length == 0 || sample == "*")
        {
            sample = this._sample;
        }

        sample = sample.Replace("*", "sample").Replace("?", "1");
        var preview = selected.Value;
        BranchStyleSource? iconSource = null;
        if (this._elementId == BuiltInElementIds.GitBranchLabel && this.Save.IsEnabled)
        {
            var match = selectedRuleOnly ? new BranchStyleMatch(preview)
                : this._solutionMode ? SolutionBranchMarks.Resolve(this.Settings, sample, this.GlobalRules)
                : this.Settings.ResolveBranch(sample);
            preview = match.Style ?? preview;
            iconSource = match.Icon;
            this.ShowPreviewSources(match, selectedRuleOnly);
        }

        var color = preview.Accent.ToMediaColor();
        foreach (var rule in this._rules.Concat(this._globalRules))
        {
            var suppliesIcon = iconSource is { } source && (!this._solutionMode || rule.IsGlobal == source.IsGlobal) &&
                rule.Pattern == source.Rule.Pattern && rule.Icon == source.Rule.Icon;
            rule.SetPreviewColor(rule == selected || suppliesIcon ? color : default);
        }

        this.UpdateShapeColor(color);
        this.AccentButton.Label = selected.Accent.A == 0 && color.A > 0 ? "Inherited" : "Choose color";
        this.OverrideHint.Visibility = canOverride ? Visibility.Visible : Visibility.Collapsed;
        this.Preview.Content = ContextLabel.CreateContent(this._elementId, sample, preview);

        if (this.CustomRow.Visibility == Visibility.Visible && string.IsNullOrWhiteSpace(this.CustomEmoji.Text))
        {
            this.Save.IsEnabled = false;
            this.Message.Text = "Enter an emoji or choose another icon.";
        }
    }

    private void ShowPreviewSources(BranchStyleMatch match, bool selectedRuleOnly)
    {
        this.SampleHint.Visibility = selectedRuleOnly ? Visibility.Visible : Visibility.Collapsed;
        this.ColorScope.Text = match.Accent is { } accent ? Describe(accent) : "Not set";
        this.ColorPattern.Text = match.Accent?.Rule.Pattern ?? string.Empty;
        this.IconScope.Text = match.Icon is { } icon ? Describe(icon) : "Branch default";
        this.IconPattern.Text = match.Icon?.Rule.Pattern ?? string.Empty;
        this.IconSourceLabel.Text = match.Icon?.Rule.Icon == string.Empty ? "Icon hidden" : "Icon";
        this.PreviewSources.Visibility = Visibility.Visible;

        static string Describe(BranchStyleSource source) => source.IsGlobal ? "Global rule" : "Solution rule";
    }

    private sealed record RuleGroup(string Title, string Description);

    private sealed class Rule(LabelStyleRule value, LabelStylesEditor editor, bool isGlobal = false, bool suggested = false) : ObservableObject
    {
        private readonly LabelStyleRule _original = value;
        private string _pattern = value.Pattern;
        private string? _icon = value.Icon;
        private Color _accent = value.Accent.ToMediaColor();
        private Color _previewColor;

        public bool IsGlobal { get; } = isGlobal;

        public RuleGroup? Group => this.IsGlobal ? editor._globalGroup : editor._solutionGroup;

        public string Pattern
        {
            get => this._pattern;
            set
            {
                if (this.SetProperty(ref this._pattern, value))
                {
                    editor.Refresh();
                }
            }
        }

        [DependsOnProperty(nameof(Icon))]
        [DependsOnProperty(nameof(DisplayColor))]
        public FrameworkElement? SymbolImage => LabelSymbols.Create(this.Icon, this.DisplayColor);

        public string? Icon
        {
            get => this._icon;
            set
            {
                this.SetProperty(ref this._icon, value);
                editor.Refresh();
            }
        }

        public Color Accent
        {
            get => this._accent;
            set
            {
                if (this.SetProperty(ref this._accent, value))
                {
                    editor.Refresh();
                }
            }
        }

        [DependsOnProperty(nameof(Accent))]
        public Color DisplayColor
        {
            get => this.Accent.A > 0 ? this.Accent : this._previewColor;
            set => this.Accent = value;
        }

        internal void SetPreviewColor(Color color) => this.SetProperty(ref this._previewColor, color, nameof(this.DisplayColor));

        [DependsOnProperty(nameof(Pattern))]
        [DependsOnProperty(nameof(Icon))]
        [DependsOnProperty(nameof(Accent))]
        public bool IsSuggested => suggested && this.Value == this._original;

        internal LabelStyleRule Value => this._original with
        {
            Icon = this.Icon,
            Pattern = this.Pattern == this._original.Pattern ? this.Pattern : this.Pattern.Trim(),
            Accent = this.Accent == this._original.Accent.ToMediaColor() ? this._original.Accent :
                this.Accent.A == 0 ? System.Drawing.Color.Empty : this.Accent.ToDrawingColor(),
        };
    }
}
