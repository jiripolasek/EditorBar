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
    public void AllSupportedFormatsHaveOnePickerEntryAndSqlDialectsShareAChoice()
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
        var editor = new GeneralOptionsSectionEditor(dialog);
        editor.SetStructureChoice(Breadcrumbs, null, false);
        editor.SetStructureChoice(Outline, OutlineFormat.Json, false);
        Assert.True(dialog.IsDirty);
        Assert.Empty(context.Store.Writes);
        dialog.Cancel();
        Assert.Null(dialog.Draft.Portable.Extras);

        editor.SetStructureChoice(Outline, OutlineFormat.Json, false);
        editor.SetStructureChoice(Outline, OutlineFormat.Json, null);
        Assert.False(dialog.IsDirty);
        editor.SetStructureChoice(Breadcrumbs, null, false);
        editor.SetStructureChoice(Breadcrumbs, OutlineFormat.Xml, true);
        editor.SetStructureChoice(Outline, OutlineFormat.Json, false);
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
