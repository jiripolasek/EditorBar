// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Newtonsoft.Json.Linq;
using Xunit;
using static JPSoftworks.EditorBar.Configuration.StructureFeature;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class StructurePreferencesTests
{
    [Fact]
    public void DefaultsApplyIndependentlyUntilALanguageOverridesThem()
    {
        var defaults = ConfigurationDefaults.CreatePortable();
        foreach (var language in Enum.GetValues<OutlineFormat>())
        {
            Assert.True(defaults.IsEnabled(Outline, language));
            Assert.True(defaults.IsEnabled(Breadcrumbs, language));
            Assert.Null(defaults.Choice(Outline, language));
            Assert.Null(defaults.Choice(Breadcrumbs, language));
        }

        var settings = defaults.WithChoice(Outline, OutlineFormat.CSharp, true)
            .WithChoice(Outline, null, false)
            .WithChoice(Breadcrumbs, OutlineFormat.Json, false);
        Assert.True(settings.IsEnabled(Outline, OutlineFormat.CSharp));
        Assert.False(settings.IsEnabled(Outline, OutlineFormat.Json));
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.Json));
        Assert.True(settings.IsEnabled(Breadcrumbs, OutlineFormat.Markdown));
        Assert.False(settings.IsEnabled(Outline, null));
        Assert.True(settings.IsEnabled(Breadcrumbs, null));

        settings = settings.WithChoice(Outline, OutlineFormat.CSharp, null);
        Assert.False(settings.IsEnabled(Outline, OutlineFormat.CSharp));
        Assert.Null(defaults.Extras);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuickEnableChangesOnlyTheActiveLanguageAndInheritsWhenPossible(bool enabledByDefault)
    {
        var before = ConfigurationDefaults.CreatePortable()
            .WithChoice(Outline, null, enabledByDefault)
            .WithChoice(Outline, OutlineFormat.Json, false)
            .WithChoice(Breadcrumbs, OutlineFormat.Json, false);

        var after = before.EnableOutline(OutlineFormat.Json);
        Assert.True(after.IsEnabled(Outline, OutlineFormat.Json));
        Assert.Equal(enabledByDefault ? (bool?)null : true, after.Choice(Outline, OutlineFormat.Json));
        Assert.Equal(enabledByDefault, after.IsEnabled(Outline, OutlineFormat.Markdown));
        Assert.False(after.IsEnabled(Breadcrumbs, OutlineFormat.Json));
        Assert.False(before.IsEnabled(Outline, OutlineFormat.Json));
        Assert.Same(after, after.EnableOutline(OutlineFormat.Json));
    }

    [Fact]
    public void AllSupportedFormatsHaveOneRowAndSqlDialectsShareAChoice()
    {
        var entries = StructurePreferences.Languages.Select(StructurePreferences.DisplayName).ToArray();
        Assert.All(Enum.GetValues<OutlineFormat>(), format => Assert.Single(entries, name => name == StructurePreferences.DisplayName(format)));
        var settings = ConfigurationDefaults.CreatePortable().WithChoice(Breadcrumbs, OutlineFormat.Sql, false);
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.TransactSql));
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.PostgreSql));
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.MySql));
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.Sqlite));
        Assert.True(settings.IsEnabled(Outline, OutlineFormat.Sql));
    }

    [Fact]
    public async Task ChangesStayInTheDraftUntilApplyAndRefreshOpenRows()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new LanguagesOptionsSectionEditor(dialog);
        var json = Assert.Single(editor.Languages, row => row.Matches("json", false));
        var xml = Assert.Single(editor.Languages, row => row.Matches("XAML", false));
        editor.Defaults.Breadcrumbs.Enabled = false;
        json.Outline.Enabled = false;
        Assert.True(dialog.IsDirty);
        Assert.Empty(context.Store.Writes);
        dialog.Cancel();
        Assert.Null(dialog.Draft.Portable.Extras);

        Assert.True(json.Outline.Enabled);
        Assert.True(json.Breadcrumbs.Enabled);
        json.Outline.Enabled = false;
        json.Outline.Reset();
        Assert.False(dialog.IsDirty);
        editor.Defaults.Breadcrumbs.Enabled = false;
        xml.Breadcrumbs.Enabled = true;
        json.Outline.Enabled = false;
        await dialog.ApplyAsync();
        Assert.True(Assert.Single(context.Changes).RequiresRowRefresh());

        var restarted = context.CreateService();
        await restarted.InitializeAsync();
        var settings = restarted.Current.Configuration.Portable;
        Assert.False(settings.HasUnknownSettings);
        Assert.False(settings.IsEnabled(Outline, OutlineFormat.Json));
        Assert.False(settings.IsEnabled(Breadcrumbs, OutlineFormat.Python));
        Assert.True(settings.IsEnabled(Breadcrumbs, OutlineFormat.Xml));
        Assert.True(settings.IsEnabled(Outline, OutlineFormat.Python));
    }

    [Fact]
    public async Task FilteringAndResettingOneCellKeepsOtherOverrides()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new LanguagesOptionsSectionEditor(dialog);
        var json = Assert.Single(editor.Languages, row => row.Matches("JsOnC", false));
        Assert.DoesNotContain(editor.Languages, row => row.Matches("", true));
        editor.Defaults.Outline.Enabled = false;
        Assert.False(json.Outline.Enabled);
        Assert.False(json.HasOverrides);

        json.Outline.Enabled = true;
        json.Breadcrumbs.Enabled = false;
        editor.Defaults.Outline.Enabled = true;
        Assert.True(json.Outline.IsOverride);
        Assert.Same(json, Assert.Single(editor.Languages, row => row.Matches("", true)));
        Assert.DoesNotContain(editor.Languages, row => row.Matches("C#", true));

        json.Outline.Reset();
        Assert.False(json.Outline.IsOverride);
        Assert.True(json.Outline.Enabled);
        Assert.False(json.Breadcrumbs.Enabled);
        Assert.True(json.Matches("json", true));
        json.Breadcrumbs.Reset();
        Assert.False(json.Matches("json", true));
        Assert.True(json.Breadcrumbs.Enabled);
        Assert.False(dialog.IsDirty);
    }

    [Fact]
    public void ChangingAndRestoringChoicesPreservesUnrelatedPortableData()
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()));
        json["extras"] = new JObject { ["future"] = new JArray(1, false), ["structure.Outline.Future"] = true };
        var original = ConfigurationJsonSerializer.DeserializePortable(json.ToString());
        var customized = original.WithChoice(Outline, null, false).WithChoice(Outline, OutlineFormat.CSharp, true);
        var synced = RoamingDocument.Read(new RoamingDocument(customized).Write(null)).Settings;
        Assert.True(synced.HasUnknownSettings);
        Assert.True(synced.IsEnabled(Outline, OutlineFormat.CSharp));
        Assert.False(synced.IsEnabled(Outline, OutlineFormat.Json));
        var restored = synced.WithChoice(Outline, null, true).WithChoice(Outline, OutlineFormat.CSharp, null);
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(original), ConfigurationJsonSerializer.SerializePortable(restored));
    }
}
