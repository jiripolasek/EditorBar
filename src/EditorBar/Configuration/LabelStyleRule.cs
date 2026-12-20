// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record LabelStyleRule(string Pattern, Color Accent, LabelIcon Icon, string Emoji)
{
    internal static readonly LabelStyleRule Default = new("*", Color.Empty, LabelIcon.Default, string.Empty);

    private bool IsComplete => this.Accent.A > 0 && this.Icon != LabelIcon.Default && !string.IsNullOrWhiteSpace(this.Emoji);

    internal static LabelStyleRule? Resolve(IEnumerable<LabelStyleRule> matches, LabelStyleRule? preferred = null)
    {
        if (preferred is { IsComplete: true })
        {
            return preferred;
        }

        var result = preferred;
        foreach (var rule in matches)
        {
            result = result == null ? rule : result with
            {
                Accent = result.Accent.A == 0 ? rule.Accent : result.Accent,
                Icon = result.Icon == LabelIcon.Default ? rule.Icon : result.Icon,
                Emoji = string.IsNullOrWhiteSpace(result.Emoji) ? rule.Emoji : result.Emoji,
            };

            if (result.IsComplete)
            {
                break;
            }
        }

        return result;
    }
}
