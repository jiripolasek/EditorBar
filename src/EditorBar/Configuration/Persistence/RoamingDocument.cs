// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>One portable document with a short history of content hashes for detecting offline edits.</summary>
internal sealed class RoamingDocument
{
    private const int FirstRoamingSchema = 6;
    private const int HistoryLimit = 32;
    private const int MaxBytes = 512 * 1024;
    private readonly string[] _previous;

    internal RoamingDocument(PortableConfiguration settings)
        : this(settings, [], null)
    {
    }

    private RoamingDocument(PortableConfiguration settings, string[] previous, string? sourceHash)
    {
        this.Settings = settings;
        this._previous = previous;
        this.Hash = ConfigurationContentHash.Compute(SerializePreferences(settings));
        this.SourceHash = sourceHash ?? this.Hash;
    }

    internal PortableConfiguration Settings { get; }

    internal string Hash { get; }

    // History refers to what the sender wrote, before this version upgraded it.
    internal string SourceHash { get; }

    internal bool Follows(string hash) => this._previous.Contains(hash);

    internal static string? PreUpgradeHash(JObject source)
    {
        var version = StrictJson.Int32(source["schemaVersion"]);
        if (version < FirstRoamingSchema || version >= ConfigurationSchema.Portable || source["general"] is not JObject general)
        {
            return null;
        }

        // Reproduce the released Windows writer without changing the document being validated.
        if (general["enabled"]?.Type == JTokenType.Boolean && !(bool)general["enabled"]!)
        {
            source = (JObject)source.DeepClone();
            source["general"]!["enabled"] = true;
        }

        using var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\r\n" };
        using (var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented })
        {
            source.WriteTo(writer);
        }

        return ConfigurationContentHash.Compute(text.ToString());
    }

    internal static RoamingDocument Read(string payload) =>
        ReadIfSupported(payload, out _) ?? throw new InvalidDataException("A newer version of Editor Bar is required.");

    internal static RoamingDocument? ReadIfSupported(string payload, out int schemaVersion)
    {
        CheckSize(payload);
        var document = StrictJson.Parse(payload);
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

        // Validate the shared envelope before classifying a newer settings format.
        schemaVersion = StrictJson.Int32(document["schemaVersion"]);
        if (schemaVersion > ConfigurationSchema.Portable)
        {
            return null;
        }

        StrictJson.PreserveFractionalNumbers(document, payload);
        document.Remove("previous");
        general.AddFirst(new JProperty("enabled", true));
        var settings = ConfigurationJsonSerializer.ReadPortable(document.ToString(Formatting.None), out var sourceHash);
        return new RoamingDocument(settings, previous, sourceHash);
    }

    internal string Write(RoamingDocument? previous)
    {
        var history = previous == null
            ? Array.Empty<string>()
            : new[] { previous.SourceHash }.Concat(previous._previous).Distinct().Take(HistoryLimit).ToArray();
        var json = SerializePreferences(this.Settings);
        var document = StrictJson.Parse(json);
        StrictJson.PreserveFractionalNumbers(document, json);
        ((JObject)document["general"]!).Remove("enabled");
        document.Add("previous", new JArray(history));
        var payload = document.ToString(Formatting.None);
        CheckSize(payload);
        return payload;
    }

    private static string SerializePreferences(PortableConfiguration settings) =>
        ConfigurationJsonSerializer.SerializePortable(settings with { General = settings.General with { Enabled = true } });

    private static void CheckSize(string payload)
    {
        // Leave space for Visual Studio's serialization of the string value.
        if (Encoding.UTF8.GetByteCount(payload) > MaxBytes)
        {
            throw new InvalidDataException("The portable settings exceed the roaming size limit.");
        }
    }
}
