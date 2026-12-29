// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class SqlDialect
{
    internal const int HeaderLength = 2048;

    internal static OutlineFormat FromFile(string path, string? contentType)
    {
        string suffix = Path.GetExtension(path);
        if (suffix.Equals(".sql", StringComparison.OrdinalIgnoreCase) || suffix.Equals(".ddl", StringComparison.OrdinalIgnoreCase))
        {
            suffix = Path.GetExtension(Path.GetFileNameWithoutExtension(path));
        }

        // A generic SQL editor also opens files from unrelated database systems.
        return Parse(suffix.TrimStart('.')) ?? Parse(contentType) ?? OutlineFormat.Sql;
    }

    internal static OutlineFormat WithProject(OutlineFormat hint, string? projectPath) =>
        hint == OutlineFormat.Sql && string.Equals(Path.GetExtension(projectPath), ".sqlproj", StringComparison.OrdinalIgnoreCase)
            ? OutlineFormat.TransactSql
            : hint;

    internal static OutlineFormat WithHeader(OutlineFormat hint, string source) => FromHeader(source) ?? hint;

    internal static OutlineFormat? FromHeader(string source)
    {
        // Only leading comments can override a file or project hint.
        using var reader = new StringReader(source.Substring(0, Math.Min(source.Length, HeaderLength)));
        while (reader.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (!line.StartsWith("--", StringComparison.Ordinal))
            {
                break;
            }

            string comment = line.Substring(2).TrimStart();
            if (comment.StartsWith("dialect:", StringComparison.OrdinalIgnoreCase))
            {
                return Parse(comment.Substring(8).Trim());
            }
        }

        return null;
    }

    private static OutlineFormat? Parse(string? name) => name?.ToLowerInvariant() switch
    {
        "tsql" or "t-sql" or "mssql" or "sqlserver" => OutlineFormat.TransactSql,
        "postgres" or "postgresql" or "pgsql" or "psql" => OutlineFormat.PostgreSql,
        "mysql" or "mariadb" => OutlineFormat.MySql,
        "sqlite" or "sqlite3" => OutlineFormat.Sqlite,
        "generic" => OutlineFormat.Sql,
        _ => null
    };
}
