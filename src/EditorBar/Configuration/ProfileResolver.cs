// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Resolves a complete profile for the current editor and document.</summary>
internal static class ProfileResolver
{
    internal static EditorBarProfile Resolve(PortableConfiguration settings, string? filePath, Func<string, bool> isOfType)
    {
        var profileId = FindMatchingRule(settings, GetFileName(filePath), isOfType)?.ProfileId ?? settings.DefaultProfileId;
        foreach (var profile in settings.Profiles)
        {
            if (string.Equals(profile.Id, profileId, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        throw new InvalidOperationException("The selected profile is missing from the configuration.");
    }

    internal static ProfileRule? FindMatchingRule(PortableConfiguration settings, string? fileName, Func<string, bool> isOfType)
    {
        if (settings.Rules.IsDefaultOrEmpty)
        {
            return null;
        }

        var extension = GetExtension(fileName);
        foreach (var rule in settings.Rules)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Pattern))
            {
                continue;
            }

            if (rule.Kind == ProfileMatchKind.FileExtension && MatchesExtension(rule.Pattern, extension))
            {
                return rule;
            }

            if (rule.Kind == ProfileMatchKind.FileNamePattern && MatchingFileNamePattern(rule, fileName) != null)
            {
                return rule;
            }

            if (rule.Kind == ProfileMatchKind.ContentType && MatchingContentType(rule, isOfType) != null)
            {
                return rule;
            }
        }

        return null;
    }

    internal static string? MatchingFileNamePattern(ProfileRule rule, string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        if (!ProfilePatterns.IsList(rule.Pattern))
        {
            var pattern = rule.Pattern.Trim();
            return MatchesFileName(pattern, fileName!) ? pattern : null;
        }

        foreach (var pattern in ProfilePatterns.Values(rule))
        {
            if (MatchesFileName(pattern, fileName!))
            {
                return pattern;
            }
        }

        return null;
    }

    internal static bool MatchesFileName(string pattern, string fileName) =>
        MatchesWildcard(pattern, fileName, ignoreCase: true);

    internal static bool MatchesWildcard(string pattern, string value, bool ignoreCase)
    {
        var token = 0;
        var index = 0;
        var afterStar = -1;
        var retry = 0;
        while (index < value.Length)
        {
            if (token < pattern.Length && pattern[token] == '*')
            {
                afterStar = ++token;
                retry = index;
            }
            else if (token < pattern.Length && (pattern[token] == '?' || pattern[token] == value[index] ||
                (ignoreCase && char.ToUpperInvariant(pattern[token]) == char.ToUpperInvariant(value[index]))))
            {
                token++;
                index++;
            }
            else if (afterStar >= 0)
            {
                // Let the last star consume one more character and retry its suffix.
                token = afterStar;
                index = ++retry;
            }
            else
            {
                return false;
            }
        }

        while (token < pattern.Length && pattern[token] == '*')
        {
            token++;
        }

        return token == pattern.Length;
    }

    internal static string? MatchingContentType(ProfileRule rule, Func<string, bool> isOfType)
    {
        if (!ProfilePatterns.IsList(rule.Pattern))
        {
            var name = rule.Pattern.Trim();
            return isOfType(name) ? name : null;
        }

        foreach (var name in ProfilePatterns.Values(rule))
        {
            if (isOfType(name))
            {
                return name;
            }
        }

        return null;
    }

    internal static bool MatchesExtension(string pattern, string? extension)
    {
        if (extension == null)
        {
            return false;
        }

        if (!ProfilePatterns.IsList(pattern))
        {
            var value = pattern.Trim();
            return string.Equals(value.StartsWith(".", StringComparison.Ordinal) ? value.Substring(1) : value, extension, StringComparison.OrdinalIgnoreCase);
        }

        var expected = "." + extension;
        foreach (var value in ProfilePatterns.Values(ProfileMatchKind.FileExtension, pattern))
        {
            if (string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static string? GetFileName(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        // Virtual editor documents need not be valid file system paths.
        var start = Math.Max(path!.LastIndexOf('\\'), path.LastIndexOf('/')) + 1;
        return start == path.Length ? null : path.Substring(start);
    }

    internal static string? GetExtension(string? fileName)
    {
        var dot = fileName?.LastIndexOf('.') ?? -1;
        return dot >= 0 && dot < fileName!.Length - 1 ? fileName.Substring(dot + 1) : null;
    }
}
