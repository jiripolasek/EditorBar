// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Parses alternatives in a rule while keeping a content type's internal spaces.</summary>
internal static class ProfilePatterns
{
    private static readonly char[] Separators = [',', ';'];

    internal static string[] Values(ProfileRule rule) => Values(rule.Kind, rule.Pattern);

    internal static string[] Values(ProfileMatchKind kind, string pattern) =>
        pattern.Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length != 0)
            .Select(value => Normalize(kind, value))
            .ToArray();

    internal static string Normalize(ProfileMatchKind kind, string value) =>
        kind == ProfileMatchKind.FileExtension && !value.StartsWith(".", StringComparison.Ordinal) ? "." + value : value;

    internal static string? Error(ProfileMatchKind kind, string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return "A matching pattern is required.";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in pattern!.Split(Separators))
        {
            var value = item.Trim();
            if (value.Length == 0 || (kind == ProfileMatchKind.FileExtension && value == "."))
            {
                return "Enter a file type between separators.";
            }

            if (!seen.Add(Normalize(kind, value)))
            {
                return $"Remove the duplicate entry '{value}'.";
            }
        }

        return null;
    }

    internal static bool IsList(string pattern) => pattern.IndexOfAny(Separators) >= 0;

    internal static (int Start, int End) TokenAt(string text, int caret)
    {
        var start = caret == 0 ? 0 : text.LastIndexOfAny(Separators, caret - 1) + 1;
        var end = text.IndexOfAny(Separators, caret);
        return (start, end < 0 ? text.Length : end);
    }
}
