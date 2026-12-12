// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Identifies the profile and physical row that opened a command menu.</summary>
internal sealed record EditorBarRow(string ProfileId, EditorBarSurface Surface)
{
    internal SurfaceLayout? Find(PortableConfiguration settings) =>
        settings.Profiles.FirstOrDefault(profile => profile.Id == this.ProfileId)?.Layouts.GetSurface(this.Surface);

    internal bool CanMoveTo(PortableConfiguration settings, EditorBarSurface target)
    {
        var layouts = settings.Profiles.FirstOrDefault(profile => profile.Id == this.ProfileId)?.Layouts;
        return layouts != null && layouts.GetSurface(this.Surface).HasElements && !layouts.GetSurface(target).HasElements;
    }

    internal PortableConfiguration MoveTo(PortableConfiguration settings, EditorBarSurface target) =>
        this.Update(settings, layouts => layouts.MoveContents(this.Surface, target));

    internal PortableConfiguration SetDensity(PortableConfiguration settings, DisplayStyle density) =>
        this.Update(settings, layouts =>
        {
            var row = layouts.GetSurface(this.Surface);
            return row.HasElements ? layouts.WithSurface(this.Surface, row with { Density = density }) : layouts;
        });

    internal PortableConfiguration SetFilterVisibility(PortableConfiguration settings, string instanceId, bool visible) =>
        this.Update(settings, layouts =>
        {
            var row = layouts.GetSurface(this.Surface);
            for (var index = 0; index < row.Elements.Length; index++)
            {
                var element = row.Elements[index];
                if (element.InstanceId == instanceId && element.Settings is StructureBreadcrumbElementSettings structure)
                {
                    var updated = element with { Settings = structure with { ShowFilterBoxWhenEmpty = visible } };
                    return layouts.WithSurface(this.Surface, row with { Elements = row.Elements.SetItem(index, updated) });
                }
            }

            return layouts;
        });

    private PortableConfiguration Update(PortableConfiguration settings, Func<EditorBarLayouts, EditorBarLayouts> edit)
    {
        for (var index = 0; index < settings.Profiles.Length; index++)
        {
            var profile = settings.Profiles[index];
            if (profile.Id == this.ProfileId)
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
