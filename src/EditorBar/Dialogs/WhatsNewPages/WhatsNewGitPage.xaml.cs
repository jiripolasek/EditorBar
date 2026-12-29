// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Controls;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewGitPage : WhatsNewPageControl
{
    private static readonly ContextLabelSettings Rules = new(ImmutableArray.Create(
        new LabelStyleRule("main", Color.MediumSeaGreen, "\u25CF"),
        new LabelStyleRule("feature/*", Color.DodgerBlue, "\u2605"),
        new LabelStyleRule("fix/*", Color.DarkOrange, "\u25C6")));

    /// <summary>Initializes a new instance of the <see cref="WhatsNewGitPage" /> class.</summary>
    public WhatsNewGitPage()
    {
        this.InitializeComponent();
        this.Worktrees.ItemsSource = new[]
        {
            new SampleWorktree("main", "Store"),
            new SampleWorktree("feature/order-history", "Store-History"),
            new SampleWorktree("fix/checkout", "Store-Checkout")
        };
        this.Worktrees.SelectedIndex = 1;
    }

    private void WorktreeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (this.Worktrees.SelectedItem is SampleWorktree sample)
        {
            var rule = Rules.MatchBranch(sample.Branch) ?? LabelStyleRule.Default;
            this.RulePattern.Text = rule.Pattern;
            this.BranchLabel.Content = ContextLabel.CreateContent(BuiltInElementIds.GitBranchLabel, sample.Branch, rule);
        }
    }

    private sealed record SampleWorktree(string Branch, string Folder)
    {
        public string Path => $@"C:\Code\{this.Folder}";

        public override string ToString() => this.Branch;
    }
}
