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
        var profileId = FindMatchingRule(settings, GetExtension(filePath), isOfType)?.ProfileId ?? settings.DefaultProfileId;
        foreach (var profile in settings.Profiles)
        {
            if (string.Equals(profile.Id, profileId, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        throw new InvalidOperationException("The selected profile is missing from the configuration.");
    }

    internal static ProfileRule? FindMatchingRule(PortableConfiguration settings, string? extension, Func<string, bool> isOfType)
    {
        if (settings.Rules.IsDefaultOrEmpty)
        {
            return null;
        }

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

            if (rule.Kind == ProfileMatchKind.ContentType && MatchingContentType(rule, isOfType) != null)
            {
                return rule;
            }
        }

        return null;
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

    internal static string? GetExtension(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        // Virtual editor documents need not be valid file system paths.
        var dot = path!.LastIndexOf('.');
        return dot >= 0 && dot < path.Length - 1 && dot > path.LastIndexOf('\\') && dot > path.LastIndexOf('/')
            ? path.Substring(dot + 1)
            : null;
    }
}
