// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class RoamingCompatibilityTests
{
    [Fact]
    public void FirstUploadUsesTheReleasedFormatWithoutChangingExportOrLocalPreferences()
    {
        var settings = ConfigurationDefaults.CreatePortable();
        var original = ConfigurationJsonSerializer.SerializePortable(settings);
        var upload = new RoamingDocument(settings).PrepareUpload(null);

        Assert.Equal(6, (int)JObject.Parse(upload.Payload)["schemaVersion"]!);
        Assert.Equal(7, (int)JObject.Parse(original)["schemaVersion"]!);
        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(settings));
        Assert.Equal(original, ConfigurationJsonSerializer.SerializePortable(RoamingDocument.Read(upload.Payload).Settings));
        Assert.Equal(RoamingDocument.Read(upload.Payload).SourceHash, upload.Published.SourceHash);
    }

    [Fact]
    public void ReleasedLayoutsColorsAndSearchSettingsRoundTripExactly()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v5", "portable.json"));
        var source = StrictJson.Parse(json);
        ((JObject)source["general"]!).Remove("enabled");
        source.Add("previous", new JArray());
        var settings = ConfigurationJsonSerializer.DeserializePortable(json);
        var converted = new RoamingDocument(settings).Write(null);

        Assert.Equal(source.ToString(), StrictJson.Parse(converted).ToString());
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
    public void UnrepresentableSettingsStayIntactInTheCurrentFormat(string feature)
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
        var payload = StrictJson.Parse(new RoamingDocument(renamed).Write(previous));
        released["profiles"]![0]!["name"] = "Renamed";
        released["previous"] = new JArray(previous.SourceHash);
        Assert.Equal(released.ToString(), payload.ToString());
    }
}
