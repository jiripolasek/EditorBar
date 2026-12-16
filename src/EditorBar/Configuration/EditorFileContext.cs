// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Document identity captured when opening settings. Never persisted.</summary>
internal sealed record EditorFileContext(string? FileName, string EditorType, Func<string, bool> IsOfType)
{
    internal string? Extension => ProfileResolver.GetExtension(this.FileName);
}
