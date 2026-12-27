// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class SqlOutlineTests
{
    [Theory]
    [InlineData("schema.sql", "SQL Server Tools", "Sql")]
    [InlineData("schema.ddl", null, "Sql")]
    [InlineData("init.tsql", null, "TransactSql")]
    [InlineData("sales.mssql.sql", "PostgreSQL", "TransactSql")]
    [InlineData("init.pgsql", null, "PostgreSql")]
    [InlineData("init.psql", null, "PostgreSql")]
    [InlineData("init.sql", "PostgreSQL", "PostgreSql")]
    [InlineData("init.postgres.SQL", "SQL Server Tools", "PostgreSql")]
    [InlineData("sales.mysql", null, "MySql")]
    [InlineData("schema.mariadb.sql", null, "MySql")]
    [InlineData("schema.sqlite.sql", null, "Sqlite")]
    public void ResolvesDialectBeforeChoosingWorker(string path, string? contentType, string expected)
    {
        var format = OutlineParser.GetFormat(path, contentType);
        Assert.Equal(expected, format.ToString());
        Assert.True(format!.Value.UsesWorker());
        Assert.False(format.Value.UsesTreeSitter());
    }

    [Fact]
    public void HonorsExplicitHintsWithoutClaimingBinaryDatabases()
    {
        Assert.Null(OutlineParser.GetFormat("routes.sqlite"));
        Assert.Null(OutlineParser.GetFormat("data.db"));
        var project = SqlDialect.WithProject(OutlineFormat.Sql, "Routes.SQLPROJ");
        Assert.Equal(OutlineFormat.TransactSql, project);
        Assert.Equal(OutlineFormat.Sql, SqlDialect.WithProject(OutlineFormat.Sql, "App.csproj"));
        Assert.Equal(OutlineFormat.MySql, SqlDialect.WithProject(OutlineFormat.MySql, "Routes.sqlproj"));
        Assert.Equal(OutlineFormat.PostgreSql, SqlDialect.WithHeader(project, "-- demo\n\n-- Dialect: postgres\n"));
        Assert.Equal(project, SqlDialect.WithHeader(project, "select 1;\n-- dialect: mysql"));
        Assert.Equal(project, SqlDialect.WithHeader(project, "-- dialect: unknown"));
    }

    [Theory]
    [InlineData("GenericSql", "Sql")]
    [InlineData("TransactSql", "TransactSql")]
    [InlineData("PostgreSql", "PostgreSql")]
    [InlineData("MySql", "MySql")]
    [InlineData("Sqlite", "Sqlite")]
    [InlineData("Automatic", "PostgreSql")]
    public void FileChoiceOverridesHeaderAndFileHint(string choice, string expected)
    {
        var selected = (OutlineDialect)Enum.Parse(typeof(OutlineDialect), choice);
        Assert.True(OutlineFormat.Sql.Supports(selected));
        Assert.False(OutlineFormat.Markdown.Supports(selected));
        const string header = "-- dialect: postgres";
        var resolved = OutlineDialects.ResolveSql(OutlineFormat.TransactSql, header, selected);
        Assert.Equal(expected, resolved.ToString());

        var status = OutlineDialectStatus.Sql(OutlineFormat.Sql, OutlineFormat.TransactSql, header, selected);
        Assert.Equal(resolved.SqlName(), status.Name);
        Assert.Equal("PostgreSQL", status.Detected);
        Assert.Equal(selected != OutlineDialect.Automatic, status.IsOverride);
        Assert.Contains(status.IsOverride ? "PostgreSQL" : "header", status.Description);
    }

    [Fact]
    public void PinDistinguishesAnExplicitSelectionEvenWhenItMatchesAutomatic()
    {
        var automatic = OutlineDialectStatus.Sql(OutlineFormat.Sql, OutlineFormat.TransactSql, "", OutlineDialect.Automatic);
        var pinned = OutlineDialectStatus.Sql(OutlineFormat.Sql, OutlineFormat.TransactSql, "", OutlineDialect.TransactSql);
        Assert.Equal(automatic.Name, pinned.Name);
        Assert.Contains("project", automatic.Description);
        Assert.False(automatic.IsOverride);
        Assert.True(pinned.IsOverride);
    }

#if NET48
    [Fact]
    public async Task SwitchingDialectReparsesUnchangedSqlAndAutomaticRestoresHeader()
    {
        const string text = "-- dialect: postgres\nCREATE TABLE [route] (distance int);";
        var document = new object();
        Task<OutlineNode> Parse(OutlineDialect choice) => OutlineWorker.ParseAsync(
            document, OutlineFormat.MySql, text, CancellationToken.None, dialect: choice);

        Assert.Empty((await Parse(OutlineDialect.Automatic)).Children);
        Assert.Equal("[route]", Assert.Single((await Parse(OutlineDialect.TransactSql)).Children).Name);
        Assert.Equal("[route]", Assert.Single((await Parse(OutlineDialect.GenericSql)).Children).Name);
        Assert.Empty((await Parse(OutlineDialect.Automatic)).Children);
    }

    [Fact]
    public async Task MapsColumnsAndConstraintsWithExactUtf16Ranges()
    {
        const string text = "-- \uD83C\uDF3F CREATE TABLE fake (bad int);\r\n" +
            "CREATE TABLE public.trails (\r\n  id integer PRIMARY KEY,\r\n" +
            "  \"Height (m)\" decimal(9, 2) DEFAULT round(12.5, 1),\r\n" +
            "  note text DEFAULT 'create view phantom as select 1;',\r\n" +
            "  CONSTRAINT unique_id UNIQUE (id, note), CHECK (id > 0)\r\n);\r\n" +
            "CREATE VIEW summary (trail_id, info) AS SELECT id, note FROM public.trails;";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "public.trails", "summary" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { "id", "\"Height (m)\"", "note" }, root.Children[0].Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Table, root.Children[0].Kind);
        Assert.Equal(OutlineKind.View, root.Children[1].Kind);
        var column = AssertPath(root, text, "12.5", "public.trails/\"Height (m)\"");
        Assert.Equal(OutlineKind.Column, column.Kind);
        Assert.Equal(text.IndexOf("\"Height", StringComparison.Ordinal), column.NameSpan.Start);
        AssertPath(root, text, "phantom", "public.trails/note");
        AssertPath(root, text, "unique_id", "public.trails");
        AssertPath(root, text, "info", "summary/info");
    }

    [Fact]
    public async Task TransactSqlKeepsProcedureBodyUntilGoAndDoesNotSplitOnStrings()
    {
        const string text = "CREATE OR ALTER PROC [dbo].[GetTrail]\r\n" +
            "  @height decimal(8, 2) = 123, @name nvarchar(40)\r\n" +
            "AS\r\nBEGIN\r\n  SELECT 'text\r\nGO\r\ntext';\r\n" +
            "  CREATE TABLE #local (n int);\r\n  SELECT * FROM #local;\r\nEND;\r\nGO 2 -- batch\r\n" +
            "CREATE TABLE [dbo].[Trail]]Data] ([run] int, title nvarchar(70));\r\nGO";
        var root = await ParseAsync(text, OutlineFormat.TransactSql);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "[dbo].[GetTrail]", "[dbo].[Trail]]Data]" }, root.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Procedure, root.Children[0].Kind);
        Assert.Equal(OutlineKind.Parameter, AssertPath(root, text, "123", "[dbo].[GetTrail]/@height").Kind);
        AssertPath(root, text, "nvarchar(40)", "[dbo].[GetTrail]/@name");
        AssertPath(root, text, "FROM #local", "[dbo].[GetTrail]");
        AssertPath(root, text, "70", "[dbo].[Trail]]Data]/title");
        Assert.Empty(root.PathAt(text.IndexOf("GO 2", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PostgreSqlSkipsDollarQuotedBodiesAndNestedComments()
    {
        const string text = "/* one /* two */ CREATE TABLE fake(i int); */\n" +
            "CREATE OR REPLACE FUNCTION guide.climb(gain numeric, pace numeric) RETURNS numeric " +
            "AS $trail$\nBEGIN\n CREATE TABLE hidden (x int); RETURN gain / pace;\nEND;\n$trail$ LANGUAGE plpgsql;\n" +
            "DO $$ BEGIN CREATE TABLE invisible (a int); END; $$;\n" +
            "CREATE MATERIALIZED VIEW \"Progress\" AS SELECT 1;";
        var root = await ParseAsync(text, OutlineFormat.PostgreSql);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "guide.climb", "\"Progress\"" }, root.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Function, root.Children[0].Kind);
        AssertPath(root, text, "pace numeric", "guide.climb/pace");
        AssertPath(root, text, "hidden", "guide.climb");
    }

    [Fact]
    public async Task MySqlUnderstandsCustomDelimitersAndHashComments()
    {
        const string text = "-- dialect: mysql\n# CREATE TABLE fake (ignored int);\n" +
            "DELIMITER //\nCREATE PROCEDURE \u0060guide\u0060(IN p_from INT, OUT p_to INT)\nBEGIN\n" +
            "  SELECT 'escaped\\' // text';\n  SET p_to = p_from + 1;\nEND//\nDELIMITER ;\n" +
            "CREATE TABLE \u0060leg\u0060 (\u0060key\u0060 int, km decimal(3,1), KEY idx (km));";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "\u0060guide\u0060", "\u0060leg\u0060" }, root.Children.Select(n => n.Name));
        AssertPath(root, text, "OUT", "\u0060guide\u0060/p_to");
        AssertPath(root, text, "SET p_to", "\u0060guide\u0060");
        Assert.Equal(new[] { "\u0060key\u0060", "km" }, root.Children[1].Children.Select(n => n.Name));
    }

    [Fact]
    public async Task SqliteKeepsStatementsInsideTriggerAndMapsIndexes()
    {
        const string text = "CREATE TABLE IF NOT EXISTS [log] (id integer primary key, [when] text);\n" +
            "CREATE TRIGGER stamp AFTER INSERT ON [log] BEGIN\n" +
            "  UPDATE [log] SET [when] = CASE WHEN new.id = 1 THEN 'first' ELSE 'next' END;\n" +
            "  SELECT 42;\nEND;\nCREATE UNIQUE INDEX IF NOT EXISTS idx ON [log] ([when]);";
        var root = await ParseAsync(text, OutlineFormat.Sqlite);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "[log]", "stamp", "idx" }, root.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Trigger, AssertPath(root, text, "42", "stamp").Kind);
        Assert.Equal(OutlineKind.Index, root.Children[2].Kind);
    }

    [Fact]
    public async Task NavigatesCommonTableExpressionsInQueriesAndViews()
    {
        const string text = "WITH RECURSIVE path(id) AS (SELECT 1 UNION ALL SELECT id+1 FROM path WHERE id<3),\n" +
            "  totals AS MATERIALIZED (SELECT count(*) FROM path) SELECT * FROM totals;\n" +
            "CREATE VIEW peak AS WITH ranked AS (SELECT max(height) FROM trails) SELECT * FROM ranked;\n" +
            "SELECT * FROM trails WITH (NOLOCK);";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "path", "totals", "peak" }, root.Children.Select(n => n.Name));
        AssertPath(root, text, "UNION", "path");
        AssertPath(root, text, "count", "totals");
        AssertPath(root, text, "max", "peak/ranked");
        AssertPath(root, text, "FROM ranked", "peak");
    }

    [Fact]
    public async Task IncompleteDefinitionsPreserveValidNamesAndRecover()
    {
        const string text = "CREATE TABLE a (id int); CREATE TABLE b (distance decimal(7, 2), name text DEFAULT 'half";
        var partial = await ParseAsync(text);
        Assert.True(partial.IsTruncated);
        AssertPath(partial, text, "int", "a/id");
        AssertPath(partial, text, "half", "b/name");
        var complete = await ParseAsync(text + "');");
        Assert.False(complete.IsTruncated);
        AssertPath(complete, text, "half", "b/name");
    }

    [Fact]
    public async Task BoundsNestedExpressionsAndLargeSchemas()
    {
        var deep = await ParseAsync("CREATE TABLE t (n int DEFAULT " + new string('(', 200) + "0" + new string(')', 201));
        Assert.True(deep.IsTruncated);
        string columns = string.Join(",", Enumerable.Repeat("x int", OutlineProtocol.MaxNodes));
        var wide = await ParseAsync("CREATE TABLE t (" + columns + ");");
        Assert.True(wide.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes - 1, Assert.Single(wide.Children).Children.Count);
    }

    private static OutlineNode AssertPath(OutlineNode root, string source, string token, string expected)
    {
        var path = root.PathAt(source.IndexOf(token, StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(n => n.Name)));
        Assert.All(path, node => Assert.Same(node, root.Find(node.NameSpan)));
        return path.Last();
    }

    private static Task<OutlineNode> ParseAsync(string source, OutlineFormat format = OutlineFormat.Sql) =>
        OutlineWorker.ParseAsync(new object(), format, source, CancellationToken.None);
#endif
}
