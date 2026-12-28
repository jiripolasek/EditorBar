// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Configuration;

internal static class StructurePreferences
{
    // Keep the outline key so existing language choices also apply to document structure.
    private const string DefaultKey = "structure.Outline";

    internal static readonly OutlineFormat[] Languages = Enum.GetValues(typeof(OutlineFormat))
        .Cast<OutlineFormat>().Select(Language).Distinct().OrderBy(DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();

    // Recognize retired breadcrumb keys from the preview without applying them or flagging a newer sync format.
    private static readonly HashSet<string> Keys = new(
        Languages.Select(Key).Append(DefaultKey)
            .Concat(Languages.Select(language => $"structure.Breadcrumbs.{language}")).Append("structure.Breadcrumbs"),
        StringComparer.Ordinal);

    internal static bool IsKnown(string key) => Keys.Contains(key);

    // A SQL dialect can change with the project or the contents of the document.
    private static OutlineFormat Language(OutlineFormat format) => format switch
    {
        OutlineFormat.TransactSql or OutlineFormat.PostgreSql or OutlineFormat.MySql or OutlineFormat.Sqlite => OutlineFormat.Sql,
        _ => format
    };

    internal static string DisplayName(OutlineFormat format) => Language(format) switch
    {
        OutlineFormat.CSharp => "C#",
        OutlineFormat.CSharpScript => "C# script",
        OutlineFormat.Cpp => "C++",
        OutlineFormat.Css => "CSS",
        OutlineFormat.FSharp => "F#",
        OutlineFormat.Html => "HTML",
        OutlineFormat.Ini => "INI",
        OutlineFormat.JavaScript => "JavaScript / JSX",
        OutlineFormat.Json => "JSON / JSONC",
        OutlineFormat.Php => "PHP",
        OutlineFormat.PowerShellData => "PowerShell data",
        OutlineFormat.Protobuf => "Protocol Buffers",
        OutlineFormat.Scss => "SCSS",
        OutlineFormat.Sql => "SQL",
        OutlineFormat.Toml => "TOML",
        OutlineFormat.Tsx => "TSX",
        OutlineFormat.VisualBasic => "Visual Basic",
        OutlineFormat.Xml => "XML / XAML / MSBuild",
        OutlineFormat.Yaml => "YAML",
        _ => format.ToString()
    };

    private static string Key(OutlineFormat language) => $"{DefaultKey}.{Language(language)}";

    internal static bool? StructureOverride(this PortableConfiguration settings, OutlineFormat language) =>
        settings.Extras?.GetBoolean(Key(language));

    internal static bool IsStructureEnabled(this PortableConfiguration settings, OutlineFormat? language) =>
        language is { } format && settings.StructureOverride(format) is { } enabled
            ? enabled
            : settings.Extras?.GetBoolean(DefaultKey) ?? true;

    internal static PortableConfiguration WithStructureEnabled(this PortableConfiguration settings, OutlineFormat? language, bool? enabled)
    {
        var key = language is { } format ? Key(format) : DefaultKey;
        var value = language == null && enabled != false ? null : enabled;
        return settings with { Extras = PortableExtras.WithBoolean(settings.Extras, key, value) };
    }

    internal static PortableConfiguration EnableStructure(this PortableConfiguration settings, OutlineFormat language) =>
        settings.IsStructureEnabled(language)
            ? settings
            : settings.WithStructureEnabled(language, settings.IsStructureEnabled(null) ? null : true);
}
