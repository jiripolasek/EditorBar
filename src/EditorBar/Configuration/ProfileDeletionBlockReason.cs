// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Explains why a profile cannot be removed without changing another configuration contract first.
/// </summary>
internal enum ProfileDeletionBlockReason
{
    None,
    NoSelection,
    LastRemainingProfile,
    DefaultProfile,
    BuiltInProfile,
    ReferencedByMatchingRule,
}
