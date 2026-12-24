// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;

namespace JPSoftworks.EditorBar.Configuration;

// A null icon inherits, an empty icon hides it, and any other value is a shape or emoji.
internal sealed record LabelStyleRule(string Pattern, Color Accent, string? Icon)
{
    internal static readonly LabelStyleRule Default = new("*", Color.Empty, null);

    internal static bool IsValidIcon(string? icon) =>
        icon is null or "" || (!string.IsNullOrWhiteSpace(icon) && !icon.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'));
}

internal readonly record struct BranchStyleSource(LabelStyleRule Rule, bool IsGlobal);

internal struct BranchStyleMatch
{
    internal LabelStyleRule? Style { get; private set; }

    internal BranchStyleSource? Accent { get; private set; }

    internal BranchStyleSource? Icon { get; private set; }

    internal BranchStyleMatch(LabelStyleRule? preferred)
    {
        if (preferred != null)
        {
            this.Apply(preferred, isGlobal: false);
        }
    }

    private readonly bool IsComplete => this.Accent != null && this.Icon != null;

    internal void Apply(IEnumerable<LabelStyleRule> matches, bool isGlobal)
    {
        if (this.IsComplete)
        {
            return;
        }

        foreach (var rule in matches)
        {
            this.Apply(rule, isGlobal);
            if (this.IsComplete)
            {
                break;
            }
        }
    }

    private void Apply(LabelStyleRule rule, bool isGlobal)
    {
        var source = new BranchStyleSource(rule, isGlobal);
        if (rule.Accent.A > 0)
        {
            this.Accent ??= source;
        }

        if (rule.Icon != null)
        {
            this.Icon ??= source;
        }

        this.Style = this.Style == null ? rule : this.Style with
        {
            Accent = this.Accent?.Rule.Accent ?? rule.Accent,
            Icon = this.Icon?.Rule.Icon,
        };
    }
}
