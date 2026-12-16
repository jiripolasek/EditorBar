// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>One portable document with a short history of content hashes for detecting offline edits.</summary>
internal sealed class RoamingDocument
{
    private const int HistoryLimit = 32;
    private const int MaxBytes = 512 * 1024;
    private readonly string[] _previous;

    internal RoamingDocument(PortableConfiguration settings)
        : this(settings, [])
    {
    }

    private RoamingDocument(PortableConfiguration settings, string[] previous)
    {
        this.Settings = settings;
        this._previous = previous;
        this.Hash = ConfigurationContentHash.Compute(SerializePreferences(settings));
    }

    internal PortableConfiguration Settings { get; }

    internal string Hash { get; }

    internal bool Follows(string hash) => this._previous.Contains(hash);

    internal static RoamingDocument Read(string payload)
    {
        CheckSize(payload);
        var document = Parse(payload);
        if (document["previous"] is not JArray history || history.Count > HistoryLimit ||
            document["general"] is not JObject general || general.ContainsKey("enabled"))
        {
            throw new InvalidDataException("Invalid roaming settings.");
        }

        var previous = history.Select(StrictJson.String).ToArray();
        foreach (var hash in previous)
        {
            ConfigurationJsonSerializer.ValidateHash(hash);
        }

        document.Remove("previous");
        general.Add("enabled", true);
        var settings = ConfigurationJsonSerializer.DeserializePortable(document.ToString(Formatting.None));
        return new RoamingDocument(settings, previous);
    }

    internal string Write(RoamingDocument? previous)
    {
        var document = Parse(SerializePreferences(this.Settings));
        ((JObject)document["general"]!).Remove("enabled");
        var history = previous == null
            ? Array.Empty<string>()
            : new[] { previous.Hash }.Concat(previous._previous).Distinct().Take(HistoryLimit).ToArray();
        document.Add("previous", new JArray(history));
        var payload = document.ToString(Formatting.None);
        CheckSize(payload);
        return payload;
    }

    private static string SerializePreferences(PortableConfiguration settings) =>
        ConfigurationJsonSerializer.SerializePortable(settings with { General = settings.General with { Enabled = true } });

    private static JObject Parse(string json)
    {
        var document = StrictJson.Parse(json);
        StrictJson.PreserveFractionalNumbers(document, json);
        return document;
    }

    private static void CheckSize(string payload)
    {
        // Leave space for Visual Studio's serialization of the string value.
        if (Encoding.UTF8.GetByteCount(payload) > MaxBytes)
        {
            throw new InvalidDataException("The portable settings exceed the roaming size limit.");
        }
    }
}
