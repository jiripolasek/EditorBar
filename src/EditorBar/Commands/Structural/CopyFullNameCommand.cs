// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarStructureBreadcrumbMenuCopyFullName)]
internal sealed class CopyFullNameCommand : BaseMenuContextCommand<StructureBreadcrumbMenuContext, CopyFullNameCommand>
{
    protected override Task ExecuteCoreAsync(StructureBreadcrumbMenuContext context)
    {
        var snapshot = context.CurrentTextView?.TextSnapshot;
        string? name = context switch
        {
            { XmlElement: { } element } when snapshot != null => element.Source.FullName(snapshot.GetText),
            { Outline: { } outline } when snapshot != null =>
                OutlineSymbolText.FullName(outline.Format, outline.DocumentRoot, outline.Root, snapshot.GetText),
            _ => (context.CurrentBreadcrumb?.AnchorPoint as SymbolAnchorPoint)?.Symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
        };
        return ClipboardHelper.SetTextAsync(name, "Full name copied to clipboard");
    }
}
