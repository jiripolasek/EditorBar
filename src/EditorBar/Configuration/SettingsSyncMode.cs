// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Automatic waits for an edit before uploading existing preferences.</summary>
internal enum SettingsSyncMode
{
    Automatic,
    Enabled,
    Disabled,
}
