// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class OutlineProtocol
{
    public const int DocumentSlots = 2;
    public const byte Uncached = byte.MaxValue;
    public const byte Release = 0xFE;
    public const byte Locate = 0xFD;
    public const int MaxCharacters = 512 * 1024;
    public const int MaxNodes = 10000;
    public const int MaxDepth = 128;

    // Only focused, bounded paths may exceed the ordinary outline depth.
    public const int MaxLocateDepth = 512;

    public static bool UsesRoslyn(this OutlineFormat format) =>
        format is OutlineFormat.CSharp or OutlineFormat.CSharpScript or OutlineFormat.VisualBasic;

    public static bool UsesWorker(this OutlineFormat format) =>
        format is OutlineFormat.Yaml or OutlineFormat.PowerShell or OutlineFormat.PowerShellData ||
        format.IsSql() || format.UsesTreeSitter();

    public static bool IsSql(this OutlineFormat format) =>
        format is OutlineFormat.Sql or OutlineFormat.TransactSql or OutlineFormat.PostgreSql or OutlineFormat.MySql or OutlineFormat.Sqlite;

    public static bool UsesTreeSitter(this OutlineFormat format) =>
        format is OutlineFormat.Python or OutlineFormat.JavaScript or OutlineFormat.TypeScript or OutlineFormat.Tsx
            or OutlineFormat.Bash or OutlineFormat.Css or OutlineFormat.Go or OutlineFormat.Java
            or OutlineFormat.Php or OutlineFormat.Ruby or OutlineFormat.Rust or OutlineFormat.C or OutlineFormat.Cpp
            or OutlineFormat.Html or OutlineFormat.Razor or OutlineFormat.Vue or OutlineFormat.Svelte;
}
