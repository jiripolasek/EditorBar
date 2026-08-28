// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class ConfigurationChangedEventArgs : EventArgs
{
    internal ConfigurationChangedEventArgs(ConfigurationSnapshot? previous, ConfigurationSnapshot current)
    {
        this.Previous = previous;
        this.Current = current;
    }

    internal ConfigurationSnapshot? Previous { get; }

    internal ConfigurationSnapshot Current { get; }
}
