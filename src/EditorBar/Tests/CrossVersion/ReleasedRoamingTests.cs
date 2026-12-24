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
        var baseline = manager.Baseline;
        await manager.DeliverAsync(reply);
        await sync.RefreshAsync();
        if ((int)JObject.Parse(reply)["schemaVersion"]! > ConfigurationSchema.Portable)
        {
            // The 5.0 reader predates the dedicated UpdateRequired state.
            var paused = ConfigurationSchema.Portable == 6 ? "Invalid" : "UpdateRequired";
            Assert.Equal(paused, sync.Status.State.ToString());
            Assert.Equal("Shared", device.Current.Configuration.Portable.Profiles[0].Name);
            Assert.Equal(baseline, manager.Baseline);
            Assert.Empty(manager.Uploads);

            await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(p, "Edited while paused"));
            await sync.RefreshAsync();
            Assert.Equal(paused, sync.Status.State.ToString());
            Assert.Equal("Edited while paused", device.Current.Configuration.Portable.Profiles[0].Name);
            Assert.Equal(baseline, manager.Baseline);
            Assert.Equal(reply, manager.Payload);
            Assert.Empty(manager.Uploads);
            Write("paused-local.json", ConfigurationJsonSerializer.SerializePortable(device.Current.Configuration.Portable));
            return;
        }

        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on new PC", device.Current.Configuration.Portable.Profiles[0].Name);
        var profiles = device.Current.Configuration.Portable.Profiles;
        Assert.Equal(2, profiles.Length);
        Assert.Equal(System.Drawing.Color.OrangeRed, profiles[0].Appearance.DarkColors.ProjectBackground);
        Assert.True(device.Current.Configuration.Portable.General.Enabled);
        Assert.Empty(manager.Uploads);

        baseline = manager.Baseline;
        await device.UpdatePortableAsync(p => p with { General = p.General with { DisplayInBlame = true } });
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var returned = Assert.Single(manager.Uploads);
        Assert.Equal(baseline, (string?)JObject.Parse(returned)["previous"]![0]);
        Write("returned.json", returned);
    }

    private static void Write(string name, string json) => File.WriteAllText(Exchange(name), json + Environment.NewLine);

    private static string Exchange(string name) =>
        Path.Combine(Environment.GetEnvironmentVariable("EDITORBAR_ROAMING_TEST_DIR")!, name);
}
