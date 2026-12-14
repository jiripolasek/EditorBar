// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Migration;

// Persisted by previous releases. Keep these independent of type and property names.
internal static class LegacySettingsKeys
{
    internal const string LocalCollectionPath = "JPSoftworks.EditorBar.Options.GeneralPage";
    internal const string ProfileCollectionPath = "JPSoftworks.EditorBar.Options.GeneralOptionPageSettings";
    internal const string Enabled = "Enabled";
    internal const string EnabledPath = LocalCollectionPath + @"\" + Enabled;
}
