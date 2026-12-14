// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class ConfigurationValidationException : InvalidOperationException
{
    internal ConfigurationValidationException(ImmutableArray<ConfigurationValidationError> errors)
        : base("Correct the configuration errors before applying options.")
    {
        this.Errors = errors;
    }

    internal ImmutableArray<ConfigurationValidationError> Errors { get; }
}
