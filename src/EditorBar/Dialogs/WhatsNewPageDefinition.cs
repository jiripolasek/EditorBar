// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Dialogs;

internal enum WhatsNewPage
{
    Breadcrumbs,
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

    private static readonly WhatsNewPageDefinition[] Pages =
    [
        new(WhatsNewPage.Breadcrumbs, OriginalContentVersion, WhatsNewPageAudience.FirstRun),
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
