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
    internal UnavailableLayoutElementSettings(JObject value)
    {
        this.Value = (JObject)(value ?? throw new ArgumentNullException(nameof(value))).DeepClone();
    }

    internal JObject Value { get; }
}
