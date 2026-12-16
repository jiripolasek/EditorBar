// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record RoamingStatus(RoamingState State, string? LocalHash = null, string? SharedHash = null);
