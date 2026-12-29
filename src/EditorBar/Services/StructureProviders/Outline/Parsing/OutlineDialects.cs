// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class OutlineDialects
{
    internal static bool IsPowerShell(this OutlineFormat format) =>
        format is OutlineFormat.PowerShell or OutlineFormat.PowerShellData;

    internal static bool IsCFamily(this OutlineFormat format) => format is OutlineFormat.C or OutlineFormat.Cpp;

    internal static bool HasDialect(this OutlineFormat format, string path) =>
        format.IsCFamily()
            ? Path.GetExtension(path)?.ToLowerInvariant() is ".h" or ".hh" or ".hpp" or ".hxx" or ".h++" or ".inl" or ".ipp" or ".tpp"
            : format.Supports(OutlineDialect.Automatic);

    internal static OutlineFormat ResolveHeader(OutlineFormat hint, OutlineDialect choice) => choice switch
    {
        OutlineDialect.C => OutlineFormat.C,
        OutlineDialect.Cpp => OutlineFormat.Cpp,
        _ => hint
    };

    internal static bool Supports(this OutlineFormat format, OutlineDialect choice) => choice switch
    {
        OutlineDialect.Automatic => format.IsSql() || format.IsPowerShell() || format.IsCFamily(),
        OutlineDialect.C or OutlineDialect.Cpp => format.IsCFamily(),
        OutlineDialect.WindowsPowerShell or OutlineDialect.PowerShell7 => format.IsPowerShell(),
        OutlineDialect.GenericSql or OutlineDialect.TransactSql or OutlineDialect.PostgreSql
            or OutlineDialect.MySql or OutlineDialect.Sqlite => format.IsSql(),
        _ => false
    };

    internal static OutlineFormat ResolveSql(OutlineFormat hint, string source, OutlineDialect choice) =>
        ExplicitSql(choice) ?? SqlDialect.WithHeader(hint, source);

    internal static OutlineFormat? ExplicitSql(OutlineDialect choice) => choice switch
    {
        OutlineDialect.GenericSql => OutlineFormat.Sql,
        OutlineDialect.TransactSql => OutlineFormat.TransactSql,
        OutlineDialect.PostgreSql => OutlineFormat.PostgreSql,
        OutlineDialect.MySql => OutlineFormat.MySql,
        OutlineDialect.Sqlite => OutlineFormat.Sqlite,
        _ => null
    };

    internal static string SqlName(this OutlineFormat format) => format switch
    {
        OutlineFormat.TransactSql => "SQL Server",
        OutlineFormat.PostgreSql => "PostgreSQL",
        OutlineFormat.MySql => "MySQL / MariaDB",
        OutlineFormat.Sqlite => "SQLite",
        _ => "Generic SQL"
    };
}
