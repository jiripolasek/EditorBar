// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record PortableConfiguration(
    int SchemaVersion,
    GeneralConfiguration General,
    string DefaultProfileId,
    ImmutableArray<EditorBarProfile> Profiles,
    ImmutableArray<ProfileRule> Rules);
