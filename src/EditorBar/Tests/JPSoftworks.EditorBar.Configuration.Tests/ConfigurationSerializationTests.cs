// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ConfigurationSerializationTests
{
    public static IEnumerable<object[]> Colors()
    {
        yield return [Color.Empty];
        yield return [Color.FromArgb(0)];
        yield return [Color.FromArgb(127, 23, 41, 53)];
        yield return [Color.FromName("Custom brand color")];
        yield return [Color.FromName(string.Empty)];
        foreach (var known in Enum.GetValues<KnownColor>())
        {
            yield return [Color.FromKnownColor(known)];
        }
    }

    [Fact]
    public void CompleteConfigurationRoundTripsWithoutLosingAnyLegacySetting()
    {
        var proposal = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(PersistenceTestData.CustomizedBackup()));
        var configuration = proposal.Configuration;
        var portable = ConfigurationJsonSerializer.SerializePortable(configuration.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(configuration.Machine);
        var state = ConfigurationJsonSerializer.SerializeState(configuration.State);
        var restored = new EditorBarConfiguration(
            ConfigurationJsonSerializer.DeserializePortable(portable),
            ConfigurationJsonSerializer.DeserializeMachine(machine),
            ConfigurationJsonSerializer.DeserializeState(state));
        var expected = MigrationTestData.ProjectBack(proposal);
        var actual = MigrationTestData.ProjectBack(proposal with { Configuration = restored });
        foreach (var property in expected)
        {
            Assert.Equal(property.Value, actual[property.Key]);
        }

        Assert.Equal(portable, ConfigurationJsonSerializer.SerializePortable(restored.Portable));
        Assert.Equal(machine, ConfigurationJsonSerializer.SerializeMachine(restored.Machine));
        Assert.Equal(state, ConfigurationJsonSerializer.SerializeState(restored.State));
    }

    [Theory]
    [MemberData(nameof(Colors))]
    public void ColorIdentitySurvivesTheNewFormat(Color color)
    {
        var original = MigrationTestData.Migrate(new Dictionary<string, object?> { ["Version"] = 9, ["SolutionBackground"] = color }).Configuration;
        var restored = ConfigurationJsonSerializer.DeserializePortable(ConfigurationJsonSerializer.SerializePortable(original.Portable));
        var actual = restored.Profiles[0].Appearance.DarkColors.SolutionBackground;
        Assert.Equal(color, actual);
        Assert.Equal(color.IsEmpty, actual.IsEmpty);
        Assert.Equal(color.IsKnownColor, actual.IsKnownColor);
        Assert.Equal(color.IsNamedColor, actual.IsNamedColor);
        Assert.Equal(color.IsSystemColor, actual.IsSystemColor);
        Assert.Equal(color.Name, actual.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-release")]
    [InlineData("4.2.0")]
    public void NullEmptyAndUnknownVersionStringsRemainDistinct(string? value)
    {
        var state = PersistenceTestData.Configuration().State with { LastAcknowledgedReleaseVersion = value };
        Assert.Equal(state, ConfigurationJsonSerializer.DeserializeState(ConfigurationJsonSerializer.SerializeState(state)));
        var machine = PersistenceTestData.Configuration().Machine with { TerminalCommand = value, ExternalEditorCommandArguments = value };
        Assert.Equal(machine, ConfigurationJsonSerializer.DeserializeMachine(ConfigurationJsonSerializer.SerializeMachine(machine)));
    }

    [Fact]
    public void PreviousApplicationStateOpensAllToolboxGroupsWithoutLosingExistingState()
    {
        var state = PersistenceTestData.Configuration().State;
        var previous = JObject.Parse(ConfigurationJsonSerializer.SerializeState(state));
        previous["schemaVersion"] = 1;
        previous.Remove("collapsedToolboxGroups");
        var upgraded = ConfigurationJsonSerializer.DeserializeState(previous.ToString());
        Assert.Equal(state, upgraded);
        Assert.Empty(upgraded.CollapsedToolboxGroups);
    }

    [Fact]
    public void PortableDocumentContainsNoMachineOrOnboardingData()
    {
        var json = PersistenceTestData.PortableJson(PersistenceTestData.Configuration());
        foreach (var name in new[] { "externalEditorCommand", "terminalCommand", "debugMode", "ratingRequests", "lastAcknowledgedReleaseVersion", "welcomeCompleted" })
        {
            Assert.DoesNotContain('"' + name + '"', json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("custom value for", json);
        Assert.DoesNotContain("showPathRelativeToSolutionRoot", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProfilesOrderedRulesAndUnavailableElementsSurviveSerialization()
    {
        var configuration = ConfigurationDefaults.CreatePortable();
        var profile = configuration.Profiles[0];
        var unavailableSettings = new JObject
        {
            ["futureFlag"] = true,
            ["nested"] = new JObject { ["mode"] = "future-value" },
        };
        var top = profile.Layouts.Top[0] with
        {
            Elements = profile.Layouts.Top[0].Elements.Insert(profile.Layouts.Top[0].Elements.Length - 1, new LayoutElement(
                "top/future",
                "future-element",
                LayoutOverflowBehavior.OverflowFirst,
                new UnavailableLayoutElementSettings(unavailableSettings))),
        };
        profile = profile with { Layouts = profile.Layouts with { Top = [top] } };
        var second = profile with { Id = "csharp", Name = "C#" };
        configuration = configuration with
        {
            Profiles = [profile, second],
            Rules = [new ProfileRule("first", ProfileMatchKind.FileExtension, ".cs", "csharp"), new ProfileRule("second", ProfileMatchKind.ContentType, "text", profile.Id)],
        };
        var json = ConfigurationJsonSerializer.SerializePortable(configuration);
        var restored = ConfigurationJsonSerializer.DeserializePortable(json);
        Assert.Equal(json, ConfigurationJsonSerializer.SerializePortable(restored));
        var unavailable = (UnavailableLayoutElementSettings)restored.Profiles[0].Layouts.Top[0].Elements
            .Single(element => element.ElementId == "future-element")
            .Settings;
        Assert.True(JToken.DeepEquals(unavailableSettings, unavailable.Value));
        unavailable.Value["nested"]!["mode"] = "mutated";
        Assert.Equal(json, ConfigurationJsonSerializer.SerializePortable(restored));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("")]
    public void OpaqueFractionalValuesKeepTheirOriginalDigits(string newline)
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var row = (JArray)json["profiles"]![0]!["layouts"]!["top"]![0]!["elements"]!;
        row.Insert(0, new JObject
        {
            ["elementId"] = "other",
            ["instanceId"] = "unknown",
            ["overflowBehavior"] = "Automatic",
            ["settings"] = new JObject { ["nested"] = new JArray("number", "number", "text 1.25") },
        });
        var source = json.ToString().ReplaceLineEndings(newline).Replace("\"number\"", "0.12345678901234567890123456789, -1.234567890123456789e-200");
        var restored = ConfigurationJsonSerializer.DeserializePortable(source);
        var serialized = ConfigurationJsonSerializer.SerializePortable(restored);
        Assert.Equal(2, serialized.Split("0.12345678901234567890123456789").Length - 1);
        Assert.Equal(2, serialized.Split("-1.234567890123456789e-200").Length - 1);
        Assert.Contains("text 1.25", serialized);
        Assert.Equal(serialized, ConfigurationJsonSerializer.SerializePortable(ConfigurationJsonSerializer.DeserializePortable(serialized)));
    }

    [Theory]
    [InlineData("doubleClickAction", "OpenContainingFolder, OpenInExternalEditor")]
    [InlineData("controlDoubleClickAction", "None, OpenContainingFolder")]
    [InlineData("density", "Compact, Normal")]
    public void CombinedEnumNamesCannotResolveToAnotherValue(string property, string combination)
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(PersistenceTestData.Configuration().Portable));
        json.Descendants().OfType<JProperty>().First(item => item.Name == property).Value = combination;
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(json.ToString()));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("string-bool")]
    [InlineData("numeric-bool")]
    [InlineData("future-schema")]
    [InlineData("old-schema")]
    [InlineData("string-schema")]
    [InlineData("extra")]
    [InlineData("nested-extra")]
    [InlineData("metadata")]
    [InlineData("empty-profiles")]
    [InlineData("unknown-default")]
    [InlineData("null-profile")]
    [InlineData("missing-color")]
    [InlineData("invalid-enum")]
    [InlineData("integer-enum")]
    [InlineData("missing-overflow-behavior")]
    [InlineData("missing-settings")]
    [InlineData("settings-not-object")]
    [InlineData("settings-extra")]
    [InlineData("invalid-settings-enum")]
    [InlineData("integer-settings-enum")]
    [InlineData("null-elements")]
    [InlineData("duplicate-instance")]
    public void InvalidOrUnsupportedDocumentsFailClosed(string damage)
    {
        var json = JObject.Parse(PersistenceTestData.PortableJson(PersistenceTestData.Configuration()));
        var profile = json["profiles"]![0]!;
        var populatedElements = ((JObject)profile["layouts"]!).Properties()
            .SelectMany(property => property.Value.Children())
            .Select(row => (JArray)row["elements"]!)
            .First(elements => elements.Count >= 2);
        switch (damage)
        {
            case "missing": ((JObject)json["general"]!).Remove("enabled"); break;
            case "null": json["general"] = null; break;
            case "string-bool": json["general"]!["enabled"] = "false"; break;
            case "numeric-bool": json["general"]!["enabled"] = 0; break;
            case "future-schema": json["schemaVersion"] = ConfigurationSchema.Portable + 1; break;
            case "old-schema": json["schemaVersion"] = 0; break;
            case "string-schema": json["schemaVersion"] = "1"; break;
            case "extra": json["unknown"] = "keep-me"; break;
            case "nested-extra": profile["unknown"] = "keep-me"; break;
            case "metadata": json["$type"] = "System.Version, mscorlib"; break;
            case "empty-profiles": json["profiles"] = new JArray(); break;
            case "unknown-default": json["defaultProfileId"] = "missing"; break;
            case "null-profile": json["profiles"]![0] = null; break;
            case "missing-color": ((JObject)profile["appearance"]!["darkColors"]!).Remove("solutionBackground"); break;
            case "invalid-enum": profile["layouts"]!["top"]![0]!["density"] = "Unsupported"; break;
            case "integer-enum": profile["layouts"]!["top"]![0]!["density"] = 0; break;
            case "missing-overflow-behavior": ((JObject)populatedElements[0]!).Remove("overflowBehavior"); break;
            case "missing-settings": ((JObject)populatedElements[0]!).Remove("settings"); break;
            case "settings-not-object": populatedElements[0]!["settings"] = false; break;
            case "settings-extra": FindElement(json, BuiltInElementIds.LocationBreadcrumbs)["settings"]!["unknown"] = true; break;
            case "invalid-settings-enum": FindElement(json, BuiltInElementIds.FileLabel)["settings"]!["display"] = "Unsupported"; break;
            case "integer-settings-enum": FindElement(json, BuiltInElementIds.FileLabel)["settings"]!["display"] = 0; break;
            case "null-elements": profile["layouts"]!["top"]![0]!["elements"] = null; break;
            case "duplicate-instance": populatedElements[1]!["instanceId"] = populatedElements[0]!["instanceId"]!.DeepClone(); break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(json.ToString()));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PreviousPortableDocumentsGainElementOwnedSettings(int schemaVersion)
    {
        var document = CreatePreviousPortableDocument(schemaVersion);

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());

        Assert.Equal(ConfigurationSchema.Portable, upgraded.SchemaVersion);
        var profile = upgraded.Profiles[0];
        Assert.Equal(
            LayoutElementCatalog.CreateDefaultSettings(BuiltInElementIds.LocationBreadcrumbs),
            LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(profile, BuiltInElementIds.LocationBreadcrumbs));
        Assert.Equal(
            LayoutElementCatalog.CreateDefaultSettings(BuiltInElementIds.StructureBreadcrumbs),
            LayoutElementTestData.Settings<StructureBreadcrumbElementSettings>(profile, BuiltInElementIds.StructureBreadcrumbs));
        Assert.DoesNotContain(
            profile.Layouts.Top[0].Elements,
            element => element.ElementId == BuiltInElementIds.FileLabel);
        foreach (var surface in profile.Layouts.AllRows)
        {
            foreach (var element in surface.Elements)
            {
                Assert.Equal(
                    LayoutElementCatalog.GetDefaultOverflowBehavior(element.ElementId),
                    element.OverflowBehavior);
            }
        }

        var serialized = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        Assert.Equal(ConfigurationSchema.Portable, (int)serialized["schemaVersion"]!);
        Assert.All(GetLayoutElements(serialized), element => Assert.NotNull(element["overflowBehavior"]));
        Assert.All(GetLayoutElements(serialized), element => Assert.IsType<JObject>(element["settings"]));
        Assert.Null(serialized["profiles"]![0]!["breadcrumbs"]);
        Assert.Null(serialized["profiles"]![0]!["fileLabel"]);
        Assert.Null(serialized["profiles"]![0]!["memberList"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PreviousMigrationsRejectHybridElementShapes(int schemaVersion)
    {
        var document = CreatePreviousPortableDocument(schemaVersion);
        var element = GetLayoutElements(document).First();
        if (schemaVersion == 1)
        {
            element["overflowBehavior"] = "Automatic";
        }
        else
        {
            element["settings"] = new JObject();
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionTwoProfileBehaviorIsCopiedIntoEveryCorrespondingElementInstance()
    {
        var document = CreatePreviousPortableDocument(2);
        var profile = (JObject)document["profiles"]![0]!;
        var layouts = (JObject)profile["layouts"]!;
        var secondLocation = (JObject)FindElement(profile, BuiltInElementIds.LocationBreadcrumbs).DeepClone();
        secondLocation["instanceId"] = "bottom/location-breadcrumbs";
        layouts["bottom"]!["enabled"] = true;
        ((JArray)layouts["bottom"]!["leading"]!).Add(secondLocation);
        profile["breadcrumbs"]!["showProjectFolders"] = false;
        profile["breadcrumbs"]!["showFileNameBreadcrumb"] = false;

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var locations = upgraded.Profiles[0].Layouts.Top[0].Elements
            .Concat(upgraded.Profiles[0].Layouts.Bottom[0].Elements)
            .Where(element => element.ElementId == BuiltInElementIds.LocationBreadcrumbs)
            .Select(element => Assert.IsType<LocationBreadcrumbElementSettings>(element.Settings))
            .ToArray();

        Assert.Equal(2, locations.Length);
        Assert.All(locations, settings =>
        {
            Assert.False(settings.ShowProjectFolders);
            Assert.False(settings.ShowFileName);
        });
        Assert.NotSame(locations[0], locations[1]);
    }

    [Fact]
    public void VersionTwoMigrationDoesNotSilentlyDiscardUnknownProfileBehaviorFields()
    {
        var document = CreatePreviousPortableDocument(2);
        document["profiles"]![0]!["breadcrumbs"]!["futureBehavior"] = true;

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionTwoMigrationValidatesTheSupersededPathFlagBeforeDiscardingIt()
    {
        var document = CreatePreviousPortableDocument(2);
        document["profiles"]![0]!["fileLabel"]!["showPathRelativeToSolutionRoot"] = "true";

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionThreeDensityMovesFromAppearanceToEveryRowAndHiddenLayoutsStayHidden()
    {
        var document = CreateVersionThreePortableDocument();
        var profile = (JObject)document["profiles"]![0]!;
        profile["appearance"]!["displayStyle"] = "Compact";
        profile["layouts"]!["top"]!["enabled"] = false;

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var actual = upgraded.Profiles[0];

        Assert.Equal(DisplayStyle.Compact, actual.Layouts.Top[0].Density);
        Assert.Equal(DisplayStyle.Compact, actual.Layouts.Bottom[0].Density);
        Assert.Equal(DisplayStyle.Compact, actual.Layouts.BottomControl[0].Density);
        Assert.False(actual.Layouts.Top[0].IsDisplayed);
        Assert.Empty(actual.Layouts.Top[0].Elements);
        var serialized = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        Assert.Null(serialized["profiles"]![0]!["appearance"]!["displayStyle"]);
        Assert.Null(serialized["profiles"]![0]!["layouts"]!["top"]![0]!["enabled"]);
    }

    [Fact]
    public void VersionFourSidesBecomeOneOrderedSequenceWithACollisionSafeFlexibleSpace()
    {
        var document = CreateVersionFourPortableDocument();
        var top = (JObject)document["profiles"]![0]!["layouts"]!["top"]!;
        ((JObject)((JArray)top["leading"]!)[0]!)["instanceId"] = "top/flexible-space";

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var elements = upgraded.Profiles[0].Layouts.Top[0].Elements;

        Assert.Equal(
            new[]
            {
                BuiltInElementIds.LocationBreadcrumbs,
                BuiltInElementIds.StructureBreadcrumbs,
                BuiltInElementIds.FlexibleSpace,
                BuiltInElementIds.LocateInSolutionExplorer,
                BuiltInElementIds.DebugInformation,
                BuiltInElementIds.OpenDefaultEditor,
                BuiltInElementIds.OpenExternalEditor,
                BuiltInElementIds.OpenContainingFolder,
                BuiltInElementIds.OpenTerminal,
                BuiltInElementIds.Options,
            },
            elements.Select(element => element.ElementId));
        var flexibleSpace = Assert.Single(elements, element => element.ElementId == BuiltInElementIds.FlexibleSpace);
        Assert.Equal("top/flexible-space-2", flexibleSpace.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.KeepVisible, flexibleSpace.OverflowBehavior);
    }

    [Fact]
    public void VersionFourTrailingOnlyRowKeepsItsTrailingIntent()
    {
        var document = CreateVersionFourPortableDocument();
        var layouts = document["profiles"]![0]!["layouts"]!;
        var top = layouts["top"]!;
        var bottom = layouts["bottom"]!;
        var moved = (JObject)((JArray)top["leading"]!)[0]!.DeepClone();
        moved["instanceId"] = "bottom/location";
        ((JArray)bottom["trailing"]!).Add(moved);

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var elements = upgraded.Profiles[0].Layouts.Bottom[0].Elements;

        Assert.Equal(
            new[] { BuiltInElementIds.FlexibleSpace, BuiltInElementIds.LocationBreadcrumbs },
            elements.Select(element => element.ElementId));
        Assert.True(upgraded.Profiles[0].Layouts.Bottom[0].IsDisplayed);
    }

    [Fact]
    public void VersionFourDisabledElementsAreOmittedAndMissingSafetyOptionsAreRestored()
    {
        var document = CreateVersionFourPortableDocument();
        var profile = (JObject)document["profiles"]![0]!;
        var structure = FindElement(profile, BuiltInElementIds.StructureBreadcrumbs);
        var options = FindElement(profile, BuiltInElementIds.Options);
        structure["enabled"] = false;
        options["enabled"] = false;

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var elements = upgraded.Profiles[0].Layouts.Top[0].Elements;

        Assert.DoesNotContain(elements, element => element.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        Assert.Equal(BuiltInElementIds.Options, elements[^1].ElementId);
        Assert.True(upgraded.Profiles[0].Layouts.HasRequiredOptionsAccess);
        var serialized = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        Assert.All(
            GetLayoutElements(serialized),
            element => Assert.Null(element["enabled"]));
    }

    [Fact]
    public void HiddenFileLabelStillRequiresABooleanEnabledFlag()
    {
        var document = CreatePreviousPortableDocument(2);
        FindElement(document, BuiltInElementIds.FileLabel)["enabled"] = "false";

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void DisabledSurfaceStillRequiresValidElementSettings()
    {
        var document = CreateVersionThreePortableDocument();
        document["profiles"]![0]!["layouts"]!["top"]!["enabled"] = false;
        FindElement(document, BuiltInElementIds.LocationBreadcrumbs)["settings"]!["showSolutionFolders"] = "true";

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData("overflow")]
    [InlineData("settings")]
    [InlineData("unknown-field")]
    [InlineData("invalid-type")]
    [InlineData("duplicate-id")]
    [InlineData("empty-id")]
    public void DisabledElementsAreValidatedBeforeOmission(string damage)
    {
        var document = CreateVersionFourPortableDocument();
        var hidden = FindElement(document, BuiltInElementIds.FileLabel);
        switch (damage)
        {
            case "overflow": hidden["overflowBehavior"] = "Unsupported"; break;
            case "settings": hidden["settings"]!["display"] = "Unsupported"; break;
            case "unknown-field": hidden["settings"]!["futureSetting"] = true; break;
            case "invalid-type": hidden["elementId"] = 123; break;
            case "empty-id": hidden["instanceId"] = " "; break;
            case "duplicate-id": hidden["instanceId"] = FindElement(document, BuiltInElementIds.Options)["instanceId"]!.DeepClone(); break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void CurrentLayoutElementsRejectTheObsoleteEnabledProperty()
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var element = FindElement(document, BuiltInElementIds.LocationBreadcrumbs);
        Assert.Null(element["enabled"]);
        element["enabled"] = true;

        Assert.Throws<InvalidDataException>(
            () => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData("\"schemaVersion\":1,\"schemaVersion\":1")]
    [InlineData("\"schemaVersion\":1,\"SchemaVersion\":1")]
    public void DuplicatePropertyNamesAreNotSilentlyOverwritten(string properties)
    {
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeState("{" + properties + "}"));
    }

    [Fact]
    public void TrailingJsonAndInvalidTypesDoNotLeakPrivateValues()
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializeMachine(PersistenceTestData.Configuration().Machine));
        json["terminalProfile"] = "secret-token-from-command";
        var error = Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeMachine(json.ToString()));
        Assert.DoesNotContain("secret-token", error.ToString());
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeMachine(
            ConfigurationJsonSerializer.SerializeMachine(PersistenceTestData.Configuration().Machine) + "{}"));
    }

    [Fact]
    public void InvalidInMemoryValuesCannotBeSaved()
    {
        var configuration = PersistenceTestData.Configuration();
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializeMachine(configuration.Machine with { TerminalProfile = (TerminalProfile)999 }));
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializePortable(configuration.Portable with { Profiles = default }));
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializePortable(configuration.Portable with { Rules = [new ProfileRule("rule", ProfileMatchKind.FileExtension, ".cs", "missing")] }));
    }

    private static JObject CreatePreviousPortableDocument(int schemaVersion)
    {
        var document = CreateVersionThreePortableDocument();
        foreach (var profileToken in (JArray)document["profiles"]!)
        {
            var profile = (JObject)profileToken;
            var location = FindElement(profile, BuiltInElementIds.LocationBreadcrumbs);
            var locationSettings = (JObject)location["settings"]!;
            var fileLabel = FindElement(profile, BuiltInElementIds.FileLabel);
            var fileLabelSettings = (JObject)fileLabel["settings"]!;
            var structure = FindElement(profile, BuiltInElementIds.StructureBreadcrumbs);
            var structureSettings = (JObject)structure["settings"]!;

            profile["breadcrumbs"] = new JObject
            {
                ["showSolutionFolders"] = locationSettings["showSolutionFolders"]!.DeepClone(),
                ["showProjectFolders"] = locationSettings["showProjectFolders"]!.DeepClone(),
                ["showParentFolder"] = locationSettings["showParentFolder"]!.DeepClone(),
                ["showSolutionRoot"] = locationSettings["showSolutionRoot"]!.DeepClone(),
                ["showProject"] = locationSettings["showProject"]!.DeepClone(),
                ["showFileNameBreadcrumb"] = locationSettings["showFileName"]!.DeepClone(),
            };
            profile["fileLabel"] = new JObject
            {
                ["style"] = fileLabel["enabled"]!.Value<bool>()
                    ? fileLabelSettings["display"]!.DeepClone()
                    : new JValue("Hidden"),
                ["showPathRelativeToSolutionRoot"] = true,
                ["action"] = fileLabelSettings["doubleClickAction"]!.DeepClone(),
                ["alternateAction"] = fileLabelSettings["controlDoubleClickAction"]!.DeepClone(),
            };
            profile["memberList"] = new JObject
            {
                ["showFilterBoxWhenEmpty"] = structureSettings["showFilterBoxWhenEmpty"]!.DeepClone(),
                ["searchResultViewDefault"] = structureSettings["searchResultViewDefault"]!.DeepClone(),
            };

            foreach (var element in GetLayoutElements(profile))
            {
                element.Remove("settings");
                if (schemaVersion == 1)
                {
                    element.Remove("overflowBehavior");
                }
            }
        }

        document["schemaVersion"] = schemaVersion;
        return document;
    }

    private static JObject CreateVersionThreePortableDocument()
    {
        var document = CreateVersionFourPortableDocument();
        foreach (var profileToken in (JArray)document["profiles"]!)
        {
            var profile = (JObject)profileToken;
            var layouts = (JObject)profile["layouts"]!;
            var density = layouts["top"]!["density"]!.DeepClone();
            profile["appearance"]!["displayStyle"] = density;
            foreach (var surfaceName in new[] { "top", "bottom", "bottomControl" })
            {
                var surface = (JObject)layouts[surfaceName]!;
                var leading = (JArray)surface["leading"]!;
                var trailing = (JArray)surface["trailing"]!;
                var hasElements = leading.Count > 0 || trailing.Count > 0;
                surface.Remove("density");
                surface["enabled"] = hasElements;
            }
        }

        document["schemaVersion"] = 3;
        return document;
    }

    [Fact]
    public void VersionSixAddsHiddenRightControlsWithoutReusingAnExistingRowId()
    {
        var document = CreateVersionSevenPortableDocument();
        var layouts = (JObject)document["profiles"]![0]!["layouts"]!;
        document["schemaVersion"] = 6;
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
        layouts.Remove("bottomControlRight");
        layouts["top"]![0]!["id"] = "bottom-control-right";
        var original = layouts.DeepClone();

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var right = Assert.Single(upgraded.Profiles.Single().Layouts.BottomControlRight);
        Assert.Equal("bottom-control-right-2", right.Id);
        Assert.False(right.IsDisplayed);
        var saved = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        var savedLayouts = (JObject)saved["profiles"]![0]!["layouts"]!;
        savedLayouts.Remove("bottomControlRight");
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(saved.ToString()));
        foreach (var element in GetLayoutElements(saved).Where(IsBreadcrumb))
        {
            var settings = (JObject)element["settings"]!;
            Assert.Equal("Inherit", (string?)settings["breadcrumbStyle"]);
            settings.Remove("breadcrumbStyle");
        }

        RestoreVersionThirteenPopupSettings(saved);
        Assert.True(JToken.DeepEquals(original, savedLayouts));
    }

    [Fact]
    public void VersionFiveWrapsEachExistingRowAndPreservesEmptyRowDensity()
    {
        var document = CreateVersionFivePortableDocument();
        document["profiles"]![0]!["layouts"]!["bottom"]!["density"] = "Compact";
        var first = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var second = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var upgraded = first.Profiles.Single().Layouts;

        Assert.Equal(ConfigurationSchema.Portable, first.SchemaVersion);
        Assert.Equal(["top", "bottom", "bottom-control", "bottom-control-right"], upgraded.AllRows.Select(r => r.Id));
        Assert.Equal(DisplayStyle.Compact, Assert.Single(upgraded.Bottom).Density);
        Assert.Empty(upgraded.Bottom[0].Elements);
        Assert.Equal(ConfigurationDefaults.CreatePortable().Profiles[0].Layouts.Top[0].Elements.ToArray(), upgraded.Top[0].Elements.ToArray());
        var serialized = ConfigurationJsonSerializer.SerializePortable(first);
        Assert.Equal(serialized, ConfigurationJsonSerializer.SerializePortable(second));
        Assert.Equal(serialized, ConfigurationJsonSerializer.SerializePortable(ConfigurationJsonSerializer.DeserializePortable(serialized)));
    }

    [Fact]
    public void VersionFiveRejectsAnUnexpectedRowIdentity()
    {
        var document = CreateVersionFivePortableDocument();
        document["profiles"]![0]!["layouts"]!["top"]!["id"] = "future-id";
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionSixRetainsTheChevronAppearanceAndInheritsOnEverySegment()
    {
        var document = CreateVersionSixPortableDocument();
        var rows = (JArray)document["profiles"]![0]!["layouts"]!["bottom"]!;
        var extra = (JObject)rows[0]!.DeepClone();
        extra["id"] = "extra";
        rows.Add(extra);
        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        Assert.Equal(ConfigurationSchema.Portable, upgraded.SchemaVersion);
        Assert.Equal(BreadcrumbStyle.Chevrons, upgraded.Profiles.Single().Appearance.DefaultBreadcrumbStyle);
        Assert.Equal("\uFE65", upgraded.Profiles.Single().Appearance.BreadcrumbSeparator);
        var layouts = upgraded.Profiles.Single().Layouts;
        Assert.Equal(5, layouts.AllRows.Count());
        Assert.All(layouts.AllElements.Select(element => element.Settings).OfType<BreadcrumbElementSettings>(),
            settings => Assert.Equal(BreadcrumbStyle.Inherit, settings.BreadcrumbStyle));
    }

    [Theory]
    [InlineData(7, "\uFE65")]
    [InlineData(8, "::")]
    public void BreadcrumbPreviewsKeepTheirStyleAndGainTheRightControlsRow(int version, string separator)
    {
        var document = CreateVersionSixPortableDocument();
        document["schemaVersion"] = version;
        document["general"]!["defaultBreadcrumbStyle"] = "Underline";
        if (version == 8)
        {
            document["general"]!["breadcrumbSeparator"] = separator;
        }

        foreach (var row in document.SelectTokens("profiles[*].layouts.*[*]"))
        {
            row["breadcrumbStyle"] = "Inherit";
        }

        document["profiles"]![0]!["layouts"]!["top"]![0]!["breadcrumbStyle"] = "Chevrons";

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var profile = upgraded.Profiles.Single();
        Assert.Equal(separator, profile.Appearance.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Underline, profile.Appearance.DefaultBreadcrumbStyle);
        Assert.Equal(BreadcrumbStyle.Chevrons, RowItem.At(profile.Layouts.Top[0].Elements, 0).TrailStyle);
        Assert.Empty(Assert.Single(profile.Layouts.BottomControlRight).Elements);
    }

    [Fact]
    public void VersionSevenRejectsMixedPreviewAndReleasedSettings()
    {
        var document = CreateVersionSevenPortableDocument();
        document["general"]!["defaultBreadcrumbStyle"] = "Underline";
        foreach (var row in document.SelectTokens("profiles[*].layouts.*[*]"))
        {
            row["breadcrumbStyle"] = "Inherit";
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionSevenLinksOnlySectionsThatMatchTheActiveDefault()
    {
        var document = CreateVersionSevenPortableDocument();
        var profiles = (JArray)document["profiles"]!;
        var active = (JObject)profiles[0]!.DeepClone();
        active["id"] = "active";
        profiles.Add(active);
        document["defaultProfileId"] = "active";
        var custom = (JObject)active.DeepClone();
        custom["id"] = "custom";
        custom["appearance"]!["lightColors"]!["projectBackground"]!["name"] = "Gold";
        profiles.Add(custom);
        var background = (JObject)active.DeepClone();
        background["id"] = "background";
        background["appearance"]!["visualStyle"] = "FullRowToolWindow";
        profiles.Add(background);

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        Assert.Equal(AppearanceInheritance.All, upgraded.Profiles[0].InheritAppearance);
        Assert.Equal(AppearanceInheritance.None, upgraded.Profiles[1].InheritAppearance);
        Assert.Equal(AppearanceInheritance.All with { BreadcrumbColors = false }, upgraded.Profiles[2].InheritAppearance);
        Assert.Equal(System.Drawing.Color.Gold, upgraded.Profiles[2].Appearance.LightColors.ProjectBackground);
        Assert.Equal(AppearanceInheritance.All with { RowBackground = false }, upgraded.Profiles[3].InheritAppearance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VersionNinePreservesExplicitLayoutWideInheritance(bool inherit)
    {
        var document = CreateVersionTenPortableDocument();
        document["schemaVersion"] = 9;
        var profiles = (JArray)document["profiles"]!;
        profiles[0]!["inheritAppearance"] = false;
        var copy = (JObject)profiles[0]!.DeepClone();
        copy["id"] = "copy";
        copy["inheritAppearance"] = inherit;
        copy["appearance"]!["breadcrumbSeparator"] = "::";
        profiles.Add(copy);

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var layout = upgraded.GetProfile("copy");
        Assert.Equal(AppearanceInheritance.None, upgraded.Profiles[0].InheritAppearance);
        Assert.Equal(inherit ? AppearanceInheritance.All : AppearanceInheritance.None, layout.InheritAppearance);
        Assert.Equal(inherit ? "\uFE65" : "::", upgraded.GetAppearance(layout).BreadcrumbSeparator);
        Assert.Equal("::", layout.Appearance.BreadcrumbSeparator);
    }

    [Theory]
    [InlineData("breadcrumbs")]
    [InlineData("rowBackground")]
    [InlineData("breadcrumbColors")]
    public void AppearanceInheritanceRequiresEachSectionAndRejectsSelfInheritance(string section)
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var inheritance = (JObject)document["profiles"]![0]!["inheritAppearance"]!;
        inheritance[section] = true;
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
        inheritance.Remove(section);
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("\\")]
    [InlineData("\u203A")]
    [InlineData("\u2022")]
    [InlineData("-")]
    [InlineData("::")]
    public void PathSeparatorRoundTrips(string separator)
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        var profile = defaults.Profiles[0];
        var portable = defaults with { Profiles = [profile with { Appearance = profile.Appearance with { BreadcrumbSeparator = separator } }] };
        var json = ConfigurationJsonSerializer.SerializePortable(portable);
        Assert.Equal(separator, ConfigurationJsonSerializer.DeserializePortable(json).Profiles.Single().Appearance.BreadcrumbSeparator);
    }

    [Theory]
    [InlineData(true, "Inherit")]
    [InlineData(true, "Unknown")]
    [InlineData(false, "Unknown")]
    public void InvalidBreadcrumbStylesAreRejected(bool layout, string value)
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var profile = document["profiles"]![0]!;
        var settings = layout ? profile["appearance"]! : FindElement(document, BuiltInElementIds.LocationBreadcrumbs)["settings"]!;
        settings[layout ? "defaultBreadcrumbStyle" : "breadcrumbStyle"] = value;
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData(VisualStyle.FullRowTransparent)]
    [InlineData(VisualStyle.FullRowToolWindow)]
    [InlineData(VisualStyle.FullRowCommandBar)]
    public void VersionTenPreservesTheExistingTopBarAndThemeEdge(VisualStyle background)
    {
        var document = CreateVersionTenPortableDocument();
        document["profiles"]![0]!["appearance"]!["visualStyle"] = background.ToString();
        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var row = upgraded.Profiles.Single().Appearance.Row;
        Assert.Equal(background, row.Background);
        Assert.True(row.ShowEdge);
        Assert.False(row.UseCustomEdgeColor);
    }

    [Fact]
    public void VersionElevenKeepsTheDefaultIconBehaviorForMixedRowStyles()
    {
        var document = CreateVersionTwelvePortableDocument();
        document["schemaVersion"] = 11;
        var profile = document["profiles"]![0]!;
        ((JObject)profile["appearance"]!).Remove("breadcrumbIcons");
        profile["appearance"]!["defaultBreadcrumbStyle"] = "Text";
        profile["layouts"]!["top"]![0]!["breadcrumbStyle"] = "Tags";

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString()).Profiles.Single();
        Assert.Equal(BreadcrumbIconMode.StyleDefault, upgraded.Appearance.BreadcrumbIcons.Mode);
        Assert.Equal(BreadcrumbStyle.Text, upgraded.Appearance.DefaultBreadcrumbStyle);
        Assert.Equal(BreadcrumbStyle.Tags, RowItem.At(upgraded.Layouts.Top[0].Elements, 0).TrailStyle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"mode":"Other","custom":[]}""")]
    [InlineData("""{"mode":"Custom","custom":["File","File"]}""")]
    [InlineData("""{"mode":"Custom","custom":["Other"]}""")]
    public void InvalidOrMissingIconSettingsAreRejected(string? json)
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var appearance = (JObject)document["profiles"]![0]!["appearance"]!;
        if (json == null)
        {
            appearance.Remove("breadcrumbIcons");
        }
        else
        {
            appearance["breadcrumbIcons"] = JObject.Parse(json);
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void RowAppearanceRequiresTheCompleteCurrentSchema()
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var appearance = (JObject)document["profiles"]![0]!["appearance"]!;
        var row = (JObject)appearance["row"]!;
        row.Remove("showEdge");
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));

        document["schemaVersion"] = 10;
        appearance["visualStyle"] = "FullRowTransparent";
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Fact]
    public void VersionTwelveCopiesEachRowStyleToBothKindsOfBreadcrumbOnly()
    {
        var document = CreateVersionTwelvePortableDocument();
        var rows = (JArray)document["profiles"]![0]!["layouts"]!["top"]!;
        var first = (JObject)rows[0]!;
        first["breadcrumbStyle"] = "Tags";
        var copy = (JObject)first.DeepClone();
        copy["id"] = "second";
        copy["breadcrumbStyle"] = "Underline";
        foreach (var element in (JArray)copy["elements"]!)
        {
            element["instanceId"] = "copy-" + (string?)element["instanceId"];
        }

        rows.Add(copy);
        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var saved = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        var top = (JArray)saved["profiles"]![0]!["layouts"]!["top"]!;
        Assert.All(saved.SelectTokens("profiles[*].layouts.*[*]"), row => Assert.Null(row["breadcrumbStyle"]));
        foreach (var row in top)
        {
            var elements = row["elements"]!.Cast<JObject>().ToArray();
            Assert.Equal(2, elements.Count(IsBreadcrumb));
            foreach (var element in elements)
            {
                var expected = (string?)row["id"] == "second" ? "Underline" : "Tags";
                Assert.Equal(IsBreadcrumb(element) ? expected : null, (string?)element["settings"]!["breadcrumbStyle"]);
            }
        }
    }

    [Theory]
    [InlineData("missing-row")]
    [InlineData("invalid-empty-row")]
    [InlineData("mixed-shape")]
    [InlineData("missing-segment")]
    [InlineData("unexpected-row")]
    public void BreadcrumbStyleRequiresTheCorrectDocumentShape(string damage)
    {
        var document = damage is "missing-segment" or "unexpected-row"
            ? JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()))
            : CreateVersionTwelvePortableDocument();
        var layouts = document["profiles"]![0]!["layouts"]!;
        var settings = (JObject)FindElement(document, BuiltInElementIds.StructureBreadcrumbs)["settings"]!;
        switch (damage)
        {
            case "missing-row": ((JObject)layouts["top"]![0]!).Remove("breadcrumbStyle"); break;
            case "invalid-empty-row": layouts["bottom"]![0]!["breadcrumbStyle"] = "Future"; break;
            case "mixed-shape": settings["breadcrumbStyle"] = "Text"; break;
            case "missing-segment": settings.Remove("breadcrumbStyle"); break;
            case "unexpected-row": layouts["top"]![0]!["breadcrumbStyle"] = "Text"; break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VersionThirteenMovesViewAndCopiesFilterToLocationInTheSameRow(bool adjacent)
    {
        var document = CreateVersionThirteenPortableDocument();
        var structure = FindElement(document, BuiltInElementIds.StructureBreadcrumbs);
        structure["settings"]!["searchResultViewDefault"] = "List";
        structure["settings"]!["showFilterBoxWhenEmpty"] = true;
        if (!adjacent)
        {
            structure.Remove();
            var items = (JArray)document["profiles"]![0]!["layouts"]!["top"]![0]!["elements"]!;
            items.Insert(items.Count - 1, structure);
        }

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var saved = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        var location = FindElement(saved, BuiltInElementIds.LocationBreadcrumbs)["settings"]!;
        var code = FindElement(saved, BuiltInElementIds.StructureBreadcrumbs)["settings"]!;
        Assert.Equal("List", (string?)location["searchResultViewDefault"]);
        Assert.True((bool)location["showFilterBoxWhenEmpty"]!);
        Assert.True((bool)code["showFilterBoxWhenEmpty"]!);
        Assert.Null(code["searchResultViewDefault"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ProfileWidePopupDefaultsReachLocationWithoutCodeStructure(int version)
    {
        var document = CreatePreviousPortableDocument(version);
        var preferences = document["profiles"]![0]!["memberList"]!;
        preferences["searchResultViewDefault"] = "RememberLastUsed";
        preferences["showFilterBoxWhenEmpty"] = true;
        FindElement(document, BuiltInElementIds.StructureBreadcrumbs).Remove();

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var location = LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(upgraded.Profiles.Single(), BuiltInElementIds.LocationBreadcrumbs);
        Assert.Equal(MemberTreeSearchResultView.RememberLastUsed, location.SearchResultViewDefault);
        Assert.True(location.ShowFilterBoxWhenEmpty);
    }

    [Theory]
    [InlineData("invalid-orphan-view")]
    [InlineData("missing-view")]
    [InlineData("mixed-shape")]
    [InlineData("extra-view")]
    [InlineData("missing-filter")]
    public void PopupSettingsRequireTheCorrectDocumentShape(string damage)
    {
        var document = damage is "extra-view" or "missing-filter"
            ? JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()))
            : CreateVersionThirteenPortableDocument();
        var location = FindElement(document, BuiltInElementIds.LocationBreadcrumbs);
        var settings = (JObject)FindElement(document, BuiltInElementIds.StructureBreadcrumbs)["settings"]!;
        switch (damage)
        {
            case "invalid-orphan-view":
                location.Remove();
                settings["searchResultViewDefault"] = "Unknown";
                break;
            case "missing-view": settings.Remove("searchResultViewDefault"); break;
            case "mixed-shape": location["settings"]!["showFilterBoxWhenEmpty"] = true; break;
            case "extra-view": settings["searchResultViewDefault"] = "Tree"; break;
            case "missing-filter": ((JObject)location["settings"]!).Remove("showFilterBoxWhenEmpty"); break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    private static bool IsBreadcrumb(JObject element) =>
        (string?)element["elementId"] is BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs;

    private static JObject CreateVersionThirteenPortableDocument()
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        document["schemaVersion"] = 13;
        RestoreVersionThirteenPopupSettings(document);
        return document;
    }

    private static void RestoreVersionThirteenPopupSettings(JObject document)
    {
        var location = (JObject)FindElement(document, BuiltInElementIds.LocationBreadcrumbs)["settings"]!;
        var structure = (JObject)FindElement(document, BuiltInElementIds.StructureBreadcrumbs)["settings"]!;
        structure["searchResultViewDefault"] = location["searchResultViewDefault"]!;
        location.Remove("searchResultViewDefault");
        location.Remove("showFilterBoxWhenEmpty");
    }

    private static JObject CreateVersionTwelvePortableDocument()
    {
        var document = CreateVersionThirteenPortableDocument();
        document["schemaVersion"] = 12;
        foreach (var element in GetLayoutElements(document).Where(IsBreadcrumb))
        {
            ((JObject)element["settings"]!).Remove("breadcrumbStyle");
        }

        foreach (var row in document.SelectTokens("profiles[*].layouts.*[*]"))
        {
            row["breadcrumbStyle"] = "Inherit";
        }

        return document;
    }

    private static JObject CreateVersionTenPortableDocument()
    {
        var document = CreateVersionTwelvePortableDocument();
        document["schemaVersion"] = 10;
        var appearance = (JObject)document["profiles"]![0]!["appearance"]!;
        appearance.Remove("breadcrumbIcons");
        appearance["visualStyle"] = appearance["row"]!["background"];
        appearance.Remove("row");
        return document;
    }

    private static JObject CreateVersionSevenPortableDocument()
    {
        var document = CreateVersionTenPortableDocument();
        var profile = (JObject)document["profiles"]![0]!;
        profile.Remove("inheritAppearance");
        var appearance = (JObject)profile["appearance"]!;
        appearance.Remove("defaultBreadcrumbStyle");
        appearance.Remove("breadcrumbSeparator");
        foreach (var row in document.SelectTokens("profiles[*].layouts.*[*]").Cast<JObject>())
        {
            row.Remove("breadcrumbStyle");
        }

        document["schemaVersion"] = 7;
        return document;
    }

    private static JObject CreateVersionSixPortableDocument()
    {
        var document = CreateVersionSevenPortableDocument();
        ((JObject)document["profiles"]![0]!["layouts"]!).Remove("bottomControlRight");
        document["schemaVersion"] = 6;
        return document;
    }

    private static JObject CreateVersionFivePortableDocument()
    {
        var document = CreateVersionSixPortableDocument();
        foreach (var profile in (JArray)document["profiles"]!)
        {
            foreach (var property in ((JObject)profile["layouts"]!).Properties())
            {
                var row = (JObject)property.Value.Single();
                row.Remove("id");
                property.Value = row;
            }
        }

        document["schemaVersion"] = 5;
        return document;
    }

    private static JObject CreateVersionFourPortableDocument()
    {
        var document = CreateVersionFivePortableDocument();
        foreach (var profileToken in (JArray)document["profiles"]!)
        {
            var layouts = (JObject)profileToken["layouts"]!;
            foreach (var surfaceName in new[] { "top", "bottom", "bottomControl" })
            {
                var surface = (JObject)layouts[surfaceName]!;
                var leading = new JArray();
                var trailing = new JArray();
                var target = leading;
                foreach (var elementToken in (JArray)surface["elements"]!)
                {
                    var element = (JObject)elementToken;
                    if (string.Equals((string?)element["elementId"], BuiltInElementIds.FlexibleSpace, StringComparison.Ordinal))
                    {
                        target = trailing;
                    }
                    else
                    {
                        var historicalElement = (JObject)element.DeepClone();
                        historicalElement["enabled"] = true;
                        target.Add(historicalElement);
                    }
                }

                if (surfaceName == "top")
                {
                    var structureIndex = leading
                        .Cast<JObject>()
                        .Select((element, index) => new { Element = element, Index = index })
                        .Single(item => string.Equals(
                            (string?)item.Element["elementId"],
                            BuiltInElementIds.StructureBreadcrumbs,
                            StringComparison.Ordinal))
                        .Index;
                    leading.Insert(structureIndex + 1, CreateHistoricalHiddenFileLabel());
                }

                surface.Remove("elements");
                surface["leading"] = leading;
                surface["trailing"] = trailing;
            }
        }

        document["schemaVersion"] = 4;
        return document;
    }

    private static JObject CreateHistoricalHiddenFileLabel() => new()
    {
        ["instanceId"] = "top/file-label",
        ["elementId"] = BuiltInElementIds.FileLabel,
        ["enabled"] = false,
        ["overflowBehavior"] = nameof(LayoutOverflowBehavior.OverflowFirst),
        ["settings"] = new JObject
        {
            ["display"] = nameof(FileLabelDisplay.FileName),
            ["doubleClickAction"] = nameof(FileAction.OpenContainingFolder),
            ["controlDoubleClickAction"] = nameof(FileAction.OpenInExternalEditor),
        },
    };

    private static JObject FindElement(JObject documentOrProfile, string elementId) =>
        GetLayoutElements(documentOrProfile).First(element => string.Equals((string?)element["elementId"], elementId, StringComparison.Ordinal));

    private static IEnumerable<JObject> GetLayoutElements(JObject documentOrProfile)
    {
        if (documentOrProfile["profiles"] is JArray profiles)
        {
            foreach (var profile in profiles.Cast<JObject>())
            {
                foreach (var element in GetLayoutElements(profile))
                {
                    yield return element;
                }
            }

            yield break;
        }

        var layouts = documentOrProfile["layouts"]!;
        foreach (var surface in ((JObject)layouts).PropertyValues())
        {
            if (surface is JArray rows)
            {
                foreach (var row in rows)
                {
                    foreach (var element in (JArray)row["elements"]!)
                    {
                        yield return (JObject)element;
                    }
                }

                continue;
            }

            if (surface["elements"] is JArray elements)
            {
                foreach (var element in elements)
                {
                    yield return (JObject)element;
                }

                continue;
            }

            foreach (var alignment in new[] { "leading", "trailing" })
            {
                foreach (var element in (JArray)surface[alignment]!)
                {
                    yield return (JObject)element;
                }
            }
        }
    }
}
