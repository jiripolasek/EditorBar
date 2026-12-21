// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Options;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Keeps popup edits tied to the exact breadcrumb segment that opened them.</summary>
internal sealed record MemberListPreferences(EditorBarRow Row, string InstanceId, BreadcrumbElementSettings InitialSettings)
{
    internal BreadcrumbElementSettings Settings => ConfigurationHost.IsReady
        ? this.Row.FindBreadcrumbSettings(ConfigurationHost.Current.Portable, this.InstanceId) ?? this.InitialSettings
        : this.InitialSettings;

    internal bool PreferList => (this.Settings as LocationBreadcrumbElementSettings)?.SearchResultViewDefault switch
    {
        MemberTreeSearchResultView.List => true,
        MemberTreeSearchResultView.RememberLastUsed => ConfigurationHost.IsReady && ConfigurationHost.Current.State.LastUsedMemberTreeSearchResultViewIsList,
        _ => false,
    };

    internal void RememberResultsView(bool preferList)
    {
        if (this.Settings is LocationBreadcrumbElementSettings { SearchResultViewDefault: MemberTreeSearchResultView.RememberLastUsed })
        {
            ConfigurationHost.UpdateAsync(service => service.UpdateApplicationStateAsync(
                state => state with { LastUsedMemberTreeSearchResultViewIsList = preferList })).FireAndForget();
        }
    }

    internal void SetFilterVisibility(bool visible) =>
        ConfigurationHost.UpdateAsync(service => service.UpdatePortableAsync(
            current => this.Row.SetFilterVisibility(current, this.InstanceId, visible))).FireAndForget();
}
