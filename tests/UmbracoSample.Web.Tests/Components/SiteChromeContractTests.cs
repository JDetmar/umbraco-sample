using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Web.Tests.Components;

/// <summary>
/// Contract tests for the site chrome with empty, minimal and maximal settings (TST-05, ES-001). The seeded
/// <c>siteSettings</c> node is rendered through the real stack by the integration tests.
/// </summary>
public sealed class SiteChromeContractTests
{
    private const string SiteName = "Sample site";
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly LinkModel Contact = new("Contact", "/contact/", OpensInNewTab: false);
    private static readonly LinkModel Overview = new("Every component", "/components/", OpensInNewTab: false);
    private static readonly LinkModel Closing = new("Get in touch", "/contact/", OpensInNewTab: false);
    private static readonly LinkModel External = new("Source", "https://example.com/source", OpensInNewTab: true);

    [Fact]
    public void Without_a_settings_node_the_site_still_has_its_name_and_nothing_else()
    {
        var chrome = SiteChromeMapper.Map(null, SiteName, Now);

        chrome.Header.SiteName.ShouldBe(SiteName);
        ShouldBeEmpty(chrome);
    }

    [Fact]
    public void Empty_settings_node_renders_no_navigation_footer_or_notice()
    {
        var chrome = SiteChromeMapper.Map(Settings(), SiteName, Now);

        chrome.Header.SiteName.ShouldBe(SiteName);
        ShouldBeEmpty(chrome);
    }

