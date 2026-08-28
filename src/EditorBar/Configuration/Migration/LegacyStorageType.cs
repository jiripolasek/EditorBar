// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Migration;

// Toolkit registry values use Int32 for booleans, enums and ARGB.
// The shared settings API also returns typed booleans/colors and explicit nulls.
internal enum LegacyStorageType
{
    Int32,
    Int64,
    String,
    Binary,
    MultiString,
    Boolean,
    Color,
    Null,
}
