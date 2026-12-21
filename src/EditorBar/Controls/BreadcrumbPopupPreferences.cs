// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.ViewModels;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Resolves the segment that opened a popup, including in joined trails and overflow.</summary>
internal sealed class BreadcrumbPopupPreferences
{
    private readonly MemberListPreferences? _location;
    private readonly MemberListPreferences? _structure;

    internal BreadcrumbPopupPreferences(EditorBarRow row, SurfaceLayout layout)
    {
        foreach (var element in layout.Elements)
        {
            switch (element.Settings)
            {
                case LocationBreadcrumbElementSettings location:
                    this._location = new MemberListPreferences(row, element.InstanceId, location);
                    break;
                case StructureBreadcrumbElementSettings structure:
                    this._structure = new MemberListPreferences(row, element.InstanceId, structure);
                    break;
            }
        }
    }

    // The file crumb belongs to Location even when it opens a list of symbols.
    internal MemberListPreferences? For(BreadcrumbModel crumb) =>
        crumb is StructureBreadcrumbViewModel { Model: not FileModel } ? this._structure : this._location;

    internal MemberListPreferences? ForOverflow(object[] entries)
    {
        MemberListPreferences? owner = null;
        foreach (var entry in entries)
        {
            // A mixed menu has no single segment whose preferences it can edit.
            if (entry is not BreadcrumbModel crumb || this.For(crumb) is not { } current ||
                (owner != null && owner != current))
            {
                return null;
            }

            owner = current;
        }

        return owner;
    }
}
