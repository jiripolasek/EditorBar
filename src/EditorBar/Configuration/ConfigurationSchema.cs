// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Versions of the new documents, independent of the legacy schema and VSIX release.
/// </summary>
internal static class ConfigurationSchema
{
    internal const int Portable = 13;
    internal const int Machine = 2;
    internal const int ApplicationState = 2;
}
