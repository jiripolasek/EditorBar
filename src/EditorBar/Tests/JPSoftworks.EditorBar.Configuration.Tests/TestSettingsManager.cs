// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.VisualStudio.Settings;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal sealed class TestSettingsManager : ISettingsManager
{
    private readonly Subset _portable = new();
    private readonly Subset _enabled = new();
    private readonly ConcurrentDictionary<string, string> _local = new();

    internal bool Subscribed => this._portable.Subscribed || this._enabled.Subscribed;

    internal TestSettingsManager? Peer { get; set; }

    internal bool FailWrites { get; set; }

    internal bool? Enabled { get; set; }

    internal string? Payload { get; set; }

    internal string? Baseline { get; set; }

    internal ConcurrentQueue<(string Key, string Value, bool Local)> Writes { get; } = new();

    internal IEnumerable<string> Uploads => this.Writes.Where(item => !item.Local).Select(item => item.Value);

    internal Task DeliverAsync(string value)
    {
        this.Payload = value;
        return this._portable.NotifyAsync(RoamingSettings.PortableKey);
    }

    internal Task ChangeEnabledAsync(bool enabled)
    {
        this.Enabled = enabled;
        return this._enabled.NotifyAsync(RoamingSettings.EnabledKey);
    }

    public async Task SetValueAsync(string name, object value, bool isMachineLocal)
    {
        if (this.FailWrites)
        {
            throw new IOException();
        }

        var text = (string)value;
        this.Writes.Enqueue((name, text, isMachineLocal));
        if (isMachineLocal)
        {
            Assert.NotEqual(RoamingSettings.PortableKey, name);
            if (name == RoamingSettings.BaselineKey)
            {
                this.Baseline = text;
            }
            else
            {
                this._local[name] = text;
            }

            return;
        }

        Assert.Equal(RoamingSettings.PortableKey, name);
        await this.DeliverAsync(text);
        if (this.Peer != null)
        {
            await this.Peer.DeliverAsync(text);
        }
    }

    public GetValueResult TryGetValue<T>(string name, out T value)
    {
        object? result = name switch
        {
            RoamingSettings.EnabledKey => this.Enabled,
            RoamingSettings.PortableKey => this.Payload,
            RoamingSettings.BaselineKey => this.Baseline,
            _ => this._local.GetValueOrDefault(name),
        };

        value = result == null ? default! : (T)result;
        return result == null ? GetValueResult.Missing : GetValueResult.Success;
    }

    public ISettingsSubset GetSubset(string namePattern) => namePattern switch
    {
        RoamingSettings.PortableKey => this._portable,
        RoamingSettings.EnabledKey => this._enabled,
        _ => throw new InvalidOperationException(namePattern),
    };

    public string[] NamesStartingWith(string prefix) => throw new NotSupportedException();

    public T GetValueOrDefault<T>(string name, T defaultValue = default!) => throw new NotSupportedException();

    public ISettingsList GetOrCreateList(string name, bool isMachineLocal) => throw new NotSupportedException();

    public void SetSharedStore(IAsyncStringStorage store) => throw new NotSupportedException();

    public void SetOnlineStore(IAsyncStringStorage store) => throw new NotSupportedException();

    private sealed class Subset : ISettingsSubset
    {
        public event PropertyChangedAsyncEventHandler? SettingChangedAsync;

        internal bool Subscribed => this.SettingChangedAsync != null;

        internal Task NotifyAsync(string key) =>
            this.SettingChangedAsync?.Invoke(this, new PropertyChangedEventArgs(key)) ?? Task.CompletedTask;
    }
}
