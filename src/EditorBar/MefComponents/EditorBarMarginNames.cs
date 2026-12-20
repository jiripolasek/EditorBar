// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.MefComponents;

/// <summary>
/// Defines stable MEF margin identities for Editor Bar placements.
/// </summary>
internal static class EditorBarMarginNames
{
    /// <summary>
    /// The top Editor Bar margin name.
    /// </summary>
    internal const string Top = "EditorBar-Top";

    /// <summary>
    /// The bottom Editor Bar margin name.
    /// </summary>
    internal const string Bottom = "EditorBar-Bottom";

    /// <summary>
    /// The Editor Bar margin name in the bottom control row.
    /// </summary>
    internal const string BottomControl = "EditorBar-BottomControl";

    /// <summary>The Editor Bar margin after the horizontal scrollbar.</summary>
    internal const string BottomControlRight = "EditorBar-BottomControlRight";
}
