// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reflection;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class GeneralOptionsSectionEditorTests
{
    [Fact]
    public void EditorBooleanPropertiesCoverTheCompleteGeneralSchema()
    {
        var schemaProperties = typeof(GeneralConfiguration)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(static property => property.PropertyType == typeof(bool))
            .Select(static property => property.Name)
            .Order(StringComparer.Ordinal);
        var editorProperties = typeof(GeneralOptionsSectionEditor)
            .GetProperties(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(static property => property.PropertyType == typeof(bool))
            .Select(static property => property.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(schemaProperties, editorProperties);
    }

    [Fact]
    public async Task EditsOnlyPortableGeneralInTheSharedDraftWithoutSaving()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new GeneralOptionsSectionEditor(coordinator);
        var before = coordinator.Draft;

        editor.Enabled = !editor.Enabled;
        editor.DisplayInDiffViews = !editor.DisplayInDiffViews;
        editor.DisplayInAuxiliaryDocuments = !editor.DisplayInAuxiliaryDocuments;
        editor.DisplayInNonEditableDocuments = !editor.DisplayInNonEditableDocuments;
        editor.DisplayInBlame = !editor.DisplayInBlame;
        editor.DisplayInTempFiles = !editor.DisplayInTempFiles;

        var after = coordinator.Draft;
        Assert.Equal(!before.Portable.General.Enabled, after.Portable.General.Enabled);
        Assert.Equal(!before.Portable.General.DisplayInDiffViews, after.Portable.General.DisplayInDiffViews);
        Assert.Equal(!before.Portable.General.DisplayInAuxiliaryDocuments, after.Portable.General.DisplayInAuxiliaryDocuments);
        Assert.Equal(!before.Portable.General.DisplayInNonEditableDocuments, after.Portable.General.DisplayInNonEditableDocuments);
        Assert.Equal(!before.Portable.General.DisplayInBlame, after.Portable.General.DisplayInBlame);
        Assert.Equal(!before.Portable.General.DisplayInTempFiles, after.Portable.General.DisplayInTempFiles);
        Assert.Equal(before.Portable.DefaultProfileId, after.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Profiles, after.Portable.Profiles);
        Assert.Equal(before.Portable.Rules, after.Portable.Rules);
        Assert.Same(before.Machine, after.Machine);
        Assert.True(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RevertingEveryGeneralValueClearsDirtyState()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new GeneralOptionsSectionEditor(coordinator);
        var original = coordinator.Draft.Portable.General;

        editor.Enabled = !original.Enabled;
        editor.DisplayInDiffViews = !original.DisplayInDiffViews;
        editor.DisplayInAuxiliaryDocuments = !original.DisplayInAuxiliaryDocuments;
        editor.DisplayInNonEditableDocuments = !original.DisplayInNonEditableDocuments;
        editor.DisplayInBlame = !original.DisplayInBlame;
        editor.DisplayInTempFiles = !original.DisplayInTempFiles;
        Assert.True(coordinator.IsDirty);

        editor.Enabled = original.Enabled;
        editor.DisplayInDiffViews = original.DisplayInDiffViews;
        editor.DisplayInAuxiliaryDocuments = original.DisplayInAuxiliaryDocuments;
        editor.DisplayInNonEditableDocuments = original.DisplayInNonEditableDocuments;
        editor.DisplayInBlame = original.DisplayInBlame;
        editor.DisplayInTempFiles = original.DisplayInTempFiles;

        Assert.Equal(original, coordinator.Draft.Portable.General);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpAssignmentsDoNotInvalidateTheSharedSession()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new GeneralOptionsSectionEditor(coordinator);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.Enabled = editor.Enabled;
        editor.DisplayInDiffViews = editor.DisplayInDiffViews;
        editor.DisplayInAuxiliaryDocuments = editor.DisplayInAuxiliaryDocuments;
        editor.DisplayInNonEditableDocuments = editor.DisplayInNonEditableDocuments;
        editor.DisplayInBlame = editor.DisplayInBlame;
        editor.DisplayInTempFiles = editor.DisplayInTempFiles;

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
    }

    [Fact]
    public async Task ReadsAlwaysReflectTheLatestSharedDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new GeneralOptionsSectionEditor(coordinator);
        var expected = coordinator.Draft.Portable.General with
        {
            Enabled = false,
            DisplayInDiffViews = true,
            DisplayInAuxiliaryDocuments = true,
            DisplayInNonEditableDocuments = true,
            DisplayInBlame = true,
            DisplayInTempFiles = true,
        };

        coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with { General = expected },
        });

        Assert.Equal(expected.Enabled, editor.Enabled);
        Assert.Equal(expected.DisplayInDiffViews, editor.DisplayInDiffViews);
        Assert.Equal(expected.DisplayInAuxiliaryDocuments, editor.DisplayInAuxiliaryDocuments);
        Assert.Equal(expected.DisplayInNonEditableDocuments, editor.DisplayInNonEditableDocuments);
        Assert.Equal(expected.DisplayInBlame, editor.DisplayInBlame);
        Assert.Equal(expected.DisplayInTempFiles, editor.DisplayInTempFiles);
    }
}
