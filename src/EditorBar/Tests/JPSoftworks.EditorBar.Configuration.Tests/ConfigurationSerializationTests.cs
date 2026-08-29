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
    public void PortableDocumentContainsNoMachineOrOnboardingData()
    {
        var json = PersistenceTestData.PortableJson(PersistenceTestData.Configuration());
        foreach (var name in new[] { "externalEditorCommand", "terminalCommand", "debugMode", "ratingRequests", "lastAcknowledgedReleaseVersion", "welcomeCompleted" })
        {
            Assert.DoesNotContain('"' + name + '"', json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("custom value for", json);
    }

    [Fact]
    public void ProfilesOrderedRulesAndUnavailableElementsSurviveSerialization()
    {
        var configuration = PersistenceTestData.Configuration().Portable;
        var profile = configuration.Profiles[0];
        var top = profile.Layouts.Top with { Leading = profile.Layouts.Top.Leading.Add(new LayoutElement("top/future", "future-element", false)) };
        profile = profile with { Layouts = profile.Layouts with { Top = top } };
        var second = profile with { Id = "csharp", Name = "C#" };
        configuration = configuration with
        {
            Profiles = [profile, second],
            Rules = [new ProfileRule("first", ProfileMatchKind.FileExtension, ".cs", "csharp"), new ProfileRule("second", ProfileMatchKind.ContentType, "text", profile.Id)],
        };
        var json = ConfigurationJsonSerializer.SerializePortable(configuration);
        Assert.Equal(json, ConfigurationJsonSerializer.SerializePortable(ConfigurationJsonSerializer.DeserializePortable(json)));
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
    [InlineData("null-elements")]
    [InlineData("duplicate-instance")]
    public void InvalidOrUnsupportedDocumentsFailClosed(string damage)
    {
        var json = JObject.Parse(PersistenceTestData.PortableJson(PersistenceTestData.Configuration()));
        var profile = json["profiles"]![0]!;
        var populatedLeading = ((JObject)profile["layouts"]!).Properties()
            .Select(property => (JArray)property.Value["leading"]!)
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
            case "invalid-enum": profile["appearance"]!["displayStyle"] = "Unsupported"; break;
            case "integer-enum": profile["appearance"]!["displayStyle"] = 0; break;
            case "missing-overflow-behavior": ((JObject)populatedLeading[0]!).Remove("overflowBehavior"); break;
            case "null-elements": profile["layouts"]!["top"]!["leading"] = null; break;
            case "duplicate-instance": populatedLeading[1]!["instanceId"] = populatedLeading[0]!["instanceId"]!.DeepClone(); break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(json.ToString()));
    }

    [Fact]
    public void VersionOnePortableDocumentsGainExplicitOverflowBehavior()
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        document["schemaVersion"] = 1;
        foreach (var element in GetLayoutElements(document))
        {
            element.Remove("overflowBehavior");
        }

        var upgraded = ConfigurationJsonSerializer.DeserializePortable(document.ToString());

        Assert.Equal(ConfigurationSchema.Portable, upgraded.SchemaVersion);
        foreach (var surface in new[]
        {
            upgraded.Profiles[0].Layouts.Top,
            upgraded.Profiles[0].Layouts.Bottom,
            upgraded.Profiles[0].Layouts.BottomControl,
        })
        {
            foreach (var element in surface.Leading.Concat(surface.Trailing))
            {
                Assert.Equal(
                    LayoutElementCatalog.GetDefaultOverflowBehavior(element.ElementId),
                    element.OverflowBehavior);
            }
        }

        var serialized = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(upgraded));
        Assert.Equal(ConfigurationSchema.Portable, (int)serialized["schemaVersion"]!);
        Assert.All(GetLayoutElements(serialized), element => Assert.NotNull(element["overflowBehavior"]));
    }

    [Fact]
    public void VersionOneMigrationRejectsAHybridOrMalformedElementShape()
    {
        var document = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        document["schemaVersion"] = 1;
        var elements = GetLayoutElements(document).ToArray();
        foreach (var element in elements.Skip(1))
        {
            element.Remove("overflowBehavior");
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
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

    private static IEnumerable<JObject> GetLayoutElements(JObject document)
    {
        foreach (var profile in (JArray)document["profiles"]!)
        {
            var layouts = profile!["layouts"]!;
            foreach (var surfaceName in new[] { "top", "bottom", "bottomControl" })
            {
                var surface = layouts[surfaceName]!;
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
}
