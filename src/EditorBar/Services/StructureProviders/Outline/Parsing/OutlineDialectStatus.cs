// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed record OutlineDialectStatus(
    string Name,
    string Detected,
    bool IsOverride,
    string Description,
    bool HasPowerShell7 = false)
{
    internal static OutlineDialectStatus Sql(OutlineFormat format, OutlineFormat hint, string header, OutlineDialect choice)
    {
        var directive = SqlDialect.FromHeader(header);
        var detected = (directive ?? hint).SqlName();
        var reason = directive != null ? "Detected from the file header."
            : format != hint ? "Detected from the SQL project."
            : format == OutlineFormat.Sql ? "No specific SQL dialect detected."
            : "Detected from the file name or editor.";
        return Describe(OutlineDialects.ExplicitSql(choice)?.SqlName(), detected, reason);
    }

    internal static OutlineDialectStatus Header(OutlineFormat hint, OutlineDialect choice)
    {
        var detected = hint == OutlineFormat.C ? "C" : "C++";
        var selected = OutlineDialects.ResolveHeader(hint, choice) == OutlineFormat.C ? "C" : "C++";
        return Describe(
            choice == OutlineDialect.Automatic ? null : selected,
            detected,
            hint == OutlineFormat.C ? "The editor identifies this header as C." : "Headers default to C++.");
    }

    internal static OutlineDialectStatus PowerShell(bool modern, OutlineDialect choice)
    {
        const string latest = "PowerShell 7";
        const string legacy = "Windows PowerShell 5.1";
        if (!modern && choice == OutlineDialect.PowerShell7)
        {
            return new(legacy, legacy, true, "PowerShell 7 is selected for this file but unavailable. Using Windows PowerShell 5.1.");
        }

        string? selected = choice switch
        {
            OutlineDialect.PowerShell7 => latest,
            OutlineDialect.WindowsPowerShell => legacy,
            _ => null
        };
        var reason = modern ? "Automatically using the latest available stable PowerShell 7."
            : "PowerShell 7 is unavailable. Automatically using Windows PowerShell 5.1.";
        return Describe(selected, modern ? latest : legacy, reason) with { HasPowerShell7 = modern };
    }

    private static OutlineDialectStatus Describe(string? selected, string detected, string reason) =>
        selected == null
            ? new(detected, detected, false, reason)
            : new(selected, detected, true, $"Selected for this file. Automatic would use {detected}.");
}
