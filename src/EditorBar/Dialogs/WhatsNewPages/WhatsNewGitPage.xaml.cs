// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using System.Windows;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers.Presentation;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewGitPage : WhatsNewPageControl
{
    /// <summary>Initializes a new instance of the <see cref="WhatsNewGitPage" /> class.</summary>
    public WhatsNewGitPage()
    {
        this.InitializeComponent();
        this.Rules.ItemsSource = new[]
        {
            new SampleRule("feature/*", "feature/order-history", "Blue star", Color.DodgerBlue, "\u2605"),
            new SampleRule("fix/*", "fix/checkout", "Orange diamond", Color.DarkOrange, "\u25C6"),
            new SampleRule("main", "main", "Green circle", Color.MediumSeaGreen, "\u25CF")
        };
    }

    private sealed class SampleRule(string pattern, string branch, string symbolName, Color accent, string icon) : ObservableObject
    {
        private readonly ContextLabelSettings _settings = new(ImmutableArray.Create(new LabelStyleRule(pattern, accent, icon)));
        private bool _enabled = true;

        public string Pattern => pattern;

        public string SymbolName => symbolName;

        public string ToggleName => $"Apply {symbolName} to {pattern}";

        public FrameworkElement? Symbol => LabelSymbols.Create(icon, accent.ToMediaColor());

        public bool Enabled
        {
            get => this._enabled;
            set => this.SetProperty(ref this._enabled, value);
        }

        [DependsOnProperty(nameof(Enabled))]
        public FrameworkElement BranchLabel
        {
            get
            {
                var style = this.Enabled ? this._settings.MatchBranch(branch) : null;
                return ContextLabel.CreateContent(BuiltInElementIds.GitBranchLabel, branch, style ?? LabelStyleRule.Default);
            }
        }
    }
}
