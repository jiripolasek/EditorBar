// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Xml.Models;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Commands;

[MenuId(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarTypeBreadcrumbMenu)]
internal sealed record StructureBreadcrumbMenuContext(
    BaseStructureModel? CurrentBreadcrumb,
    IWpfTextView? CurrentTextView)
    : MenuContext
{
    internal StructureHierarchy? Outline { get; init; }

    internal XmlNodeStructureModel.ElementAnchor? XmlElement => this.CurrentBreadcrumb?.AnchorPoint as XmlNodeStructureModel.ElementAnchor;

    public override bool Validate() =>
        this.XmlElement is { } element
            ? this.CurrentTextView is { IsClosed: false } view &&
                view.TextSnapshot.Version.VersionNumber == element.Version &&
                PathUtils.Equals(view.TextBuffer!.GetFileName(), element.FilePath)
            : this.Outline?.IsCurrent() ?? true;

    public override async Task PrepareAsync()
    {
        if (this.Outline != null)
        {
            this.SubmenuContext = await OutlineDialectMenu.CreateAsync(this.CurrentTextView);
        }
    }

    public override MenuId MenuId =>
        this.CurrentBreadcrumb switch
        {
            FileModel => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarFileActionMenu),
            XmlNodeStructureModel => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarXmlBreadcrumbMenu),
            TypeModel => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarTypeBreadcrumbMenu),
            FunctionModel => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarMemberBreadcrumbMenu),
            TypeMemberModel => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarMemberBreadcrumbMenu),
            _ when this.Outline != null => new MenuId(PackageGuids.EditorBarCmdSet, PackageIds.EditorBarStructureBreadcrumbMenu),
            _ => new MenuId(Guid.Empty, -1)
        };
}
