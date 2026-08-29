// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class IntegrationsOptionsSectionEditorTests
{
    [Fact]
    public async Task IntegrationFieldsEditOnlyTheMachineDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new IntegrationsOptionsSectionEditor(coordinator);
        var before = coordinator.Draft;

        editor.ExternalEditorCommand = @"C:\Tools\editor.exe";
        editor.ExternalEditorCommandArguments = "--open $(FilePath)";
        editor.TerminalProfile = TerminalProfile.Custom;
        editor.TerminalCommand = @"C:\Tools\terminal.exe";
        editor.TerminalCommandArguments = "--cwd $(WorkingDirectory)";

        var after = coordinator.Draft;
        Assert.Same(before.Portable, after.Portable);
        Assert.Equal(@"C:\Tools\editor.exe", after.Machine.ExternalEditorCommand);
        Assert.Equal("--open $(FilePath)", after.Machine.ExternalEditorCommandArguments);
        Assert.Equal(TerminalProfile.Custom, after.Machine.TerminalProfile);
        Assert.Equal(@"C:\Tools\terminal.exe", after.Machine.TerminalCommand);
        Assert.Equal("--cwd $(WorkingDirectory)", after.Machine.TerminalCommandArguments);
        Assert.Equal(before.Machine.DebugMode, after.Machine.DebugMode);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task SwitchingTerminalPresetsRetainsCustomCommandAndArguments()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new IntegrationsOptionsSectionEditor(coordinator);
        editor.TerminalProfile = TerminalProfile.Custom;
        editor.TerminalCommand = "my-terminal.exe";
        editor.TerminalCommandArguments = "--here $(WorkingDirectory)";

        editor.TerminalProfile = TerminalProfile.PowerShell;

        Assert.Equal(TerminalProfile.PowerShell, editor.TerminalProfile);
        Assert.Equal("my-terminal.exe", editor.TerminalCommand);
        Assert.Equal("--here $(WorkingDirectory)", editor.TerminalCommandArguments);

        editor.TerminalProfile = TerminalProfile.Custom;

        Assert.Equal("my-terminal.exe", editor.TerminalCommand);
        Assert.Equal("--here $(WorkingDirectory)", editor.TerminalCommandArguments);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpIntegrationAssignmentsDoNotInvalidateTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new IntegrationsOptionsSectionEditor(coordinator);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.ExternalEditorCommand = editor.ExternalEditorCommand;
        editor.ExternalEditorCommandArguments = editor.ExternalEditorCommandArguments;
        editor.TerminalProfile = editor.TerminalProfile;
        editor.TerminalCommand = editor.TerminalCommand;
        editor.TerminalCommandArguments = editor.TerminalCommandArguments;

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task IntegrationEditsTransformTheLatestSharedMachineDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var integrations = new IntegrationsOptionsSectionEditor(coordinator);
        var advanced = new AdvancedOptionsSectionEditor(coordinator);

        advanced.DebugMode = true;
        integrations.ExternalEditorCommand = "code.exe";

        Assert.True(coordinator.Draft.Machine.DebugMode);
        Assert.Equal("code.exe", coordinator.Draft.Machine.ExternalEditorCommand);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public void TerminalPresetCatalogMatchesTheLauncherContract()
    {
        Assert.Equal(
            [
                TerminalProfile.WindowsTerminal,
                TerminalProfile.CommandPrompt,
                TerminalProfile.WindowsPowerShell,
                TerminalProfile.PowerShell,
                TerminalProfile.DeveloperPowerShell,
                TerminalProfile.Custom,
            ],
            TerminalPresetCatalog.Supported.Select(preset => preset.Profile));
        Assert.Equal("wt.exe", TerminalPresetCatalog.Get(TerminalProfile.WindowsTerminal).Command);
        Assert.Equal("-d \"$(WorkingDirectory)\"", TerminalPresetCatalog.Get(TerminalProfile.WindowsTerminal).Arguments);
        Assert.Equal("pwsh.exe", TerminalPresetCatalog.Get(TerminalProfile.PowerShell).Command);
        Assert.True(TerminalPresetCatalog.Get(TerminalProfile.Custom).IsCustom);
        Assert.Equal(
            TerminalProfile.WindowsTerminal,
            TerminalPresetCatalog.NormalizeSupportedProfile(TerminalProfile.VisualStudioIntegratedTerminal));
        Assert.Null(TerminalPresetCatalog.Find((TerminalProfile)999));
    }
}
