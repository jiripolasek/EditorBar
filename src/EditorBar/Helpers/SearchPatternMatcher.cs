// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using System.Text.RegularExpressions;

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class SearchPatternMatcher
{
    private readonly string _filter;
    private readonly Regex? _wildcardRegex;

    public SearchPatternMatcher(string filter, TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            throw new ArgumentException("Filter must not be empty.", nameof(filter));
        }

        this._filter = filter;
        this._wildcardRegex = ContainsWildcard(filter)
            ? CreateWildcardRegex(filter, timeout)
            : null;
    }

    public bool IsMatch(string? searchText)
    {
        var candidate = searchText ?? string.Empty;
        return this._wildcardRegex?.IsMatch(candidate) ??
               candidate.IndexOf(this._filter, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    private static bool ContainsWildcard(string filter)
    {
        return filter.IndexOfAny(['*', '?']) >= 0;
    }

    private static Regex CreateWildcardRegex(string filter, TimeSpan? timeout)
    {
        var patternBuilder = new StringBuilder(filter.Length * 2);
        bool pendingStar = false;
        foreach (var character in filter)
        {
            // IsMatch is unanchored, so only a single star between terms is needed.
            if (character == '*')
            {
                pendingStar = patternBuilder.Length > 0;
                continue;
            }

            if (pendingStar)
            {
                patternBuilder.Append(".*");
                pendingStar = false;
            }

            patternBuilder.Append(character == '?' ? "." : Regex.Escape(character.ToString()));
        }

        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.Singleline;
        return timeout.HasValue
            ? new Regex(patternBuilder.ToString(), options, timeout.Value)
            : new Regex(patternBuilder.ToString(), options);
    }
}
