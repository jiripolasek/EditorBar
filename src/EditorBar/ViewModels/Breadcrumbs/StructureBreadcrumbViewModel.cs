// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services.StructureProviders;
using Color = System.Drawing.Color;

namespace JPSoftworks.EditorBar.ViewModels;

public class StructureBreadcrumbViewModel : BreadcrumbModel<BaseStructureModel>
{
    public StructureBreadcrumbViewModel(
        BaseStructureModel model,
        string text,
        Color background,
        Color foreground)
        : base(
            model, text, background, foreground)
    {
        this.IconKind = model switch
        {
            FileModel => BreadcrumbIconKind.File,
            TypeModel => BreadcrumbIconKind.Type,
            _ => BreadcrumbIconKind.Member,
        };
    }
}
