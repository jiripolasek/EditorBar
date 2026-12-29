// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class StructurePreferencesTests
{
    [Fact]
    public void LanguagesFollowTheDefaultUntilOverridden()
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        foreach (var language in Enum.GetValues<OutlineFormat>())
        {
            Assert.True(defaults.IsStructureEnabled(language));
            Assert.Null(defaults.StructureOverride(language));
        }

        var settings = defaults.WithStructureEnabled(OutlineFormat.CSharp, true)
            .WithStructureEnabled(null, false);
        Assert.True(settings.IsStructureEnabled(OutlineFormat.CSharp));
        Assert.False(settings.IsStructureEnabled(OutlineFormat.Json));
        Assert.False(settings.IsStructureEnabled(null));
        settings = settings.WithStructureEnabled(OutlineFormat.CSharp, null);
        Assert.False(settings.IsStructureEnabled(OutlineFormat.CSharp));
        Assert.Null(defaults.Extras);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuickEnableChangesOnlyTheCurrentLanguageAndLeavesLayoutsAlone(bool enabledByDefault)
    {
        var before = ConfigurationDefaults.CreatePortable()
            .WithStructureEnabled(null, enabledByDefault)
            .WithStructureEnabled(OutlineFormat.Json, false);

        var after = before.EnableStructure(OutlineFormat.Json);
        Assert.True(after.IsStructureEnabled(OutlineFormat.Json));
        Assert.Equal(enabledByDefault ? (bool?)null : true, after.StructureOverride(OutlineFormat.Json));
        Assert.Equal(enabledByDefault, after.IsStructureEnabled(OutlineFormat.Markdown));
        Assert.False(before.IsStructureEnabled(OutlineFormat.Json));
        Assert.Equal(before.Profiles, after.Profiles);
        Assert.Same(after, after.EnableStructure(OutlineFormat.Json));
    }

    [Fact]
    public void AllSupportedFormatsHaveOneRowAndSqlDialectsShareAChoice()
    {
        var entries = StructurePreferences.Languages.Select(StructurePreferences.DisplayName).ToArray();
        Assert.All(Enum.GetValues<OutlineFormat>(), format => Assert.Single(entries, name => name == StructurePreferences.DisplayName(format)));
        var settings = ConfigurationDefaults.CreatePortable().WithStructureEnabled(OutlineFormat.Sql, false);
        Assert.False(settings.IsStructureEnabled(OutlineFormat.TransactSql));
        Assert.False(settings.IsStructureEnabled(OutlineFormat.PostgreSql));
        Assert.False(settings.IsStructureEnabled(OutlineFormat.MySql));
        Assert.False(settings.IsStructureEnabled(OutlineFormat.Sqlite));
    }

    [Fact]
    public async Task ChangesStayInTheDraftUntilApplyAndRefreshOpenRows()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new LanguagesOptionsSectionEditor(dialog);
        var json = Assert.Single(editor.Languages, row => row.Matches("json", false));
        var xml = Assert.Single(editor.Languages, row => row.Matches("XAML", false));
        json.Enabled = false;
        Assert.True(dialog.IsDirty);
        Assert.Empty(context.Store.Writes);
        dialog.Cancel();
        Assert.True(json.Enabled);
        Assert.Null(dialog.Draft.Portable.Extras);

        editor.Defaults.Enabled = false;
        xml.Enabled = true;
        await dialog.ApplyAsync();
        Assert.True(Assert.Single(context.Changes).RequiresRowRefresh());

        var restarted = context.CreateService();
        await restarted.InitializeAsync();
        var settings = restarted.Current.Configuration.Portable;
        Assert.False(settings.HasUnknownSettings);
        Assert.False(settings.IsStructureEnabled(OutlineFormat.Json));
        Assert.True(settings.IsStructureEnabled(OutlineFormat.Xml));
        Assert.Null(settings.StructureOverride(OutlineFormat.Json));
    }

    [Fact]
    public async Task FilteringAndResettingAnOverrideRestoresInheritance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new LanguagesOptionsSectionEditor(dialog);
        var json = Assert.Single(editor.Languages, row => row.Matches("JsOnC", false));
        Assert.DoesNotContain(editor.Languages, row => row.Matches("", true));

        json.Enabled = false;
        editor.Defaults.Enabled = false;
        Assert.True(json.IsOverride);
        Assert.False(editor.Defaults.IsOverride);
        Assert.Same(json, Assert.Single(editor.Languages, row => row.Matches("", true)));
        Assert.DoesNotContain(editor.Languages, row => row.Matches("C#", true));

        json.Reset();
        Assert.False(json.Matches("json", true));
        Assert.False(json.Enabled);
        editor.Defaults.Enabled = true;
        Assert.True(json.Enabled);
        Assert.False(dialog.IsDirty);
    }

    [Fact]
    public void EarlierBreadcrumbOverridesDoNotAffectDocumentStructure()
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        json["extras"] = new JObject
        {
            ["structure.Outline.Json"] = false,
            ["structure.Breadcrumbs"] = false,
            ["structure.Breadcrumbs.Json"] = true,
            ["structure.Breadcrumbs.Markdown"] = false
        };

        var settings = ConfigurationJsonSerializer.DeserializePortable(json.ToString());
        Assert.False(settings.HasUnknownSettings);
        Assert.False(settings.IsStructureEnabled(OutlineFormat.Json));
        Assert.True(settings.IsStructureEnabled(OutlineFormat.Markdown));
        Assert.Null(settings.StructureOverride(OutlineFormat.Markdown));
        Assert.True(settings.EnableStructure(OutlineFormat.Json).IsStructureEnabled(OutlineFormat.Json));
    }

    [Fact]
    public void ChangingAndRestoringChoicesPreservesUnrelatedPortableData()
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        json["extras"] = new JObject { ["future"] = new JArray(1, false), ["structure.Outline.Future"] = true };
        var original = ConfigurationJsonSerializer.DeserializePortable(json.ToString());
        var customized = original.WithStructureEnabled(null, false).WithStructureEnabled(OutlineFormat.CSharp, true);
        var synced = RoamingDocument.Read(new RoamingDocument(customized).Write(null)).Settings;
        Assert.True(synced.HasUnknownSettings);
        Assert.True(synced.IsStructureEnabled(OutlineFormat.CSharp));
        Assert.False(synced.IsStructureEnabled(OutlineFormat.Json));
        var restored = synced.WithStructureEnabled(null, true).WithStructureEnabled(OutlineFormat.CSharp, null);
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(original), ConfigurationJsonSerializer.SerializePortable(restored));
    }
}
