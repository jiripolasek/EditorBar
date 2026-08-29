// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Chooses the text rendered by a present File label element. Absence or disabled state represents hidden.
/// </summary>
internal enum FileLabelDisplay
{
    FileName,
    RelativePathInProject,
    RelativePathInSolution,
    AbsolutePath,
}