    [Fact]
    public void Minimal_settings_have_one_plain_link_labelled_as_the_navigation_shows_it()
    {
        var chrome = SiteChromeMapper.Map(
            Settings().With("primaryNavigation", Blocks(NavItem("  Contact us  ").With("link", Contact))).With("noticeText", "  Notice  "),
            SiteName,
            Now);

        var item = chrome.Header.PrimaryNavigation.ShouldHaveSingleItem();
        item.Label.ShouldBe("Contact us");
        item.Link.ShouldBe(Contact with { Text = "Contact us" });
        item.Panel.ShouldBeNull();
        chrome.Notice.ShouldBe(new NoticeModel("Notice", Link: null));
        chrome.Footer.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Maximal_settings_carry_every_field()
    {
        var settings = Settings()
            .With("primaryNavigation", Blocks(
                NavItem("Components")
                    .With("link", Overview)
                    .With("panelIntro", " Every component, documented. ")
                    .With("panelLink", Closing)
                    .With("groups", Blocks(Group("Fixtures", Contact, Overview), Group("Source", External))),
                NavItem("Contact").With("link", Contact)))
            .With("utilityLinks", Links(Contact))
            .With("footerLinks", Links(Overview, Contact))
            .With("socialLinks", Links(External))
            .With("copyright", " Synthetic content. ")
            .With("noticeText", "Notice")
            .With("noticeLink", Contact)
            .With("noticeExpires", Now.AddDays(1))
            .With("theme", " Spruce ");

        var chrome = SiteChromeMapper.Map(settings, SiteName, Now);

        chrome.Theme.ShouldBe("Spruce", "passed on as picked, trimmed; the host decides what it means");

        chrome.Header.PrimaryNavigation.Count.ShouldBe(2);
        var panelItem = chrome.Header.PrimaryNavigation[0];
        panelItem.Label.ShouldBe("Components");
        panelItem.Link.ShouldBeNull("an item with a panel is a button, not a link");
        var panel = panelItem.Panel.ShouldNotBeNull();
        panel.Intro.ShouldBe("Every component, documented.");
        panel.Overview.ShouldBe(Overview);
        panel.Closing.ShouldBe(Closing);
        panel.Groups.Select(group => group.Heading).ShouldBe(["Fixtures", "Source"]);
        panel.Groups[0].Links.ShouldBe([Contact, Overview]);
        panel.Groups[1].Links.ShouldBe([External]);
        chrome.Header.PrimaryNavigation[1].Link.ShouldBe(Contact);

        chrome.Header.UtilityLinks.ShouldBe([Contact]);
        chrome.Footer.Links.ShouldBe([Overview, Contact]);
        chrome.Footer.SocialLinks.ShouldBe([External]);
        chrome.Footer.Copyright.ShouldBe("Synthetic content.");
        chrome.Notice.ShouldBe(new NoticeModel("Notice", Contact));
    }

    [Fact]
    public void Navigation_items_without_a_label_or_anywhere_to_go_are_dropped()
    {
        var chrome = SiteChromeMapper.Map(
            Settings().With("primaryNavigation", Blocks(
                NavItem("   ").With("link", Contact),
                NavItem("Nowhere"),
                NavItem("Only a panel intro").With("panelIntro", "Intro"),
                new FakeBlockSource("someOtherBlock").With("label", "Wrong type").With("link", Contact))),
            SiteName,
            Now);

        chrome.Header.PrimaryNavigation.ShouldBeEmpty();
    }

    [Fact]
    public void Groups_without_a_heading_or_links_are_dropped_and_an_item_left_without_groups_is_its_link()
    {
        var chrome = SiteChromeMapper.Map(
            Settings().With("primaryNavigation", Blocks(
                NavItem("Components").With("link", Overview).With("groups", Blocks(Group("  "), Group("No links"), Group(" ", Contact))))),
            SiteName,
            Now);

        var item = chrome.Header.PrimaryNavigation.ShouldHaveSingleItem();
        item.Panel.ShouldBeNull();
        item.Link.ShouldBe(Overview with { Text = "Components" });
    }

    [Fact]
    public void A_panel_needs_no_overview_intro_or_closing_link()
    {
        var chrome = SiteChromeMapper.Map(
            Settings().With("primaryNavigation", Blocks(NavItem("Components").With("groups", Blocks(Group("Fixtures", Contact))))),
            SiteName,
            Now);

        chrome.Header.PrimaryNavigation.ShouldHaveSingleItem().Panel
            .ShouldBe(new NavPanelModel(null, null, chrome.Header.PrimaryNavigation[0].Panel!.Groups, null));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void Notice_is_hidden_from_its_expiry(int secondsFromNow, bool shown)
    {
        var chrome = SiteChromeMapper.Map(
            Settings().With("noticeText", "Notice").With("noticeExpires", Now.AddSeconds(secondsFromNow)),
            SiteName,
            Now);

        (chrome.Notice is not null).ShouldBe(shown);
    }

    [Fact]
    public void Expiry_compares_moments_not_clock_readings()
    {
        // 13:30 at +02:00 is 11:30 UTC, half an hour before Now.
        var chrome = SiteChromeMapper.Map(
            Settings().With("noticeText", "Notice").With("noticeExpires", new DateTimeOffset(2026, 11, 30, 13, 30, 0, TimeSpan.FromHours(2))),
            SiteName,
            Now);

        chrome.Notice.ShouldBeNull();
        chrome.Theme.ShouldBeNull();
    }

    [Fact]
    public void Notice_without_text_is_not_shown_even_with_a_link() =>
        SiteChromeMapper.Map(Settings().With("noticeText", "  ").With("noticeLink", Contact), SiteName, Now).Notice.ShouldBeNull();

    [Fact]
    public void Breadcrumbs_are_not_shown_on_the_site_root() =>
        SiteChromeMapper.Breadcrumbs([("Home", "/")]).ShouldBeNull();

    [Fact]
    public void Breadcrumbs_are_not_shown_without_a_trail() =>
        SiteChromeMapper.Breadcrumbs([]).ShouldBeNull();

    [Fact]
    public void Breadcrumbs_run_from_the_root_to_the_page()
    {
        var breadcrumbs = SiteChromeMapper.Breadcrumbs([("Home", "/"), ("Section", "/section/"), ("Page", "/section/page/")]).ShouldNotBeNull();

        breadcrumbs.Items.ShouldBe([new("Home", "/", false), new("Section", "/section/", false), new("Page", "/section/page/", false)]);
    }

    [Theory]
    [InlineData("#")]
    [InlineData(null)]
    [InlineData("javascript:alert(1)")]
    public void Ancestors_without_a_usable_url_are_left_out(string? url)
    {
        var breadcrumbs = SiteChromeMapper.Breadcrumbs([("Home", "/"), ("Folder", url), ("Page", "/folder/page/")]).ShouldNotBeNull();

        breadcrumbs.Items.Select(item => item.Text).ShouldBe(["Home", "Page"]);
    }

    [Theory]
    [InlineData("#")]
    [InlineData(null)]
    public void A_page_without_a_usable_url_has_no_breadcrumbs(string? url) =>
        SiteChromeMapper.Breadcrumbs([("Home", "/"), ("Page", url)]).ShouldBeNull();

    [Fact]
    public void A_page_whose_only_usable_ancestor_is_missing_has_no_breadcrumbs() =>
        SiteChromeMapper.Breadcrumbs([("Home", "#"), ("Page", "/page/")]).ShouldBeNull();

    [Fact]
    public void A_new_settings_node_is_refused_beside_an_existing_one() =>
        OnePerSiteRoot.IsSecond(0, [(10, "contentPage"), (11, SiteChromeMapper.SettingsAlias)]).ShouldBeTrue();

    [Fact]
    public void The_existing_settings_node_can_be_saved_again() =>
        OnePerSiteRoot.IsSecond(11, [(10, "contentPage"), (11, SiteChromeMapper.SettingsAlias)]).ShouldBeFalse();

    [Fact]
    public void The_first_settings_node_is_allowed() =>
        OnePerSiteRoot.IsSecond(0, [(10, "contentPage")]).ShouldBeFalse();

    [Fact]
    public void Another_new_settings_node_in_the_same_save_counts() =>
        OnePerSiteRoot.IsSecond(0, [], othersInBatch: 1).ShouldBeTrue();

    [Theory]
    [InlineData("/sustainability/", NavCurrent.Page, NavCurrent.None, NavCurrent.None)]
    [InlineData("/SUSTAINABILITY", NavCurrent.Page, NavCurrent.None, NavCurrent.None)]
    [InlineData("/sustainability/?from=home", NavCurrent.Page, NavCurrent.None, NavCurrent.None)]
    [InlineData("/sustainability/reports/", NavCurrent.Section, NavCurrent.None, NavCurrent.None)]
    [InlineData("/components/", NavCurrent.None, NavCurrent.Section, NavCurrent.None)]
    [InlineData("/components/hero/", NavCurrent.None, NavCurrent.Section, NavCurrent.None)]
    [InlineData("/offices/", NavCurrent.None, NavCurrent.None, NavCurrent.Section)]
    [InlineData("/contact/", NavCurrent.None, NavCurrent.None, NavCurrent.None)]
    [InlineData("/", NavCurrent.None, NavCurrent.None, NavCurrent.None)]
    public void The_item_that_holds_the_page_is_marked(string page, NavCurrent link, NavCurrent panel, NavCurrent groupsOnly)
    {
        var header = MarkedFor(page);

        header.PrimaryNavigation.Select(item => item.Current).ShouldBe([link, panel, groupsOnly, NavCurrent.None]);
    }

    [Fact]
    public void Only_the_first_item_that_holds_the_page_is_marked()
    {
        var offices = new LinkModel("Offices", "/offices/", OpensInNewTab: false);
        var header = new HeaderModel(SiteName, [new NavItemModel("Offices", offices, null), new NavItemModel("Also offices", offices, null)], []);

        SiteChromeMapper.MarkCurrent(header, ["/", "/offices/"]).PrimaryNavigation.Select(item => item.Current).ShouldBe([NavCurrent.Page, NavCurrent.None]);
    }

    [Theory]
    [InlineData("#")]
    [InlineData(null)]
    public void A_page_without_a_usable_url_marks_nothing(string? url) =>
        MarkedFor(url).PrimaryNavigation.ShouldAllBe(item => item.Current == NavCurrent.None);

    [Fact]
    public void An_item_linking_to_the_site_root_is_marked_only_on_the_root()
    {
        var header = new HeaderModel(SiteName, [new NavItemModel("Home", new LinkModel("Home", "/", OpensInNewTab: false), null)], []);

        SiteChromeMapper.MarkCurrent(header, ["/"]).PrimaryNavigation[0].Current.ShouldBe(NavCurrent.Page);
        SiteChromeMapper.MarkCurrent(header, ["/", "/about/"]).PrimaryNavigation[0].Current.ShouldBe(NavCurrent.None);
    }

    /// <summary>
    /// A plain link, a panel with an overview, a panel with groups only, and an external link, marked for a page whose
    /// trail runs from the root through its ancestors.
    /// </summary>
    private static HeaderModel MarkedFor(string? page)
    {
        var header = new HeaderModel(
            SiteName,
            [
                new NavItemModel("Sustainability", new LinkModel("Sustainability", "/sustainability/", OpensInNewTab: false), null),
                new NavItemModel("Components", null, new NavPanelModel(null, Overview, [new NavGroupModel("All", [new LinkModel("Hero", "/components/hero/", OpensInNewTab: false)])], Closing)),
                new NavItemModel("About", null, new NavPanelModel(null, null, [new NavGroupModel("Find us", [new LinkModel("Offices", "/offices/", OpensInNewTab: false)])], null)),
                new NavItemModel("Source", External, null),
            ],
            []);
        string?[] trail = page switch
        {
            null or "#" => ["/", page],
            "/" => ["/"],
            _ when page.Count(c => c == '/') > 2 => ["/", page[..(page.IndexOf('/', 1) + 1)], page],
            _ => ["/", page],
        };

        return SiteChromeMapper.MarkCurrent(header, trail);
    }

    private static void ShouldBeEmpty(SiteChromeModel chrome)
    {
        chrome.Header.PrimaryNavigation.ShouldBeEmpty();
        chrome.Header.UtilityLinks.ShouldBeEmpty();
        chrome.Footer.IsEmpty.ShouldBeTrue();
        chrome.Notice.ShouldBeNull();
    }

    private static FakeBlockSource Settings() => new(SiteChromeMapper.SettingsAlias);

    private static FakeBlockSource NavItem(string label) => new FakeBlockSource(SiteChromeMapper.NavItemAlias).With("label", label);

    private static FakeBlockSource Group(string heading, params LinkModel[] links) =>
        new FakeBlockSource(SiteChromeMapper.NavGroupAlias).With("heading", heading).With("links", Links(links));

    private static IBlockSource[] Blocks(params IBlockSource[] blocks) => blocks;

    private static LinkModel[] Links(params LinkModel[] links) => links;
}
