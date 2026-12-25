// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class ConfigurationChangedEventArgs : EventArgs
{
    internal ConfigurationChangedEventArgs(ConfigurationSnapshot? previous, ConfigurationSnapshot current, bool recovered)
    {
        this.Previous = previous;
        this.Current = current;
        this.Recovered = recovered;
    }

    internal ConfigurationSnapshot? Previous { get; }

    internal ConfigurationSnapshot Current { get; }

    internal bool Recovered { get; }

    internal bool RequiresRowRefresh()
    {
        var before = this.Previous?.Configuration;
        var after = this.Current.Configuration;
        return this.Recovered || before == null || before.Machine != after.Machine ||
            RowSettings(before.Portable) != RowSettings(after.Portable);
    }

    private static string RowSettings(PortableConfiguration portable)
    {
        // Popups read filter visibility when they open. Ignore it only for row comparison.
        static LayoutElement ForComparison(LayoutElement element) =>
            element.Settings is BreadcrumbElementSettings { ShowFilterBoxWhenEmpty: true } breadcrumb
                ? element with { Settings = breadcrumb with { ShowFilterBoxWhenEmpty = false } }
                : element;

        static ImmutableArray<TRow> Rows<TRow>(ImmutableArray<TRow> rows)
            where TRow : SurfaceLayout =>
            rows.Select(row => row with { Elements = row.Elements.Select(ForComparison).ToImmutableArray() }).ToImmutableArray();

        var profiles = portable.Profiles.Select(profile => profile with
        {
            Layouts = profile.Layouts with
            {
                Top = Rows(profile.Layouts.Top),
                Bottom = Rows(profile.Layouts.Bottom),
                BottomControl = Rows(profile.Layouts.BottomControl),
                BottomControlRight = Rows(profile.Layouts.BottomControlRight),
                StatusBar = Rows(profile.Layouts.StatusBar),
            },
        });
        return ConfigurationJsonSerializer.SerializePortable(portable with { Profiles = profiles.ToImmutableArray() });
    }
}
