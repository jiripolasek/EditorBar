// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record FileLabelConfiguration(
    FileLabel Style,
    bool ShowPathRelativeToSolutionRoot,
    FileAction Action,
    FileAction AlternateAction);
