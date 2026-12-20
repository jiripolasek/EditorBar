// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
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
    private readonly ObservableCollection<Rule> _rules = [];
    private readonly string _elementId;
    private readonly string _sample;
    private bool _solutionMode;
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
            this.Instructions.Text = "Each color, icon and emoji comes from the first matching style that sets it. " +
                "Use * for any text and ? for one character. Put specific patterns first.";
            this.Example.Text = "For example, main, release/* or Detached HEAD*";
            this.EmojiHint.Text = "Press Windows + . to choose an emoji. Blank emoji, Default icon and cleared color inherit from other matches.";
            this.Icon.ToolTip = "Default inherits the icon. None hides it.";
        }
        else
        {
            this.Example.Text = $"For example, {this._sample} or Sample*";
        }

        this.Icon.ItemsSource = Enum.GetValues(typeof(LabelIcon));
        foreach (var rule in settings.Rules)
        {
            this._rules.Add(new Rule(rule, this.Refresh));
        }

        this.Rules.ItemsSource = this._rules;
        this.Rules.SelectedIndex = this._rules.Count == 0 ? -1 : 0;
        this.Refresh();
    }

    internal ContextLabelSettings Settings => new(this._rules.Select(rule => rule.Value).ToImmutableArray());

    internal static LabelStylesEditor ForSolution(SolutionBranchMarks marks, string solution, string root, string? branch)
    {
        var editor = new LabelStylesEditor(BuiltInElementIds.GitBranchLabel, marks.Settings) { _solutionMode = true, _branch = branch };
        editor.Instructions.Text = $"Branch marks for {solution} in {root}. Saved locally in .vs. " +
            "Each color, icon and emoji comes from the exact branch first, then matching patterns in order, then layout styles.";
        editor.Instructions.ToolTip = marks.FilePath;
        editor.PatternLabel.Content = "_Branch name or pattern";
        editor.Example.Text = "Case-sensitive. Use * for any text (including /) and ? for one character. " +
            "Try feature/*-cmdpal-* or regex:^release/[0-9]+$";
        editor.Empty.Text = "Add a branch name or pattern to mark branches in this solution.";
        System.Windows.Automation.AutomationProperties.SetName(editor.Rules, "Branch marks in priority order");
        if (branch != null)
        {
            editor.AddCurrent.ToolTip = branch;
            var match = marks.Find(branch);
            var current = match == null ? editor.AddRule(branch) : editor._rules.First(rule => rule.Pattern == match.Pattern);
            editor.Rules.SelectedItem = current;
            editor.Rules.ScrollIntoView(current);
        }

        editor.Refresh();
        return editor;
    }

    private Rule AddRule(string branch)
    {
        var value = this._solutionMode ? LabelStyleRule.Default with { Pattern = branch } : LabelStyleRule.Default;
        var rule = new Rule(value, this.Refresh);
        this._rules.Add(rule);
        return rule;
    }

    internal bool? ShowModal()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = new ThemedDialogWindow
        {
            Title = this._solutionMode ? "Solution Branch Marks" : LayoutElementCatalog.Find(this._elementId)!.DisplayName + " styles",
            Width = 690,
            Height = this._solutionMode ? 580 : 510,
            MinWidth = 570,
            MinHeight = 340,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = this,
        };
        return dialog.ShowModal();
    }

    private void Add_OnClick(object sender, RoutedEventArgs e)
    {
        var rule = this.AddRule(sender == this.AddCurrent ? this._branch! : string.Empty);
        this.Rules.SelectedItem = rule;
        this.Rules.ScrollIntoView(rule);
        this.Pattern.Focus();
        this.Pattern.SelectAll();
    }

    private void Remove_OnClick(object sender, RoutedEventArgs e)
    {
        var index = this.Rules.SelectedIndex;
        this._rules.RemoveAt(index);
        this.Rules.SelectedIndex = Math.Min(index, this._rules.Count - 1);
    }

    private void Move_OnClick(object sender, RoutedEventArgs e)
    {
        var index = this.Rules.SelectedIndex;
        var target = index + (sender == this.Up ? -1 : 1);
        this._rules.Move(index, target);
        this.Rules.SelectedIndex = target;
        this.Rules.ScrollIntoView(this._rules[target]);
        this.Refresh();
    }

    private void ClearColor_OnClick(object sender, RoutedEventArgs e)
    {
        if (this.Rules.SelectedItem is Rule selected)
        {
            selected.Accent = default;
        }
    }

    private void Save_OnClick(object sender, RoutedEventArgs e) => Window.GetWindow(this)!.DialogResult = true;

    private void Rules_OnSelectionChanged(object sender, SelectionChangedEventArgs e) => this.Refresh();

    private void Refresh()
    {
        var index = this.Rules.SelectedIndex;
        var selected = this.Rules.SelectedItem as Rule;
        this.Empty.Visibility = this._rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        this.Details.IsEnabled = this.Remove.IsEnabled = selected != null;
        this.Up.IsEnabled = index > 0;
        this.Down.IsEnabled = index >= 0 && index < this._rules.Count - 1;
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

            this.Save.IsEnabled = error == null;
            this.Message.Text = error ?? string.Empty;
        }
        else
        {
            this.Save.IsEnabled = this._rules.All(rule => !string.IsNullOrWhiteSpace(rule.Pattern));
            this.Message.Text = !this.Save.IsEnabled ? "Enter a pattern for each style."
                : this._elementId != BuiltInElementIds.GitBranchLabel && this._rules.Take(this._rules.Count - 1).Any(rule => rule.Pattern.Trim() == "*")
                    ? "Styles after * will never match."
                    : string.Empty;
        }

        if (selected == null)
        {
            this.Preview.Content = null;
            return;
        }

        var sample = selected.Pattern.Trim();
        var resolvePreview = this._elementId == BuiltInElementIds.GitBranchLabel && this.Save.IsEnabled;
        if (this._solutionMode && this.Save.IsEnabled && this._branch != null && SolutionBranchMarks.Matches(sample, this._branch))
        {
            sample = this._branch;
        }
        else if (this._solutionMode && SolutionBranchMarks.IsRegex(sample))
        {
            // A sample name may match unrelated rules instead of this expression.
            sample = this._sample;
            resolvePreview = false;
        }
        else if (sample.Length == 0 || sample == "*")
        {
            sample = this._sample;
        }

        sample = sample.Replace("*", "sample").Replace("?", "1");
        var preview = selected.Value;
        if (resolvePreview)
        {
            var settings = this.Settings;
            var resolved = this._solutionMode
                ? SolutionBranchMarks.Resolve(settings, sample)
                : settings.MatchBranch(sample);
            preview = resolved ?? preview;
        }

        this.Preview.Content = ContextLabel.CreateContent(this._elementId, sample, preview);
    }

    private sealed class Rule(LabelStyleRule value, Action refresh) : ObservableObject
    {
        private string _pattern = value.Pattern;
        private LabelIcon _icon = value.Icon;
        private string _emoji = value.Emoji;
        private Color _accent = value.Accent.ToMediaColor();

        public string Pattern
        {
            get => this._pattern;
            set
            {
                if (this.SetProperty(ref this._pattern, value))
                {
                    refresh();
                }
            }
        }

        public LabelIcon Icon
        {
            get => this._icon;
            set
            {
                if (this.SetProperty(ref this._icon, value))
                {
                    refresh();
                }
            }
        }

        public string Emoji
        {
            get => this._emoji;
            set
            {
                if (this.SetProperty(ref this._emoji, value))
                {
                    refresh();
                }
            }
        }

        public Color Accent
        {
            get => this._accent;
            set
            {
                if (this.SetProperty(ref this._accent, value))
                {
                    refresh();
                }
            }
        }

        internal LabelStyleRule Value => new(
            this.Pattern.Trim(),
            this.Accent.A == 0 ? System.Drawing.Color.Empty : this.Accent.ToDrawingColor(),
            this.Icon,
            this.Emoji.Trim());
    }
}
