namespace UmbracoSample.Components;

/// <summary>
/// Maps a site's settings node to its chrome, and a page's ancestry to its breadcrumbs. Like the component mapping,
/// a half-filled entry is dropped rather than rendered broken (TST-05: empty, minimal and maximal content).
/// </summary>
public static class SiteChromeMapper
{
    /// <summary>The document type of the settings node under each site root (docs/components/site-chrome.md).</summary>
    public const string SettingsAlias = "siteSettings";

    public const string NavItemAlias = "navItem";
    public const string NavGroupAlias = "navGroup";

    /// <summary>Builds the chrome; with no settings node, the empty chrome.</summary>
    /// <param name="settings">The site's settings node, or null when the site has none.</param>
    /// <param name="siteName">The site's name: its root page's title.</param>
    /// <param name="now">The current moment: a notice whose expiry is at or before it is hidden.</param>
    public static SiteChromeModel Map(IBlockSource? settings, string siteName, DateTimeOffset now)
    {
        if (settings is null)
        {
            return SiteChromeModel.Empty(siteName);
        }

        var header = new HeaderModel(
            siteName,
            [.. settings.Blocks("primaryNavigation").Where(item => item.ContentTypeAlias == NavItemAlias).Select(NavItem).OfType<NavItemModel>()],
            settings.Links("utilityLinks"));
        var footer = new FooterModel(settings.Links("footerLinks"), settings.Links("socialLinks"), Optional(settings.Text("copyright")));

        return new SiteChromeModel(header, footer, Notice(settings, now));
    }

    /// <summary>
    /// Builds breadcrumbs from the trail of pages from the site root to the current page, as (title, URL as Umbraco
    /// renders it) pairs. Ancestors Umbraco cannot route ("#") are left out, as in the structured data. Returns null
    /// when there is nothing to show: on the site root, or when the page itself has no usable URL.
    /// </summary>
    public static BreadcrumbsModel? Breadcrumbs(IReadOnlyList<(string Title, string? Url)> rootToPage)
    {
        ArgumentNullException.ThrowIfNull(rootToPage);
        if (rootToPage.Count < 2)
        {
            return null;
        }

        var items = new List<LinkModel>(rootToPage.Count);
        for (var i = 0; i < rootToPage.Count; i++)
        {
            var (title, url) = rootToPage[i];
            var link = url is "#" ? null : LinkModel.TryCreate(title, url, target: null);
            if (link is null && i == rootToPage.Count - 1)
            {
                return null;
            }

            if (link is not null)
            {
                items.Add(link);
            }
        }

        return items.Count < 2 ? null : new BreadcrumbsModel(items);
    }

    private static NavItemModel? NavItem(IBlockSource item)
    {
        if (Optional(item.Text("label")) is not { } label)
        {
            return null;
        }

        var link = item.Link("link");
        var groups = item.Blocks("groups")
            .Where(group => group.ContentTypeAlias == NavGroupAlias)
            .Select(NavGroup)
            .OfType<NavGroupModel>()
            .ToList();

        if (groups.Count > 0)
        {
            return new NavItemModel(label, null, new NavPanelModel(Optional(item.Text("panelIntro")), link, groups, item.Link("panelLink")));
        }

        // Without groups the item is the link itself, labelled as the navigation bar shows it.
        return link is null ? null : new NavItemModel(label, link with { Text = label }, null);
    }

    private static NavGroupModel? NavGroup(IBlockSource group) =>
        Optional(group.Text("heading")) is { } heading && group.Links("links") is { Count: > 0 } links
            ? new NavGroupModel(heading, links)
            : null;

    private static NoticeModel? Notice(IBlockSource settings, DateTimeOffset now) =>
        Optional(settings.Text("noticeText")) is { } text
        && (settings.Moment("noticeExpires") is not { } expires || expires > now)
            ? new NoticeModel(text, settings.Link("noticeLink"))
            : null;

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
