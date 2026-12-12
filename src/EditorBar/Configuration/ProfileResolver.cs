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
        var profileId = settings.DefaultProfileId;
        var extension = GetExtension(filePath);
        foreach (var rule in settings.Rules)
        {
            var pattern = rule.Pattern.Trim();
            var matches = rule.Kind switch
            {
                ProfileMatchKind.ContentType => isOfType(pattern),
                ProfileMatchKind.FileExtension => extension != null &&
                    string.Equals(extension, pattern.StartsWith(".", StringComparison.Ordinal) ? pattern.Substring(1) : pattern, StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
            if (matches)
            {
                profileId = rule.ProfileId;
                break;
            }
        }

        foreach (var profile in settings.Profiles)
        {
            if (string.Equals(profile.Id, profileId, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        throw new InvalidOperationException("The selected profile is missing from the configuration.");
    }

    private static string? GetExtension(string? path)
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
