// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

// Compiled inside a clean copy of the tagged release by Test-RoamingCompatibility.ps1.
public sealed class ReleasedRoamingTests
{
    [Fact]
    public async Task RecordPublishedSettings()
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var manager = new TestSettingsManager { Enabled = true };
        using var sync = new RoamingSettings(device, manager);
        await sync.RefreshAsync();
        Assert.Empty(manager.Uploads);

        await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(
            p with { General = p.General with { Enabled = false } }, "Shared"));
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var first = Assert.Single(manager.Uploads);
        var baseline = manager.Baseline;
        Write("local.json", ConfigurationJsonSerializer.SerializePortable(device.Current.Configuration.Portable));
        Write("published.json", first);

        await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(p, "Edited on old PC"));
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal(2, manager.Uploads.Count());
        Assert.Equal(baseline, (string?)JObject.Parse(manager.Payload!)["previous"]![0]);
        Write("edited.json", manager.Payload!);
    }

    [Fact]
    public async Task CheckCurrentReply()
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var manager = new TestSettingsManager { Enabled = true, Payload = File.ReadAllText(Exchange("published.json")) };
        using var sync = new RoamingSettings(device, manager);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var reply = File.ReadAllText(Exchange("reply.json"));
        await manager.DeliverAsync(reply);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on new PC", device.Current.Configuration.Portable.Profiles[0].Name);
        Assert.True(device.Current.Configuration.Portable.General.Enabled);
        Assert.Empty(manager.Uploads);

        var baseline = manager.Baseline;
        await device.UpdatePortableAsync(p => p with { General = p.General with { DisplayInBlame = true } });
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var returned = Assert.Single(manager.Uploads);
        Assert.Equal(baseline, (string?)JObject.Parse(returned)["previous"]![0]);
        Write("returned.json", returned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckCurrentReplyWithNewSettings(bool editWhilePaused)
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var manager = new TestSettingsManager { Enabled = true, Payload = File.ReadAllText(Exchange("published.json")) };
        using var sync = new RoamingSettings(device, manager);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var baseline = manager.Baseline;
        var extended = File.ReadAllText(Exchange("extended.json"));
        await manager.DeliverAsync(extended);
        await sync.RefreshAsync();

        var paused = (int)JObject.Parse(extended)["schemaVersion"]! > ConfigurationSchema.Portable;
        if (paused)
        {
            Assert.Equal(RoamingState.Invalid, sync.Status.State);
            Assert.Equal("Shared", device.Current.Configuration.Portable.Profiles[0].Name);
            if (editWhilePaused)
            {
                await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(p, "Offline"));
                await sync.RefreshAsync();
                Assert.Equal(RoamingState.Invalid, sync.Status.State);
                Assert.Equal("Offline", device.Current.Configuration.Portable.Profiles[0].Name);
            }

            Assert.Equal(baseline, manager.Baseline);
        }
        else
        {
            Assert.Equal(RoamingState.Current, sync.Status.State);
        }

        Assert.Empty(manager.Uploads);
        Assert.Equal(extended, manager.Payload);

        var resumed = File.ReadAllText(Exchange("resumed.json"));
        await manager.DeliverAsync(resumed);
        await sync.RefreshAsync();
        var conflict = paused && editWhilePaused;
        Assert.Equal(conflict ? RoamingState.Conflict : RoamingState.Current, sync.Status.State);
        Assert.Equal(conflict ? "Offline" : "Compatible again", device.Current.Configuration.Portable.Profiles[0].Name);
        Assert.Empty(manager.Uploads);
        Assert.Equal(resumed, manager.Payload);
    }

    private static void Write(string name, string json) => File.WriteAllText(Exchange(name), json + Environment.NewLine);

    private static string Exchange(string name) =>
        Path.Combine(Environment.GetEnvironmentVariable("EDITORBAR_ROAMING_TEST_DIR")!, name);
}
