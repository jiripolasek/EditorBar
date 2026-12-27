// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal enum OutlineDialect
{
    Automatic,
    GenericSql,
    TransactSql,
    PostgreSql,
    MySql,
    Sqlite,
    WindowsPowerShell,
    PowerShell7,
    C,
    Cpp
}
