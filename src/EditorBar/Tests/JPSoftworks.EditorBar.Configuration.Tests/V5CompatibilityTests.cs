// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Xml.Linq;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class V5CompatibilityTests
{
    [Fact]
    public async Task PortableExportPreservesSharedLayoutsAndOrderedRules()
    {
        var context = await ServiceTestContext.CreateAsync();
        var transfer = new PortableConfigurationTransfer(context.Service);
        var json = ReadFixture("portable.json");
        var imported = await transfer.ImportAsync(json, context.Service.Current);
        var settings = imported.Configuration.Portable;

        Assert.Equal(2, settings.Profiles.Length);
        Assert.Equal("default", ProfileResolver.Resolve(settings, "readme.md", _ => false).Id);
        var source = ProfileResolver.Resolve(settings, "script.CSX", _ => false);
        Assert.Equal("cs", source.Id);
        Assert.Equal(source, ProfileResolver.Resolve(settings, "no-extension", type => type == "CSharp"));
        Assert.Equal("sources", ProfileResolver.FindMatchingRule(settings, "script.cs", _ => true)?.Id);
        AssertUpgradedExport(json, transfer.Export());
    }

    [Fact]
    public void StackedRowsRetainColorsDensityAndPerElementBehavior()
    {
        var settings = ConfigurationJsonSerializer.DeserializePortable(ReadFixture("portable.json"));
        var source = Assert.Single(settings.Profiles, profile => profile.Id == "cs");
        Assert.Equal(Color.FromArgb(0x7f112233), source.Appearance.DarkColors.SolutionBackground);
        Assert.Equal(Color.DarkSlateBlue, source.Appearance.LightColors.FileBreadcrumbForeground);
        Assert.Collection(
            source.Layouts.Top,
            row =>
            {
                Assert.Equal("navigation", row.Id);
                Assert.Equal(DisplayStyle.Compact, row.Density);
                var location = Assert.IsType<LocationBreadcrumbElementSettings>(row.Elements[0].Settings);
                Assert.False(location.ShowProjectFolders);
                Assert.False(location.ShowFilterBoxWhenEmpty);
                Assert.Equal(MemberTreeSearchResultView.Tree, location.SearchResultViewDefault);
                var label = row.Elements[1];
                Assert.Equal(LayoutOverflowBehavior.OverflowFirst, label.OverflowBehavior);
                Assert.Equal(
                    new FileLabelElementSettings(FileLabelDisplay.RelativePathInProject, FileAction.CopyRelativePath, FileAction.OpenInTerminal),
                    Assert.IsType<FileLabelElementSettings>(label.Settings));
            },
            row =>
            {
                Assert.Equal("members", row.Id);
                Assert.Equal(DisplayStyle.Normal, row.Density);
                var members = Assert.IsType<StructureBreadcrumbElementSettings>(row.Elements[0].Settings);
                Assert.True(members.ShowFilterBoxWhenEmpty);
                Assert.Equal(MemberTreeSearchResultView.List, members.StandaloneSearchResultView);
                Assert.Equal(BuiltInElementIds.Options, row.Elements[^1].ElementId);
            });
    }

    [Fact]
    public void MachineSettingsRetainCustomToolsAndArguments()
    {
        var json = ReadFixture("machine.json");
        var machine = ConfigurationJsonSerializer.DeserializeMachine(json);
        Assert.Equal(@"C:\Example\Editor.exe", machine.ExternalEditorCommand);
        Assert.Equal("--file \"$(FilePath)\"", machine.ExternalEditorCommandArguments);
        Assert.Equal(TerminalProfile.Custom, machine.TerminalProfile);
        Assert.Equal(@"C:\Example\Shell.exe", machine.TerminalCommand);
        Assert.Equal("--dir \"$(WorkingDirectory)\"", machine.TerminalCommandArguments);
        Assert.True(machine.DebugMode);
        Assert.Equal(SettingsSyncMode.Automatic, machine.SettingsSync);
        var expected = JObject.Parse(json);
        expected["schemaVersion"] = 2;
        expected.Add("settingsSync", "Automatic");
        Assert.True(JToken.DeepEquals(expected, JToken.Parse(ConfigurationJsonSerializer.SerializeMachine(machine))));
    }

    [Theory]
    [InlineData(1, "Enabled")]
    [InlineData(2, null)]
    [InlineData(2, "Unexpected")]
    [InlineData(3, "Enabled")]
    public void InvalidMachineSyncPreferencesAreRejected(int version, string? sync)
    {
        var document = JObject.Parse(ReadFixture("machine.json"));
        document["schemaVersion"] = version;
        if (sync != null)
        {
            document.Add("settingsSync", sync);
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeMachine(document.ToString()));
    }

    [Fact]
    public async Task VisualStudioImportDisablesTheBarWithoutReplacingMachineOrApplicationState()
    {
        var document = XDocument.Parse(ReadFixture("disabled.vssettings"));
        var category = Assert.Single(document.Descendants("Category"));
        Assert.Equal("Editor Bar_Settings", (string?)category.Attribute("name"));
        var property = Assert.Single(category.Elements("PropertyValue"));
        Assert.Equal("PortableConfiguration", (string?)property.Attribute("name"));

        var context = await ServiceTestContext.CreateAsync();
        var machine = ConfigurationJsonSerializer.DeserializeMachine(ReadFixture("machine.json"));
        var baseline = await context.Service.UpdateMachineAsync(_ => machine);
        var transfer = new PortableConfigurationTransfer(context.Service);
        var imported = await transfer.ImportAsync(property.Value, baseline);

        Assert.False(imported.Configuration.Portable.General.Enabled);
        Assert.False(context.Bootstrap.Enabled);
        Assert.True(imported.Configuration.Portable.General.DisplayInDiffViews);
        Assert.Single(imported.Configuration.Portable.Profiles);
        Assert.Equal(machine, imported.Configuration.Machine);
        Assert.Equal(baseline.Configuration.State, imported.Configuration.State);
        AssertUpgradedExport(property.Value, transfer.Export());
    }

    private static void AssertUpgradedExport(string source, string exported)
    {
        var expected = JObject.Parse(source);
        Assert.Equal(6, (int)expected["schemaVersion"]!);
        expected["schemaVersion"] = ConfigurationSchema.Portable;
        expected["gitBranch"] = new JObject { ["rules"] = new JArray() };
        foreach (var profile in (JArray)expected["profiles"]!)
        {
            // The C# fixture has a custom palette.
            var isCSharp = (string?)profile["id"] == "cs";
            profile["inheritAppearance"] = new JObject
            {
                ["breadcrumbs"] = isCSharp,
                ["rowBackground"] = isCSharp,
                ["breadcrumbColors"] = false,
            };
            var appearance = (JObject)profile["appearance"]!;
            var rowAppearance = JObject.FromObject(RowAppearance.Default, StrictJson.CreateSerializer());
            rowAppearance["background"] = appearance["visualStyle"];
            appearance.Remove("visualStyle");
            appearance["row"] = rowAppearance;
            appearance["breadcrumbIcons"] = JObject.FromObject(BreadcrumbIconSettings.Default, StrictJson.CreateSerializer());
            profile["appearance"]!["defaultBreadcrumbStyle"] = "Chevrons";
            profile["appearance"]!["breadcrumbSeparator"] = "\uFE65";
            profile["layouts"]!["bottomControlRight"] = new JArray(new JObject
            {
                ["id"] = "bottom-control-right",
                ["density"] = "Normal",
                ["elements"] = new JArray(),
            });
            profile["layouts"]!["statusBar"] = new JArray(new JObject
            {
                ["id"] = "status-bar",
                ["placement"] = "Right",
                ["density"] = "Compact",
                ["elements"] = new JArray(),
            });
            var target = profile["layouts"]!["top"]![isCSharp ? 1 : 0]!;
            var elements = (JArray)target["elements"]!;
            elements.Insert(elements.Count - 1, new JObject
            {
                ["instanceId"] = isCSharp ? "members/show-document-outline" : "top/show-document-outline",
                ["elementId"] = BuiltInElementIds.ShowDocumentOutline,
                ["overflowBehavior"] = "Automatic",
                ["settings"] = new JObject(),
            });
            foreach (var element in profile.SelectTokens("layouts.*[*].elements[*]"))
            {
                if ((string?)element["elementId"] is BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs)
                {
                    var settings = (JObject)element["settings"]!;
                    settings["breadcrumbStyle"] = "Inherit";
                    if ((string?)element["elementId"] == BuiltInElementIds.LocationBreadcrumbs)
                    {
                        settings["showFilterBoxWhenEmpty"] = false;
                        settings["searchResultViewDefault"] = "Tree";
                    }
                    else
                    {
                        settings["standaloneSearchResultView"] = settings["searchResultViewDefault"]!;
                        settings.Remove("searchResultViewDefault");
                    }
                }
            }
        }

        Assert.True(JToken.DeepEquals(expected, JObject.Parse(exported)));
        Assert.Equal(exported, ConfigurationJsonSerializer.SerializePortable(ConfigurationJsonSerializer.DeserializePortable(exported)));
    }

    private static string ReadFixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v5", name));
}
