// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// A routable validation error. Paths contain property names and array indexes, never user-supplied IDs or values.
/// </summary>
internal sealed record ConfigurationValidationError(ConfigurationScope Scope, string Path, string Message);
