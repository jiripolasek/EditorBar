// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Dialogs;

internal enum WhatsNewPage
{
    Breadcrumbs,
    Outline,
    Languages,
    Git,
    CustomLabels,
    CompactPosition,
    SearchResults,
    Layouts,
    Customization,
    Sync
}

[Flags]
internal enum WhatsNewPageAudience
{
    None = 0,
    FirstRun = 1,
    Upgrade = 2,
    Manual = 4,
    All = FirstRun | Upgrade | Manual
}

internal sealed record WhatsNewPageDefinition(
    WhatsNewPage Page,
    Version IntroducedInVersion,
    WhatsNewPageAudience Audiences)
{
    private static readonly Version OriginalContentVersion = new(4, 5, 0);
    private static readonly Version LayoutsContentVersion = new(5, 0, 0);
    private static readonly Version GitContentVersion = new(5, 1, 0);

    // Upgrades to 5.2.0 were acknowledged even though that build had no new pages.
    private static readonly Version OutlineContentVersion = new(5, 2, 1);

    private static readonly WhatsNewPageDefinition[] Pages =
    [
        new(WhatsNewPage.Breadcrumbs, OriginalContentVersion, WhatsNewPageAudience.FirstRun),
        new(WhatsNewPage.Outline, OutlineContentVersion, WhatsNewPageAudience.All),
        new(WhatsNewPage.Languages, OutlineContentVersion, WhatsNewPageAudience.All),
        new(WhatsNewPage.Git, GitContentVersion, WhatsNewPageAudience.Upgrade | WhatsNewPageAudience.Manual),
        new(WhatsNewPage.CustomLabels, GitContentVersion, WhatsNewPageAudience.Upgrade | WhatsNewPageAudience.Manual),
        new(WhatsNewPage.CompactPosition, OriginalContentVersion, WhatsNewPageAudience.Upgrade),
        new(WhatsNewPage.SearchResults, OriginalContentVersion, WhatsNewPageAudience.Upgrade),
        new(WhatsNewPage.Layouts, LayoutsContentVersion, WhatsNewPageAudience.All),
        new(WhatsNewPage.Customization, LayoutsContentVersion, WhatsNewPageAudience.All),
        new(WhatsNewPage.Sync, LayoutsContentVersion, WhatsNewPageAudience.Upgrade | WhatsNewPageAudience.Manual)
    ];

    internal static IEnumerable<WhatsNewPage> For(WhatsNewDisplayContext context)
    {
        foreach (var page in Pages)
        {
            if ((page.Audiences & context.Audience) == 0 || page.IntroducedInVersion > context.CurrentVersion)
            {
                continue;
            }

            if (context.Audience == WhatsNewPageAudience.Upgrade &&
                context.PreviouslySeenVersion != null &&
                page.IntroducedInVersion <= context.PreviouslySeenVersion)
            {
                continue;
            }

            yield return page.Page;
        }
    }
}
