// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class ConfigurationConflictException : InvalidOperationException
{
    internal ConfigurationConflictException(ConfigurationScope scope)
        : base("This configuration document changed after editing began. Reload the draft before applying it.")
    {
        this.Scope = scope;
    }

    internal ConfigurationScope Scope { get; }
}
