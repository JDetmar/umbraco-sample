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
        return SiteChromeMapper.Map(settings is null ? null : new PublishedBlockSource(settings, logger), TitleOf(root), clock.GetUtcNow());
    }

    public static BreadcrumbsModel? BreadcrumbsFor(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return SiteChromeMapper.Breadcrumbs([.. page.AncestorsOrSelf().Reverse().Select(item => (TitleOf(item), (string?)item.Url()))]);
    }

    /// <summary>The same title rule as the page's <c>&lt;title&gt;</c>, <c>h1</c> and structured data.</summary>
    private static string TitleOf(IPublishedContent page) => page.Value<string>("title") ?? page.Name;
}
