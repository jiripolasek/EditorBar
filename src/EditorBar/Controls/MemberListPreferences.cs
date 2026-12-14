// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Options;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Keeps popup edits tied to the exact structure element that opened them.</summary>
internal sealed record MemberListPreferences(EditorBarRow Row, string InstanceId, StructureBreadcrumbElementSettings InitialSettings)
{
    internal StructureBreadcrumbElementSettings Settings => ConfigurationHost.IsReady
        ? this.Row.FindStructureSettings(ConfigurationHost.Current.Portable, this.InstanceId) ?? this.InitialSettings
        : this.InitialSettings;

    internal bool PreferList => this.Settings.SearchResultViewDefault switch
    {
        MemberTreeSearchResultView.List => true,
        MemberTreeSearchResultView.RememberLastUsed => ConfigurationHost.IsReady && ConfigurationHost.Current.State.LastUsedMemberTreeSearchResultViewIsList,
        _ => false,
    };

    internal void RememberResultsView(bool preferList)
    {
        if (this.Settings.SearchResultViewDefault == MemberTreeSearchResultView.RememberLastUsed)
        {
            ConfigurationHost.UpdateAsync(service => service.UpdateApplicationStateAsync(
                state => state with { LastUsedMemberTreeSearchResultViewIsList = preferList })).FireAndForget();
        }
    }

    internal void SetFilterVisibility(bool visible) =>
        ConfigurationHost.UpdateAsync(service => service.UpdatePortableAsync(
            current => this.Row.SetFilterVisibility(current, this.InstanceId, visible))).FireAndForget();
}
