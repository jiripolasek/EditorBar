// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Preserves the settings object of an element type unavailable to this version.
/// </summary>
internal sealed record UnavailableLayoutElementSettings : LayoutElementSettings
{
    private readonly JObject _value;

    internal UnavailableLayoutElementSettings(JObject value)
    {
        this._value = (JObject)(value ?? throw new ArgumentNullException(nameof(value))).DeepClone();
    }

    internal JObject Value => (JObject)this._value.DeepClone();

    internal void WriteTo(Newtonsoft.Json.JsonWriter writer) => this._value.WriteTo(writer);
}
