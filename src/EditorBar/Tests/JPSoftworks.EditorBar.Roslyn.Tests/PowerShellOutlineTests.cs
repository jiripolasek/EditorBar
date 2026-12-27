// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Diagnostics;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class PowerShellOutlineTests
{
    [Theory]
    [InlineData("setup.ps1", false)]
    [InlineData("Tools.PSM1", false)]
    [InlineData("Tools.psd1", true)]
    public void RoutesScriptsAndDataFilesToWorker(string path, bool dataFile)
    {
        var format = dataFile ? OutlineFormat.PowerShellData : OutlineFormat.PowerShell;
        Assert.Equal(format, OutlineParser.GetFormat(path));
        Assert.True(format.UsesWorker());
        Assert.False(format.UsesTreeSitter());
    }

    [Theory]
    [InlineData(true, "Automatic", "PowerShell 7")]
    [InlineData(false, "Automatic", "Windows PowerShell 5.1")]
    [InlineData(true, "WindowsPowerShell", "Windows PowerShell 5.1")]
    [InlineData(true, "PowerShell7", "PowerShell 7")]
    [InlineData(false, "PowerShell7", "Windows PowerShell 5.1")]
    public void LabelShowsEffectiveHostEvenOnFallback(bool modern, string choice, string expected)
    {
        var selected = (OutlineDialect)Enum.Parse(typeof(OutlineDialect), choice);
        var status = OutlineDialectStatus.PowerShell(modern, selected);
        Assert.Equal(expected, status.Name);
        Assert.Equal(modern, status.HasPowerShell7);
        Assert.Equal(modern ? "PowerShell 7" : "Windows PowerShell 5.1", status.Detected);
        Assert.Equal(selected != OutlineDialect.Automatic, status.IsOverride);
        if (!modern && selected == OutlineDialect.PowerShell7)
        {
            Assert.Contains("unavailable", status.Description);
        }
    }

    [Fact]
    public void IsolatesPowerShellHostFromOtherLanguages()
    {
        var host = OutlineWorker.For(OutlineFormat.PowerShell);
        Assert.Same(host, OutlineWorker.For(OutlineFormat.PowerShellData));
        Assert.NotSame(host, OutlineWorker.For(OutlineFormat.Yaml));
        Assert.NotSame(host, OutlineWorker.For(OutlineFormat.Python));
    }

    [Theory]
    [InlineData("7.6.11 SHA: 123", "7.7.0.0", "msix")]
    [InlineData("7.10.0+build.8", "7.9.4.0", "msi")]
    [InlineData("7.7.2", "7.7.11.0", "msix")]
    [InlineData("7.7.1", "7.7.1.0", "msi")]
    public void ComparesMsiAndMsixVersionsNumerically(string msi, string msix, string expected)
    {
        var ranked = PowerShellRuntime.Rank([("msi", msi), ("msix", msix)]);
        Assert.Equal(2, ranked.Count);
        Assert.Equal(expected, ranked[0].FileName);
    }

    [Fact]
    public void RejectsUnstableAndUnknownVersionsAndDeduplicatesPaths()
    {
        var ranked = PowerShellRuntime.Rank([
            ("future", "8.0.0"), ("preview", "7.8.0-preview.2 SHA: abc"),
            ("unknown", null), ("incomplete", "7.9"), ("rc", "7.9.0-rc.1+build.5"),
            ("legacy", "5.1.0"), ("first", "7.6.8"), ("FIRST", "7.6.8.0")
        ]);
        Assert.Equal("first", Assert.Single(ranked).FileName);
    }

#if NET48
    private const string ModernScript = "#Requires -Version 5.1\r\n" +
        "function Get-Route { param($name) return $name ?? 'Default' }\r\n" +
        "function Get-Label { param($open) return $open ? 'Open' : 'Closed' }";

    [Fact]
    public async Task FileRuntimeChoiceKeepsScriptAndManifestParsingIsolated()
    {
        var document = new object();
        Task<OutlineNode> Parse(OutlineDialect choice) => OutlineWorker.ParseAsync(
            document, OutlineFormat.PowerShell, ModernScript, CancellationToken.None, dialect: choice);
        bool hasModern = PowerShellRuntime.FindPowerShell7().Count > 0;
        var legacy = OutlineWorker.For(OutlineFormat.PowerShell, OutlineDialect.WindowsPowerShell);
        Assert.NotSame(legacy, OutlineWorker.For(OutlineFormat.PowerShell));
        Assert.Same(legacy, OutlineWorker.For(OutlineFormat.PowerShellData, OutlineDialect.WindowsPowerShell));
        Assert.False(OutlineFormat.Sql.Supports(OutlineDialect.WindowsPowerShell));
        Assert.False(OutlineFormat.PowerShell.Supports(OutlineDialect.MySql));
        Assert.True(OutlineFormat.PowerShellData.Supports(OutlineDialect.PowerShell7));

        Assert.True((await Parse(OutlineDialect.WindowsPowerShell)).IsTruncated);
        Assert.Equal(!hasModern, (await Parse(OutlineDialect.PowerShell7)).IsTruncated);
        Assert.True((await Parse(OutlineDialect.WindowsPowerShell)).IsTruncated);
        Assert.Equal(!hasModern, (await Parse(OutlineDialect.Automatic)).IsTruncated);

        const string manifest = "@{ PrivateData = @{ Tags = @('Hiking') } }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.PowerShellData, manifest,
            CancellationToken.None, dialect: OutlineDialect.WindowsPowerShell);
        AssertPath(root, manifest, "Hiking", "PrivateData/Tags");
    }

    [Fact]
    public async Task UsesInstalledRuntimeForPowerShell7Operators()
    {
        var selected = PowerShellRuntime.FindPowerShell7();
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PowerShell\7\pwsh.exe");
        if (File.Exists(installed))
        {
            Assert.Contains(selected, info => info.FileName == installed);
        }

        var root = await ParseAsync(ModernScript);
        Assert.Equal(selected.Count == 0, root.IsTruncated);
        AssertPath(root, ModernScript, "??", "Get-Route");
        AssertPath(root, ModernScript, "Closed", "Get-Label");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FallsBackToWindowsPowerShellOnceWhenMissingOrUnableToStart(bool brokenInstall)
    {
        int probes = 0;
        using var host = new OutlineWorker.Host(() =>
        {
            probes++;
            return brokenInstall
                ? [new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "missing-pwsh.exe"))]
                : [];
        });

        var script = await host.ParseAsync(new object(), OutlineFormat.PowerShell, ModernScript, CancellationToken.None);
        Assert.True(script.IsTruncated);
        Assert.Equal(new[] { "Get-Route", "Get-Label" }, script.Children.Select(n => n.Name));

        const string data = "@{ PrivateData = @{ Tags = @('Hiking') } }";
        var manifest = await host.ParseAsync(new object(), OutlineFormat.PowerShellData, data, CancellationToken.None);
        Assert.False(manifest.IsTruncated);
        AssertPath(manifest, data, "Hiking", "PrivateData/Tags");
        Assert.Equal(1, probes);
    }

    [Fact]
    public async Task FallsBackWhenTheHostExitsBeforeTheFirstReply()
    {
        using var host = new OutlineWorker.Host(() => [new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -Command \"exit 1\"")]);

        const string text = "function Get-Name { return 'Trail' }";
        var root = await host.ParseAsync(new object(), OutlineFormat.PowerShell, text, CancellationToken.None);
        Assert.False(root.IsTruncated);
        AssertPath(root, text, "Trail", "Get-Name");
    }

    [Fact]
    public async Task TriesTheNextStableHostWhenTheFirstCannotStart()
    {
        var installed = PowerShellRuntime.FindPowerShell7();
        var missing = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "missing-pwsh.exe"));
        using var host = new OutlineWorker.Host(() => [missing, .. installed]);
        var root = await host.ParseAsync(new object(), OutlineFormat.PowerShell, ModernScript, CancellationToken.None);
        Assert.Equal(installed.Count == 0, root.IsTruncated);
        AssertPath(root, ModernScript, "Closed", "Get-Label");
    }

    [Fact]
    public async Task KeepsSelectedRuntimeAfterAnIncompleteEdit()
    {
        int probes = 0;
        var preferred = PowerShellRuntime.FindPowerShell7();
        using var host = new OutlineWorker.Host(() =>
        {
            probes++;
            return preferred;
        });

        var document = new object();
        var partial = await host.ParseAsync(document, OutlineFormat.PowerShell, "function Unfinished {", CancellationToken.None);
        Assert.True(partial.IsTruncated);
        var repaired = await host.ParseAsync(document, OutlineFormat.PowerShell, ModernScript, CancellationToken.None);
        Assert.Equal(preferred.Count == 0, repaired.IsTruncated);
        Assert.Equal(1, probes);
    }

    [Fact]
    public async Task NavigatesNestedFunctionsAndFiltersWithoutRunningTheScript()
    {
        const string text = "using module ./missing.psm1\r\n# function Ignore-Me { }\r\nthrow 'never called'\r\n" +
            "$sample = @\"\r\nfunction Fake { }\r\n\"@\r\n" +
            "function global:Get-Summit {\r\n  $map = @{ hidden = '\uD83C\uDF3F' }\r\n" +
            "  function Get-Configuration { return 'nested' }\r\n}\r\nfilter Select-Route { $_ }\r\n";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "global:Get-Summit", "Select-Route" }, root.Children.Select(n => n.Name));
        var nested = AssertPath(root, text, "nested", "global:Get-Summit/Get-Configuration");
        Assert.Same(nested, Assert.Single(root.Children[0].Children));
        Assert.Equal(text.IndexOf("Get-Configuration", StringComparison.Ordinal), nested.NameSpan.Start);
        Assert.Equal(OutlineKind.Function, AssertPath(root, text, "$_", "Select-Route").Kind);
    }

    [Fact]
    public async Task KeepsParamBlockAfterDirectivesAndMatchesPropertyInsteadOfType()
    {
        const string text = "using namespace System.IO\r\n  USING MODULE ./missing.psm1\r\n" +
            "[CmdletBinding()]\r\nparam([string] $Path)\r\nclass Route {\r\n  [string] $string\r\n}\r\n";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        var property = AssertPath(root, text, "$string", "Route/string");
        Assert.Equal(text.IndexOf("$string", StringComparison.Ordinal) + 1, property.NameSpan.Start);
    }

    [Fact]
    public async Task MapsClassMembersOnceAndFindsNamesAfterAttributesAndTypes()
    {
        const string text = "[Flags()] enum Flags { Dry = 1; Wet = 2 }\n" +
            "class Summit {\n  [string] $Label\n  Summit([string] $name) { $this.Label = $name }\n" +
            "  [string] ToString() { return $this.Label }\n}\n";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "Flags", "Summit" }, root.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Enum, root.Children[0].Kind);
        Assert.Equal(text.IndexOf("Flags {", StringComparison.Ordinal), root.Children[0].NameSpan.Start);
        Assert.Equal(OutlineKind.Constant, AssertPath(root, text, "2", "Flags/Wet").Kind);
        Assert.Equal(OutlineKind.Class, root.Children[1].Kind);
        Assert.Equal(new[] { "Label", "Summit", "ToString" }, root.Children[1].Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Property, AssertPath(root, text, "$Label", "Summit/Label").Kind);
        Assert.Equal(OutlineKind.Method, AssertPath(root, text, "= $name", "Summit/Summit").Kind);
        Assert.Equal(OutlineKind.Method, AssertPath(root, text, "return", "Summit/ToString").Kind);
    }

    [Fact]
    public async Task NavigatesQuotedAndNestedManifestKeysInSourceOrder()
    {
        const string text = "@{\n  ModuleVersion = '1.0'\n  'PrivateData' = @{ PSData = @{ Tags = @('Tools') } }\n" +
            "  \"NestedModules\" = @(@{ ModuleName = 'First' }, @{ ModuleName = 'Second' })\n}\n";
        var root = await ParseAsync(text, dataFile: true);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "ModuleVersion", "PrivateData", "NestedModules" }, root.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Property, AssertPath(root, text, "Tools", "PrivateData/PSData/Tags").Kind);
        var second = AssertPath(root, text, "Second", "NestedModules/ModuleName");
        Assert.Same(second, root.Children[2].Children[1]);
        Assert.Equal(text.IndexOf("NestedModules", StringComparison.Ordinal), root.Children[2].NameSpan.Start);
    }

    [Fact]
    public async Task KeepsNavigableNamesAcrossIncompleteEdits()
    {
        const string text = "function Get-One { 1 }\nfunction Get-Two { return 2";
        var document = new object();
        var partial = await ParseAsync(text, document: document);
        Assert.True(partial.IsTruncated);
        AssertPath(partial, text, "1", "Get-One");
        AssertPath(partial, text, "return", "Get-Two");
        var repaired = await ParseAsync(text + " }", document: document);
        Assert.False(repaired.IsTruncated);
        AssertPath(repaired, text, "2", "Get-Two");
    }

    [Fact]
    public async Task RepairsOverlappingExtentsDuringParserRecovery()
    {
        const string script = "enum Weather { Dry; Wet \r\n[Flags()] enum Day { Monday = 1; Tuesday = 2 }\r\n";
        var types = await ParseAsync(script);
        Assert.True(types.IsTruncated);
        AssertPath(types, script, "Wet", "Weather/Wet");
        AssertPath(types, script, "Tuesday", "Day/Tuesday");

        const string manifest = "@{ 'PrivateData' = @{ PSData = @:{ Tags = @('Tools') } } }";
        var keys = await ParseAsync(manifest, dataFile: true);
        Assert.True(keys.IsTruncated);
        AssertPath(keys, manifest, "PSData", "PrivateData/PSData");
    }

    [Fact]
    public async Task StopsAtManifestDepthAndNodeLimits()
    {
        const int depth = OutlineProtocol.MaxDepth + 1;
        string nested = string.Concat(Enumerable.Repeat("@{ Nested = ", depth)) + "0" + new string('}', depth);
        var deep = await ParseAsync(nested, dataFile: true);
        Assert.True(deep.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, deep.PathAt(nested.IndexOf('0')).Count());

        string keys = string.Concat(Enumerable.Range(0, OutlineProtocol.MaxNodes).Select(i => "Key" + i + " = 1\n"));
        var complete = await ParseAsync("@{\n" + keys + "}", dataFile: true);
        Assert.False(complete.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes, complete.Children.Count);
        var partial = await ParseAsync("@{\n" + keys + "extra = 2\n}", dataFile: true);
        Assert.True(partial.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes, partial.Children.Count);
    }

    private static OutlineNode AssertPath(OutlineNode root, string source, string token, string expected)
    {
        var path = root.PathAt(source.IndexOf(token, StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(n => n.Name)));
        Assert.All(path, node => Assert.Same(node, root.Find(node.NameSpan)));
        return path.Last();
    }

    private static Task<OutlineNode> ParseAsync(string source, bool dataFile = false, object? document = null) =>
        OutlineWorker.ParseAsync(document ?? new object(), dataFile ? OutlineFormat.PowerShellData : OutlineFormat.PowerShell,
            source, CancellationToken.None);
#endif
}
