// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Global preferences. Enabled also needs a service-owned projection at the legacy autoload query path.
/// </summary>
internal sealed record GeneralConfiguration(
    bool Enabled,
    bool DisplayInDiffViews,
    bool DisplayInAuxiliaryDocuments,
    bool DisplayInNonEditableDocuments,
    bool DisplayInBlame,
    bool DisplayInTempFiles);
