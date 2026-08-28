// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Migration;

// The storage type, not the CLR type of the option. Boolean, enum and ARGB values use Int32.
internal enum LegacyStorageType
{
    Int32,
    Int64,
    String,
    Binary,
    MultiString,
}
