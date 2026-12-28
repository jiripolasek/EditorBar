// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Configuration;

internal enum StructureFeature
{
    Outline,
    Breadcrumbs
}

internal static class StructurePreferences
{
    internal static readonly OutlineFormat[] Languages = Enum.GetValues(typeof(OutlineFormat))
        .Cast<OutlineFormat>().Select(Language).Distinct().OrderBy(DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();

    private static readonly HashSet<string> Keys = new(
        Languages.Cast<OutlineFormat?>().Append(null).SelectMany(language => new[]
        {
            Key(StructureFeature.Outline, language),
            Key(StructureFeature.Breadcrumbs, language)
        }),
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

    private static string Key(StructureFeature feature, OutlineFormat? language) =>
        language is { } format ? $"structure.{feature}.{Language(format)}" : $"structure.{feature}";

    internal static bool? Choice(this PortableConfiguration settings, StructureFeature feature, OutlineFormat? language) =>
        settings.Extras?.GetBoolean(Key(feature, language)) ?? (language == null ? true : (bool?)null);

    internal static bool IsEnabled(this PortableConfiguration settings, StructureFeature feature, OutlineFormat? language) =>
        settings.Choice(feature, language) ?? settings.Choice(feature, null) == true;

    internal static PortableConfiguration WithChoice(
        this PortableConfiguration settings, StructureFeature feature, OutlineFormat? language, bool? enabled)
    {
        // Defaults are on. Explicit language choices survive subsequent default changes.
        var value = language == null && enabled != false ? null : enabled;
        return settings with { Extras = PortableExtras.WithBoolean(settings.Extras, Key(feature, language), value) };
    }

    internal static PortableConfiguration EnableOutline(this PortableConfiguration settings, OutlineFormat language) =>
        settings.IsEnabled(StructureFeature.Outline, language)
            ? settings
            : settings.WithChoice(StructureFeature.Outline, language, settings.IsEnabled(StructureFeature.Outline, null) ? null : true);
}
