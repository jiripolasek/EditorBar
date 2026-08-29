// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Concurrent;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class OptionsPreviewConfigurationFactoryTests
{
    [Fact]
    public async Task PreviewStartsFromCurrentDefaults()
    {
        var reports = new ConcurrentQueue<Exception>();

        var service = await OptionsPreviewConfigurationFactory.CreateAsync(reports.Enqueue);

        Assert.Equal(
            Persistence.ConfigurationJsonSerializer.SerializePortable(ConfigurationDefaults.CreatePortable()),
            Persistence.ConfigurationJsonSerializer.SerializePortable(service.Current.Configuration.Portable));
        Assert.Equal(
            Persistence.ConfigurationJsonSerializer.SerializeMachine(ConfigurationDefaults.CreateMachine()),
            Persistence.ConfigurationJsonSerializer.SerializeMachine(service.Current.Configuration.Machine));
        Assert.True(service.Current.Configuration.State.WelcomeCompleted);
        Assert.Empty(reports);
    }

    [Fact]
    public async Task AppliedPreviewChangesDoNotEscapeItsService()
    {
        var first = await OptionsPreviewConfigurationFactory.CreateAsync(static _ => { });
        using (var coordinator = new OptionsDialogCoordinator(first, static _ => { }))
        {
            coordinator.UpdateDraft(draft => draft with
            {
                Portable = draft.Portable with
                {
                    General = draft.Portable.General with { Enabled = false },
                },
            });

            await coordinator.ApplyAsync();
        }

        var second = await OptionsPreviewConfigurationFactory.CreateAsync(static _ => { });

        Assert.False(first.Current.Configuration.Portable.General.Enabled);
        Assert.True(second.Current.Configuration.Portable.General.Enabled);
    }
}
