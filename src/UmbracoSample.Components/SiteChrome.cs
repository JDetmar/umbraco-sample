using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Extensions;

namespace UmbracoSample.Components;

/// <summary>
/// Builds the chrome and breadcrumbs for a page. The settings are found by walking to the page's root and taking its
/// <c>siteSettings</c> child, so each site root in a shared instance has its own (ADR 0020).
/// Covered by the integration tests against the seed content.
/// </summary>
public sealed class SiteChrome(ILogger<SiteChrome> logger, TimeProvider clock)
{
    public SiteChromeModel For(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        // The site is named by its root's title, as the structured data's WebSite is (ADR 0020).
        var root = page.Root();
        var settings = root.Children().FirstOrDefault(child => child.ContentType.Alias == SiteChromeMapper.SettingsAlias);
        var chrome = SiteChromeMapper.Map(settings is null ? null : new PublishedBlockSource(settings, logger), TitleOf(root), clock.GetUtcNow());
        chrome = chrome with { Header = SiteChromeMapper.MarkCurrent(chrome.Header, [.. Trail(page).Select(item => item.Url())]) };

        // The header's search form sends to this site's search page, found the same way as its settings.
        return Search.SiteSearch.SearchPageFor(root) is { } search ? chrome with { Header = chrome.Header with { SearchUrl = search.Url() } } : chrome;
    }

    public static BreadcrumbsModel? BreadcrumbsFor(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return SiteChromeMapper.Breadcrumbs([.. Trail(page).Select(item => (TitleOf(item), item.Url()))]);
    }

    /// <summary>
    /// The pages from the site root down to <paramref name="page"/>, leaving out folders without a template, such as a
    /// people folder, which answer 404 and so are no place to send a visitor. The breadcrumbs and the structured data's
    /// BreadcrumbList both use it, so they always match.
    /// </summary>
    public static IEnumerable<IPublishedContent> Trail(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return page.AncestorsOrSelf().Reverse().Where(item => item.Key == page.Key || item.TemplateId is > 0);
    }

    /// <summary>The same title rule as the page's <c>&lt;title&gt;</c>, <c>h1</c> and structured data.</summary>
    private static string TitleOf(IPublishedContent page) => page.Value<string>("title") ?? page.Name;
}
