// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Identifies the profile and physical row that opened a command menu.</summary>
internal sealed record EditorBarRow(string ProfileId, LayoutRowKey Key)
{
    internal EditorBarSurface Surface => this.Key.Surface;

    internal bool CanChangeDensity => this.Surface != EditorBarSurface.StatusBar;

    internal SurfaceLayout? Find(PortableConfiguration settings) =>
        settings.Profiles.FirstOrDefault(profile => profile.Id == this.ProfileId)?.Layouts.FindRow(this.Key);

    internal BreadcrumbElementSettings? FindBreadcrumbSettings(PortableConfiguration settings, string instanceId) =>
        this.Find(settings)?.Elements.FirstOrDefault(element => element.InstanceId == instanceId)?.Settings as BreadcrumbElementSettings;

    internal bool CanMoveTo(PortableConfiguration settings, EditorBarSurface target)
    {
        var layouts = settings.Profiles.FirstOrDefault(profile => profile.Id == this.ProfileId)?.Layouts;
        return layouts?.FindRow(this.Key)?.HasElements == true && this.EmptyDestination(layouts, target) != null;
    }

    internal PortableConfiguration MoveTo(PortableConfiguration settings, EditorBarSurface target) =>
        this.Update(settings, layouts =>
        {
            var destination = this.EmptyDestination(layouts, target)
                ?? throw new InvalidOperationException("The selected location has no empty rows.");
            return layouts.MoveContents(this.Key, new LayoutRowKey(target, destination.Id));
        });

    private SurfaceLayout? EmptyDestination(EditorBarLayouts layouts, EditorBarSurface target) =>
        target == this.Surface ? null : layouts.GetRows(target).FirstOrDefault(row => !row.HasElements);

    internal PortableConfiguration SetDensity(PortableConfiguration settings, DisplayStyle density) =>
        this.Update(settings, layouts =>
        {
            var row = layouts.GetRow(this.Key);
            return this.CanChangeDensity && row.HasElements ? layouts.WithRow(this.Key, row with { Density = density }) : layouts;
        });

    internal PortableConfiguration SetFilterVisibility(PortableConfiguration settings, string instanceId, bool visible) =>
        this.Update(settings, layouts =>
        {
            var row = layouts.GetRow(this.Key);
            for (var index = 0; index < row.Elements.Length; index++)
            {
                var element = row.Elements[index];
                if (element.InstanceId == instanceId && element.Settings is BreadcrumbElementSettings breadcrumb)
                {
                    var updated = element with { Settings = breadcrumb with { ShowFilterBoxWhenEmpty = visible } };
                    return layouts.WithRow(this.Key, row with { Elements = row.Elements.SetItem(index, updated) });
                }
            }

            return layouts;
        });

    private PortableConfiguration Update(PortableConfiguration settings, Func<EditorBarLayouts, EditorBarLayouts> edit)
    {
        for (var index = 0; index < settings.Profiles.Length; index++)
        {
            var profile = settings.Profiles[index];
            if (profile.Id == this.ProfileId && profile.Layouts.FindRow(this.Key) != null)
            {
                var updated = edit(profile.Layouts);
                return updated == profile.Layouts
                    ? settings
                    : settings with { Profiles = settings.Profiles.SetItem(index, profile with { Layouts = updated }) };
            }
        }

        return settings;
    }
}
