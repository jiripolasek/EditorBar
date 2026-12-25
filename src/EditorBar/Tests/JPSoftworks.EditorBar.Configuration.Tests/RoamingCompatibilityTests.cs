// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class RoamingCompatibilityTests
{
    [Fact]
    public void FirstUploadUsesTheCurrentFormatWithoutChangingExportOrLocalPreferences()
    {
        var settings = ConfigurationDefaults.CreatePortable();
        var original = ConfigurationJsonSerializer.SerializePortable(settings);
        var document = new RoamingDocument(settings);
        var payload = document.Write(null);

        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(payload)["schemaVersion"]!);
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(original)["schemaVersion"]!);
        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(settings));
        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(RoamingDocument.Read(payload).Settings));
        Assert.Equal(document.Hash, RoamingDocument.Read(payload).SourceHash);
    }

    [Fact]
    public void ReleasedLayoutsColorsAndSearchSettingsSurviveTheUpgrade()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v5", "portable.json"));
        var settings = ConfigurationJsonSerializer.DeserializePortable(json);
        var converted = new RoamingDocument(settings).Write(null);

        Assert.Equal(ConfigurationSchema.Portable, (int)StrictJson.Parse(converted)["schemaVersion"]!);
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(settings),
            ConfigurationJsonSerializer.SerializePortable(RoamingDocument.Read(converted).Settings));
    }

    [Theory]
    [InlineData("background")]
    [InlineData("edge")]
    [InlineData("breadcrumb-style")]
    [InlineData("separate-filter")]
    [InlineData("repeated-command")]
    [InlineData("right-row")]
    [InlineData("branch-label")]
    [InlineData("custom-label")]
    [InlineData("unknown")]
    public void CurrentSettingsRoundTripWithoutLosingPreferences(string feature)
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        var profile = defaults.Profiles[0];
        var appearance = profile.Appearance;
        var layouts = profile.Layouts;
        var row = layouts.Top[0];
        var location = row.Elements[0];
        var settings = (LocationBreadcrumbElementSettings)location.Settings;
        switch (feature)
        {
            case "background":
                appearance = appearance with { Row = appearance.Row with { Background = VisualStyle.FullRowCustom } };
                break;
            case "edge":
                appearance = appearance with { Row = appearance.Row with { ShowEdge = false } };
                break;
            case "breadcrumb-style":
                appearance = appearance with { DefaultBreadcrumbStyle = BreadcrumbStyle.Underline };
                break;
            case "separate-filter":
                location = location with { Settings = settings with { ShowFilterBoxWhenEmpty = true } };
                row = row with { Elements = row.Elements.SetItem(0, location) };
                break;
            case "repeated-command":
                row = row with { Elements = row.Elements.Insert(0, new LayoutElement("repeat", BuiltInElementIds.OpenTerminal)) };
                break;
            case "right-row":
                layouts = layouts with { BottomControlRight = [layouts.BottomControlRight[0] with { Density = DisplayStyle.Compact }] };
                break;
            default:
                var id = feature switch
                {
                    "branch-label" => BuiltInElementIds.GitBranchLabel,
                    "custom-label" => BuiltInElementIds.CustomLabel,
                    "unknown" => "future-element",
                    _ => throw new ArgumentOutOfRangeException(nameof(feature)),
                };
                row = row with { Elements = row.Elements.Insert(0, new LayoutElement("additional", id)) };
                break;
        }

        var edited = profile with { Appearance = appearance, Layouts = layouts with { Top = [row] } };
        var current = defaults with { Profiles = [edited] };
        var payload = new RoamingDocument(current).Write(null);
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(payload)["schemaVersion"]!);
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(current),
            ConfigurationJsonSerializer.SerializePortable(RoamingDocument.Read(payload).Settings));
    }

    [Fact]
    public async Task LinkedLayoutsKeepTheirLinksAndStoredAppearance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var first = profiles.CreateProfile();
        var previous = new RoamingDocument(dialog.Draft.Portable);
        profiles.TrySelectProfile(profiles.DefaultProfile.Id);
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.OrangeRed);
        details.SetColor(EditorColorMode.Light, ProfileColorField.FileBreadcrumbForeground, Color.MidnightBlue);
        details.VisualStyle = VisualStyle.FullRowToolWindow;
        var second = profiles.CreateProfile();
        var local = dialog.Draft.Portable;
        var original = ConfigurationJsonSerializer.SerializePortable(local);
        var document = new RoamingDocument(local);
        var upload = document.Write(previous);
        var received = RoamingDocument.Read(upload);
        Assert.Equal(document.Hash, received.Hash);
        Assert.True(received.Follows(previous.SourceHash));
        foreach (var id in new[] { first, second })
        {
            var linked = received.Settings.GetProfile(id);
            Assert.Equal(AppearanceInheritance.All, linked.InheritAppearance);
            var effective = received.Settings.GetAppearance(linked);
            Assert.Equal(Color.OrangeRed, effective.DarkColors.ProjectBackground);
            Assert.Equal(Color.MidnightBlue, effective.LightColors.FileBreadcrumbForeground);
            Assert.Equal(VisualStyle.FullRowToolWindow, effective.Row.Background);
        }

        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(received.Settings));
        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(local));
    }

    [Fact]
    public async Task ChangingTheDefaultKeepsTheOldLayoutIndependentUntilItIsLinked()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var original = profiles.DefaultProfile.Id;
        var promoted = profiles.CreateProfile();
        profiles.SetDefaultProfile(promoted);
        var independent = new RoamingDocument(dialog.Draft.Portable);
        var restored = RoamingDocument.Read(independent.Write(null)).Settings;
        Assert.Equal(promoted, restored.DefaultProfileId);
        Assert.Equal(AppearanceInheritance.None, restored.GetProfile(original).InheritAppearance);

        profiles.TrySelectProfile(original);
        var details = new ProfileDetailsOptionsEditor(profiles);
        details.InheritAppearance = AppearanceInheritance.All;
        var linked = new RoamingDocument(dialog.Draft.Portable).Write(independent);
        Assert.Equal(AppearanceInheritance.All, RoamingDocument.Read(linked).Settings.GetProfile(original).InheritAppearance);
    }

    [Fact]
    public async Task EqualColorsDoNotSilentlyTurnAnExplicitOverrideIntoALink()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var id = dialog.ProfilesEditor.CreateProfile();
        var details = new ProfileDetailsOptionsEditor(dialog.ProfilesEditor);
        details.InheritAppearance = AppearanceInheritance.All with { BreadcrumbColors = false };
        var upload = new RoamingDocument(dialog.Draft.Portable).Write(null);
        Assert.False(RoamingDocument.Read(upload).Settings.GetProfile(id).InheritAppearance.BreadcrumbColors);
    }

    [Theory]
    [InlineData(MemberTreeSearchResultView.Tree)]
    [InlineData(MemberTreeSearchResultView.List)]
    [InlineData(MemberTreeSearchResultView.RememberLastUsed)]
    public void LocationOwnsTheViewWhenAddedToAFormerStructureOnlyRow(MemberTreeSearchResultView view)
    {
        var original = ConfigurationDefaults.CreatePortable();
        var profile = original.Profiles[0];
        var row = profile.Layouts.Top[0];
        var location = row.Elements.Single(e => e.ElementId == BuiltInElementIds.LocationBreadcrumbs);
        var structure = row.Elements.Single(e => e.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        var standalone = (StructureBreadcrumbElementSettings)structure.Settings;
        var filter = (LocationBreadcrumbElementSettings)location.Settings;
        var elements = row.Elements.Replace(structure, structure with
        {
            Settings = standalone with { StandaloneSearchResultView = MemberTreeSearchResultView.List },
        }).Replace(location, location with
        {
            Settings = filter with { SearchResultViewDefault = view, ShowFilterBoxWhenEmpty = standalone.ShowFilterBoxWhenEmpty },
        });
        var layouts = profile.Layouts with { Top = [row with { Elements = elements }] };
        var settings = original with { Profiles = [profile with { Layouts = layouts }] };
        var local = new RoamingDocument(settings);
        var upload = local.Write(null);
        var received = RoamingDocument.Read(upload);
        Assert.Equal(local.Hash, received.Hash);
        var restoredElements = received.Settings.Profiles[0].Layouts.Top[0].Elements;
        var savedStructure = restoredElements.Single(e => e.ElementId == structure.ElementId);
        Assert.Equal(MemberTreeSearchResultView.List, Assert.IsType<StructureBreadcrumbElementSettings>(savedStructure.Settings).StandaloneSearchResultView);
        var restored = restoredElements.Single(e => e.ElementId == location.ElementId);
        Assert.Equal(view, Assert.IsType<LocationBreadcrumbElementSettings>(restored.Settings).SearchResultViewDefault);
    }

    [Fact]
    public void RenamingAProfilePreservesAnOldStructureOnlySearchView()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Roaming", "v5.0.0", "published.json");
        var released = StrictJson.Parse(File.ReadAllText(path));
        var elements = (JArray)released["profiles"]![0]!["layouts"]!["top"]![0]!["elements"]!;
        elements.Single(e => (string?)e["elementId"] == BuiltInElementIds.LocationBreadcrumbs).Remove();
        var structure = elements.Single(e => (string?)e["elementId"] == BuiltInElementIds.StructureBreadcrumbs);
        structure["settings"]!["searchResultViewDefault"] = "List";

        var previous = RoamingDocument.Read(released.ToString());
        var renamed = ServiceTestContext.RenameProfile(previous.Settings, "Renamed");
        var received = RoamingDocument.Read(new RoamingDocument(renamed).Write(previous));
        Assert.True(received.Follows(previous.SourceHash));
        Assert.Equal("Renamed", received.Settings.Profiles[0].Name);
        var saved = received.Settings.Profiles[0].Layouts.Top[0].Elements.Single(e => e.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        Assert.Equal(MemberTreeSearchResultView.List, Assert.IsType<StructureBreadcrumbElementSettings>(saved.Settings).StandaloneSearchResultView);
    }
}
