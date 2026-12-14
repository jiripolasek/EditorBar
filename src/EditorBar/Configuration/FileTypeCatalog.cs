// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Provides completions for the current entry of a file type rule.</summary>
internal sealed class FileTypeCatalog
{
    private readonly string[] _extensions;
    private readonly string[] _contentTypes;

    internal FileTypeCatalog(IEnumerable<string> extensions, IEnumerable<string> contentTypes)
    {
        this._extensions = Prepare(ProfileMatchKind.FileExtension, extensions);
        this._contentTypes = Prepare(ProfileMatchKind.ContentType, contentTypes);
    }

    internal static FileTypeCatalog Fallback { get; } = new(
        [".cs", ".csx", ".csproj", ".cpp", ".h", ".vb", ".fs", ".xaml", ".xml", ".json", ".razor", ".js", ".ts", ".html", ".css", ".md", ".txt"],
        ["CSharp", "Basic", "C/C++", "XAML", "XML", "JSON", "TypeScript", "JavaScript", "code", "text"]);

    internal string[] Suggest(ProfileMatchKind kind, string text, int caret)
    {
        var (start, end) = ProfilePatterns.TokenAt(text, caret);
        var prefix = ProfilePatterns.Normalize(kind, text.Substring(start, caret - start).Trim());
        var used = ProfilePatterns.Values(kind, text.Remove(start, end - start));
        var options = kind == ProfileMatchKind.FileExtension ? this._extensions : this._contentTypes;
        return options.Where(option => option.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && !used.Contains(option, StringComparer.OrdinalIgnoreCase))
            .Take(40)
            .ToArray();
    }

    internal static (string Text, int Caret) Complete(string text, int caret, string value)
    {
        var (start, end) = ProfilePatterns.TokenAt(text, caret);
        var before = text.Substring(0, start) + (start == 0 ? string.Empty : " ") + value;
        return (before + text.Substring(end), before.Length);
    }

    private static string[] Prepare(ProfileMatchKind kind, IEnumerable<string> items) => items
        .Where(value => !string.IsNullOrWhiteSpace(value) && !ProfilePatterns.IsList(value))
        .Select(value => ProfilePatterns.Normalize(kind, value.Trim()))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
