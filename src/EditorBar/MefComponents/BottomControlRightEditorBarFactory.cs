// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel.Composition;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Utilities;

namespace JPSoftworks.EditorBar.MefComponents;

/// <summary>Hosts Editor Bar rows to the right of the horizontal scrollbar.</summary>
[Export(typeof(IWpfTextViewMarginProvider))]
[Name(EditorBarMarginNames.BottomControlRight)]
[Order(After = PredefinedMarginNames.HorizontalScrollBarContainer)]
[MarginContainer(PredefinedMarginNames.BottomControl)]
[ContentType(StandardContentTypeNames.Text)]
[TextViewRole(PredefinedTextViewRoles.Document)]
internal class BottomControlRightEditorBarFactory()
    : BaseEditorBarFactory(EditorBarSurface.BottomControlRight, EditorBarMarginNames.BottomControlRight);
