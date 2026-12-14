// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class PortableConfigurationTransferTests
{
    [Fact]
    public async Task ExportContainsOnlyThePortableDocument()
    {
        var context = await ServiceTestContext.CreateAsync();
        var transfer = new PortableConfigurationTransfer(context.Service);
        var json = transfer.Export();
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(context.Service.Current.Configuration.Portable), json);
        Assert.DoesNotContain("private", json);
        Assert.DoesNotContain("welcomeCompleted", json);
        Assert.DoesNotContain("ratingRequests", json);
        Assert.DoesNotContain("lastAcknowledgedReleaseVersion", json);
        Assert.DoesNotContain("legacyBackupHash", json);
        Assert.DoesNotContain(context.Service.Current.Revision, json);
    }

    [Fact]
    public async Task ImportPreservesLatestMachineAndLifecycleState()
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var transfer = new PortableConfigurationTransfer(context.Service);
        var imported = ServiceTestContext.RenameProfile(baseline.Configuration.Portable, "Imported");
        await context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 999, LastAcknowledgedReleaseVersion = "5.0" });
        var latest = await context.Service.UpdateMachineAsync(machine => machine with { ExternalEditorCommand = "local only" });
        var saved = await transfer.ImportAsync(ConfigurationJsonSerializer.SerializePortable(imported), baseline);
        Assert.Equal(latest.Configuration.Machine, saved.Configuration.Machine);
        Assert.Equal(latest.Configuration.State, saved.Configuration.State);
        Assert.Equal("Imported", saved.Configuration.Portable.Profiles[0].Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LegacyImportReadsPortableAliasesAndLeavesLocalSettingsAlone(bool includesSearchResultView)
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var transfer = new PortableConfigurationTransfer(context.Service);
        var saved = await transfer.ImportLegacyAsync(name => name switch
        {
            "BarPosition" => "Bottom",
            "DisplayStyle" => "Compact",
            "DarkSolutionBackground" => "Control",
            "Enabled" => "False",
            "MemberTreeSearchResultViewDefault" => includesSearchResultView ? "List" : null,
            "DebugMode" or "ExternalEditorCommand" or "RatingRequests" => throw new InvalidOperationException(name),
            _ => LegacyDefault(name),
        }, baseline);

        Assert.Equal(baseline.Configuration.Machine, saved.Configuration.Machine);
        Assert.Equal(baseline.Configuration.State, saved.Configuration.State);
        Assert.False(saved.Configuration.Portable.General.Enabled);
        var profile = Assert.Single(saved.Configuration.Portable.Profiles);
        Assert.Equal(System.Drawing.SystemColors.Control, profile.Appearance.DarkColors.SolutionBackground);
        Assert.False(profile.Layouts.Top[0].IsDisplayed);
        Assert.True(profile.Layouts.Bottom[0].IsDisplayed);
        Assert.Equal(DisplayStyle.Compact, profile.Layouts.Bottom[0].Density);
        var structure = LayoutElementTestData.Settings<StructureBreadcrumbElementSettings>(profile, BuiltInElementIds.StructureBreadcrumbs);
        Assert.Equal(includesSearchResultView ? MemberTreeSearchResultView.List : MemberTreeSearchResultView.Tree, structure.SearchResultViewDefault);
    }

    [Theory]
    [InlineData("DisplayStyle", "Compact", true)]
    [InlineData("Enabled", null, false)]
    [InlineData("LightStructureBreadcrumbForeground", null, false)]
    [InlineData("BarPosition", "invalid position", false)]
    [InlineData("FileAction", "OpenContainingFolder, OpenInExternalEditor", false)]
    public async Task APartialOrInvalidLegacyExportCannotReplaceLayouts(string field, string? value, bool onlyOne)
    {
        var context = await ServiceTestContext.CreateAsync(false);
        var original = await context.Service.UpdatePortableAsync(current => current with
        {
            Profiles = current.Profiles.Add(current.Profiles[0] with { Id = "cs", Name = "Source" }),
            Rules = [new ProfileRule("source", ProfileMatchKind.FileExtension, ".cs", "cs")],
        });
        context.Store.Writes.Clear();
        context.Bootstrap.Calls.Clear();
        var transfer = new PortableConfigurationTransfer(context.Service);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            transfer.ImportLegacyAsync(name => name == field ? value : onlyOne ? null : LegacyDefault(name), original));

        Assert.Same(original, context.Service.Current);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.False(context.Bootstrap.Enabled);
    }

    private static string LegacyDefault(string name)
    {
        var setting = LegacySettingsCatalog.Settings.Single(setting => setting.ProfileName == name);
        return (string)PersistenceTestData.ProfileValue(setting.DefaultValue!).Value;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid position")]
    public async Task EmptyOrMalformedLegacyImportsDoNotWrite(string? position)
    {
        var context = await ServiceTestContext.CreateAsync();
        var transfer = new PortableConfigurationTransfer(context.Service);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            transfer.ImportLegacyAsync(name => name == "BarPosition" ? position : null, context.Service.Current));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ImportCannotOverwritePortableEditsMadeAfterItsBaseline()
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var transfer = new PortableConfigurationTransfer(context.Service);
        var imported = ConfigurationJsonSerializer.SerializePortable(ServiceTestContext.RenameProfile(baseline.Configuration.Portable, "Remote"));
        var latest = await context.Service.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "Local"));
        context.Store.Writes.Clear();
        await Assert.ThrowsAsync<ConfigurationConflictException>(() => transfer.ImportAsync(imported, baseline));
        Assert.Equal(latest.Revision, context.Service.Current.Revision);
        Assert.Empty(context.Store.Writes);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{")]
    public async Task InvalidImportsDoNotWrite(string json)
    {
        var context = await ServiceTestContext.CreateAsync();
        var transfer = new PortableConfigurationTransfer(context.Service);
        await Assert.ThrowsAsync<InvalidDataException>(() => transfer.ImportAsync(json, context.Service.Current));
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
    }

    [Fact]
    public async Task ImportRejectsUnknownFieldsRatherThanDroppingThem()
    {
        var context = await ServiceTestContext.CreateAsync();
        var transfer = new PortableConfigurationTransfer(context.Service);
        var document = JObject.Parse(transfer.Export());
        document["futureFeature"] = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => transfer.ImportAsync(document.ToString(), context.Service.Current));
        Assert.Empty(context.Store.Writes);
    }
}
