namespace UmbracoSample.Components;

/// <summary>
/// Everything around a page's main content: header, footer and the site-wide notice. Built from the site's
/// <c>siteSettings</c> node. Docs: docs/components/site-chrome.md.
/// </summary>
/// <param name="Theme">
/// The theme the site's editors picked, as the back office stores it, or null when none is picked. This library knows
/// no theme names: the host resolves it to a stylesheet and falls back to its default (docs/themes.md, ADR 0020).
/// </param>
public sealed record SiteChromeModel(HeaderModel Header, FooterModel Footer, NoticeModel? Notice, string? Theme = null)
{
    /// <summary>A site with no settings node still renders its name; it has no navigation, footer or notice.</summary>
    public static SiteChromeModel Empty(string siteName) => new(new HeaderModel(siteName, [], []), new FooterModel([], [], null), null);
}

/// <summary>
/// The site's name, the primary navigation and the small utility links above it. <see cref="SearchUrl"/> is the site's
/// search page, which the header's search form sends to, or null when the site has none.
/// </summary>
public sealed record HeaderModel(string SiteName, IReadOnlyList<NavItemModel> PrimaryNavigation, IReadOnlyList<LinkModel> UtilityLinks, string? SearchUrl = null);

/// <summary>
/// One entry in the primary navigation. Exactly one of <see cref="Link"/> and <see cref="Panel"/> is set: an item is
/// either a plain link or a button that discloses a panel of grouped links.
/// </summary>
public sealed record NavItemModel(string Label, LinkModel? Link, NavPanelModel? Panel)
{
    /// <summary>
    /// Whether the page being rendered is this item or sits under it; set by <see cref="SiteChromeMapper.MarkCurrent"/>
    /// and rendered as <c>aria-current</c>.
    /// </summary>
    public NavCurrent Current { get; init; }
}

/// <summary>How a navigation item relates to the page being rendered.</summary>
public enum NavCurrent
{
    /// <summary>The page is not in this item.</summary>
    None,

    /// <summary>The page is in this item's section or panel: <c>aria-current="true"</c>.</summary>
    Section,

    /// <summary>The item is a plain link to the page itself: <c>aria-current="page"</c>.</summary>
    Page,
}

/// <summary>A disclosure panel: intro, an overview link, groups of links and a closing link. It always has a group.</summary>
public sealed record NavPanelModel(string? Intro, LinkModel? Overview, IReadOnlyList<NavGroupModel> Groups, LinkModel? Closing);

/// <summary>A named group of links in a panel. The heading is text, not a page heading, so the page outline is unchanged.</summary>
public sealed record NavGroupModel(string Heading, IReadOnlyList<LinkModel> Links);

/// <summary>Footer links, plain-text social links and the copyright line.</summary>
public sealed record FooterModel(IReadOnlyList<LinkModel> Links, IReadOnlyList<LinkModel> SocialLinks, string? Copyright)
{
    public bool IsEmpty => Links.Count == 0 && SocialLinks.Count == 0 && Copyright is null;
}

/// <summary>A short message at the top of every page until it expires.</summary>
public sealed record NoticeModel(string Text, LinkModel? Link);

/// <summary>The trail from the site root to the current page, which is always the last item.</summary>
public sealed record BreadcrumbsModel(IReadOnlyList<LinkModel> Items);
