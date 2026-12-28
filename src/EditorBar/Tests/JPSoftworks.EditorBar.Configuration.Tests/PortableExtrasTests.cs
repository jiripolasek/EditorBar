// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class PortableExtrasTests
{
    [Fact]
    public async Task FutureWriterKeepsExtrasAndHistoryThroughOfflineLayoutEditsAndRestart()
    {
        var context = await ServiceTestContext.CreateAsync();
        var defaults = ConfigurationDefaults.CreatePortable();
        await context.Service.UpdatePortableAsync(_ => defaults);
        var previous = new string('A', 64);
        var incoming = FutureDocument(defaults);
        var incomingHash = ConfigurationContentHash.Compute(incoming.ToString());
        var payload = ToPayload(incoming, previous);
        var store = new TestSettingsManager { Enabled = true, Payload = payload };

        using (var sync = new RoamingSettings(context.Service, store))
        {
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Current, sync.Status.State);
            Assert.Equal(incomingHash, store.Baseline);
            Assert.Empty(store.Uploads);
            Assert.Equal(payload, store.Payload);
        }

        using (var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue))
        {
            var advanced = new AdvancedOptionsSectionEditor(dialog);
            Assert.Contains("preserved", advanced.GetSyncStatusText(RoamingState.Current));
            Assert.Equal(incoming.ToString(), advanced.ExportPortable());

            var profiles = new ProfilesOptionsSectionEditor(dialog, () => "copy");
            profiles.RenameSelectedProfile("Renamed on 5.1");
            var details = new ProfileDetailsOptionsEditor(profiles);
            details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.OrangeRed);
            profiles.DuplicateSelectedProfile();
            Assert.Null(profiles.SelectedProfile!.Extras);
            Assert.True(profiles.TrySelectProfile(defaults.DefaultProfileId));

            var editor = new ProfileLayoutsOptionsEditor(profiles);
            var row = editor.SelectedRow;
            editor.SetRowDensity(row, DisplayStyle.Compact);
            editor.ResetRow(row);
            Assert.Equal(DisplayStyle.Normal, editor.GetRowDensity(row));
            editor.SetRowDensity(row, DisplayStyle.Compact);
            editor.ResetToDefaults();
            Assert.Equal(DisplayStyle.Normal, editor.GetRowDensity(row));
            await dialog.ApplyAsync();
        }

        var restarted = context.CreateService();
        await restarted.InitializeAsync();
        var saved = restarted.Current.Configuration.Portable;
        Assert.Equal("Renamed on 5.1", saved.Profiles[0].Name);
        Assert.Equal(Color.OrangeRed, saved.Profiles[0].Appearance.DarkColors.ProjectBackground);
        Assert.Null(saved.GetProfile("copy").Extras);
        var expected = FutureDocument(saved);
        var expectedHash = ConfigurationContentHash.Compute(expected.ToString());
        using var resumed = new RoamingSettings(restarted, store);
        await resumed.RefreshAsync();
        await resumed.RefreshAsync();
        Assert.Equal(RoamingState.Current, resumed.Status.State);
        Assert.Equal(ToPayload(expected, incomingHash, previous), Assert.Single(store.Uploads));
        Assert.Equal(expectedHash, store.Baseline);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public void EditingGlobalBranchRulesPreservesBothScopesOfExtrasAndSyncHistory()
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        var previous = new string('A', 64);
        var incoming = FutureDocument(defaults);
        var source = RoamingDocument.Read(ToPayload(incoming, previous));
        var rule = new LabelStyleRule("feature/*", Color.Blue, "\u2605");
        var rules = new ContextLabelSettings([rule]);

        var edited = source.Settings.WithBranchRules(ContextLabelSettings.Empty, rules);
        var payload = new RoamingDocument(edited).Write(source);

        var expected = FutureDocument(defaults with { GitBranch = rules });
        var originalHash = ConfigurationContentHash.Compute(incoming.ToString());
        Assert.Equal(ToPayload(expected, originalHash, previous), payload);
        Assert.Equal(rule, Assert.Single(RoamingDocument.Read(payload).Settings.GitBranch.Rules));
    }

    [Fact]
    public void EmptyAndMissingExtrasHaveOneRepresentationAndHash()
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        var json = ConfigurationJsonSerializer.SerializePortable(defaults);
        var document = StrictJson.Parse(json);
        document["extras"] = new JObject();
        document["profiles"]![0]!["extras"] = new JObject();
        var empty = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        Assert.False(empty.HasUnknownSettings);
        Assert.Equal(json, ConfigurationJsonSerializer.SerializePortable(empty));
        Assert.Equal(new RoamingDocument(defaults).Hash, new RoamingDocument(empty).Hash);
        Assert.DoesNotContain("\"extras\"", new RoamingDocument(empty).Write(null));
    }

    [Fact]
    public async Task ImportReplacesBothScopesAndResetAllRemovesThem()
    {
        var context = await ServiceTestContext.CreateAsync();
        var document = FutureDocument(ConfigurationDefaults.CreatePortable());
        using (var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue))
        {
            var editor = new AdvancedOptionsSectionEditor(dialog);
            Assert.True(editor.ImportPortable(document.ToString()));
            await dialog.ApplyAsync();
            Assert.Equal(document.ToString(), editor.ExportPortable());

            document.Remove("extras");
            document["profiles"]![0]!["extras"] = new JObject { ["imported"] = true };
            Assert.True(editor.ImportPortable(document.ToString()));
            await dialog.ApplyAsync();
            Assert.Equal(document.ToString(), editor.ExportPortable());
            Assert.Contains("preserved", editor.GetSyncStatusText(RoamingState.Current));

            ((JObject)document["profiles"]![0]!).Remove("extras");
            document["extras"] = new JObject { ["global"] = 42 };
            Assert.True(editor.ImportPortable(document.ToString()));
            await dialog.ApplyAsync();
            Assert.Equal(document.ToString(), editor.ExportPortable());
            Assert.Contains("preserved", editor.GetSyncStatusText(RoamingState.Current));

            Assert.True(editor.ImportPortable(FutureDocument(ConfigurationDefaults.CreatePortable()).ToString()));
            await dialog.ApplyAsync();
        }

        await context.Service.UpdatePortableAsync(_ => ConfigurationDefaults.CreatePortable());
        var restarted = context.CreateService();
        await restarted.InitializeAsync();
        Assert.False(restarted.Current.Configuration.Portable.HasUnknownSettings);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("array")]
    [InlineData("number")]
    [InlineData("profile-string")]
    [InlineData("row")]
    [InlineData("element")]
    [InlineData("known-settings")]
    [InlineData("general")]
    [InlineData("unknown")]
    public void ExtrasAreOptionalObjectsOnlyOnTheConfigurationAndLayout(string invalid)
    {
        var document = StrictJson.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        var profile = document["profiles"]![0]!;
        var row = profile["layouts"]!["top"]![0]!;
        var element = row["elements"]![0]!;
        switch (invalid)
        {
            case "null": document["extras"] = null; break;
            case "array": document["extras"] = new JArray(); break;
            case "number": document["extras"] = 1.5; break;
            case "profile-string": profile["extras"] = "value"; break;
            case "row": row["extras"] = new JObject(); break;
            case "element": element["extras"] = new JObject(); break;
            case "known-settings": element["settings"]!["extras"] = new JObject(); break;
            case "general": document["general"]!["extras"] = new JObject(); break;
            case "unknown": document["futurePreference"] = true; break;
            default: throw new ArgumentOutOfRangeException(nameof(invalid));
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SchemaSixStillRejectsExtras(bool onLayout)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Roaming", "v5.0.0", "local.json");
        var document = StrictJson.Parse(File.ReadAllText(path));
        var target = onLayout ? document["profiles"]![0]! : document;
        target["extras"] = new JObject { ["future"] = true };
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    private static JObject FutureDocument(PortableConfiguration settings)
    {
        // Simulate the writer independently of the extras converter and roaming hash.
        var known = settings with
        {
            Extras = null,
            Profiles = [.. settings.Profiles.Select(profile => profile with { Extras = null })],
        };
        var document = StrictJson.Parse(ConfigurationJsonSerializer.SerializePortable(known));
        document["extras"] = new JObject
        {
            ["zLast"] = new JObject { ["y"] = new JRaw("0.123456789012345678901234567890"), ["a"] = false },
            ["aFirst"] = new JArray("2030-01-02T03:04:05Z", 17, true),
        };
        document["profiles"]![0]!["extras"] = new JObject
        {
            ["zoom"] = new JArray(new JRaw("-1.2345678901234567890e-120"), new JObject { ["key"] = "value" }),
            ["accent"] = "sky",
        };
        return document;
    }

    private static string ToPayload(JObject portable, params string[] previous)
    {
        var document = (JObject)portable.DeepClone();
        ((JObject)document["general"]!).Remove("enabled");
        document.Add("previous", new JArray(previous));
        return document.ToString(Formatting.None);
    }
}
