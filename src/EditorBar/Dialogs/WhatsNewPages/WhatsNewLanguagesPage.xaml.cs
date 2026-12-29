// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewLanguagesPage : WhatsNewPageControl
{
    /// <summary>Initializes a new instance of the <see cref="WhatsNewLanguagesPage" /> class.</summary>
    public WhatsNewLanguagesPage()
    {
        this.InitializeComponent();
        this.Heading = $"{StructurePreferences.Languages.Length} languages and file types";
        this.LanguageGroups.ItemsSource = StructurePreferences.Languages
            .GroupBy(Category)
            .OrderBy(group => group.Key.Order)
            .Select(group => new
            {
                group.Key.Title,
                group.Key.Icon,
                Languages = string.Join(", ", group.Select(DisplayName))
            });
    }

    private static string DisplayName(OutlineFormat language) => language == OutlineFormat.Sql
        ? "SQL (including SQL Server, PostgreSQL, MySQL and SQLite)"
        : StructurePreferences.DisplayName(language);

    private static (int Order, string Title, ImageMoniker Icon) Category(OutlineFormat language) => language switch
    {
        OutlineFormat.Css or OutlineFormat.Html or OutlineFormat.JavaScript or OutlineFormat.Less or OutlineFormat.Razor
            or OutlineFormat.Scss or OutlineFormat.Svelte or OutlineFormat.TypeScript or OutlineFormat.Tsx or OutlineFormat.Vue
            => (1, "Web", KnownMonikers.Web),
        OutlineFormat.EditorConfig or OutlineFormat.Ini or OutlineFormat.Json or OutlineFormat.Markdown or OutlineFormat.Protobuf
            or OutlineFormat.Toml or OutlineFormat.Xml or OutlineFormat.Yaml => (2, "Documents and data", KnownMonikers.Document),
        OutlineFormat.Bash or OutlineFormat.PowerShell or OutlineFormat.PowerShellData => (3, "Shell", KnownMonikers.Console),
        OutlineFormat.Bicep or OutlineFormat.CMake or OutlineFormat.Dockerfile => (4, "Build and deploy", KnownMonikers.BuildSolution),
        OutlineFormat.Sql => (5, "Databases", KnownMonikers.Database),
        _ => (0, "Source code", KnownMonikers.Code)
    };
}
