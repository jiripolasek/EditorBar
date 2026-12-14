// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class AdvancedOptionsSectionEditorTests
{
    [Fact]
    public async Task DebugModeEditsOnlyTheMachineDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        var before = coordinator.Draft;

        editor.DebugMode = !editor.DebugMode;

        Assert.Same(before.Portable, coordinator.Draft.Portable);
        Assert.Equal(!before.Machine.DebugMode, coordinator.Draft.Machine.DebugMode);
        Assert.Equal(before.Machine.ExternalEditorCommand, coordinator.Draft.Machine.ExternalEditorCommand);
        Assert.Equal(before.Machine.TerminalProfile, coordinator.Draft.Machine.TerminalProfile);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task PortableExportUsesTheCurrentUnsavedDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var general = new GeneralOptionsSectionEditor(coordinator);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        general.Enabled = false;

        var exported = editor.ExportPortable();
        var restored = ConfigurationJsonSerializer.DeserializePortable(exported);

        Assert.False(restored.General.Enabled);
        Assert.Equal(
            ConfigurationJsonSerializer.SerializePortable(coordinator.Draft.Portable),
            ConfigurationJsonSerializer.SerializePortable(restored));
        Assert.DoesNotContain("debugMode", exported, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("externalEditorCommand", exported, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task PortableImportReplacesOnlyThePortableDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var integrations = new IntegrationsOptionsSectionEditor(coordinator);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        integrations.ExternalEditorCommand = "machine-only.exe";
        var machine = coordinator.Draft.Machine;
        var imported = ConfigurationDefaults.CreatePortable() with
        {
            General = ConfigurationDefaults.CreatePortable().General with { Enabled = false, DisplayInBlame = true },
        };

        Assert.True(editor.ImportPortable(ConfigurationJsonSerializer.SerializePortable(imported), () => throw new InvalidOperationException()));

        Assert.Equal(
            ConfigurationJsonSerializer.SerializePortable(imported),
            ConfigurationJsonSerializer.SerializePortable(coordinator.Draft.Portable));
        Assert.Same(machine, coordinator.Draft.Machine);
        Assert.Equal("machine-only.exe", coordinator.Draft.Machine.ExternalEditorCommand);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ReplacingUnsavedPortableEditsRequiresExplicitApprovalAfterValidation()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        coordinator.ProfilesEditor.RenameSelectedProfile("Unsaved");
        var draft = coordinator.Draft;
        var contents = ConfigurationJsonSerializer.SerializePortable(ServiceTestContext.RenameProfile(draft.Portable, "Imported"));

        Assert.Throws<InvalidDataException>(() => editor.ImportPortable("{}", () => throw new InvalidOperationException()));
        Assert.False(editor.ImportPortable(contents));
        Assert.False(editor.ImportPortable(contents, () => false));
        Assert.Same(draft, coordinator.Draft);
        Assert.True(coordinator.IsPortableDirty);
        Assert.True(editor.ImportPortable(contents, () => true));
        Assert.Equal("Imported", coordinator.Draft.Portable.Profiles[0].Name);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task InvalidPortableImportLeavesTheDraftUntouched()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        var before = coordinator.Draft;

        Assert.Throws<InvalidDataException>(() => editor.ImportPortable("{\"schemaVersion\":999}"));

        Assert.Same(before, coordinator.Draft);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpDebugAssignmentDoesNotInvalidateTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new AdvancedOptionsSectionEditor(coordinator);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.DebugMode = editor.DebugMode;

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }
}
