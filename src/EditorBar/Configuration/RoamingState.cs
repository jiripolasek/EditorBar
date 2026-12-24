// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal enum RoamingState
{
    Checking,
    Disabled,
    LocalOnly,
    Waiting,
    Unpublished,
    Current,
    Conflict,
    UpdateRequired,
    Invalid,
    Unavailable,
}
