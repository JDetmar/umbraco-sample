using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The site chrome rendered from the seeded <c>siteSettings</c> node through the real stack (TST-05, TST-12):
/// header, navigation, footer, notice and breadcrumbs (docs/components/site-chrome.md).
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class SiteChromeTests(SiteFixture site)
{
    public static TheoryData<string> Pages => ["/", "/fixture-empty/", "/fixture-minimal/", "/fixture-maximal/", "/contact/"];

    public static TheoryData<string> PagesBelowTheRoot => ["/fixture-empty/", "/fixture-minimal/", "/fixture-maximal/", "/contact/"];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Every_page_has_the_header_navigation_and_footer(string path)
    {
        var html = await GetAsync(path);

        var header = Between(html, "<header class=\"c-header\"", "</header>");
        header.ShouldContain("<a class=\"c-header__brand\" href=\"/\">Example Advisory Group</a>");
        header.ShouldContain("<nav class=\"c-header__utility\" aria-label=\"Utility\">");
        header.ShouldContain("<a class=\"c-header__menu\" href=\"#site-nav\" data-nav-menu>Menu</a>");
        header.ShouldContain("<nav class=\"c-nav\" id=\"site-nav\" aria-label=\"Main\">");

        var footer = Between(html, "<footer class=\"c-footer\">", "</footer>");
        footer.ShouldContain("<nav aria-label=\"Footer\">");
        footer.ShouldContain("<nav aria-label=\"Social media\">");
        footer.ShouldContain("<a href=\"https://github.com/JDetmar/umbraco-sample\" target=\"_blank\" rel=\"noopener noreferrer\">Source on GitHub", customMessage: "the seeded social link opens a new tab and says so");
        footer.ShouldContain("<p class=\"c-footer__copyright\">Example Advisory Group is a fictional firm. All content is synthetic.</p>");
    }

    [Fact]
    public async Task Panels_are_plain_fragment_links_until_the_module_runs_and_every_destination_is_a_link()
    {
        var nav = Between(await GetAsync("/"), "<nav class=\"c-nav\"", "</nav>");

        nav.ShouldContain("<a class=\"c-nav__toggle\" href=\"#nav-panel-1\" data-nav-toggle>Enterprise advisory</a>");
        nav.ShouldContain("<div class=\"c-nav__panel\" id=\"nav-panel-1\">");
        nav.ShouldContain("<p class=\"c-nav__intro\">Advice for leadership teams on strategy, risk, finance, operations and technology.</p>");
        nav.ShouldMatch("<p class=\"c-nav__overview\">\\s*<a href=\"/enterprise-advisory/\">Enterprise advisory overview</a>", "the item's own link, a landing page, is the panel's overview link");
        nav.ShouldContain("<p class=\"c-nav__group-heading\" id=\"nav-panel-1-group-1\">Industries</p>");
        nav.ShouldContain("<ul class=\"c-nav__group-list\" aria-labelledby=\"nav-panel-1-group-1\">");
        nav.ShouldContain("<p class=\"c-nav__close\"><a href=\"#site-nav\">Close Enterprise advisory</a></p>", customMessage: "without script, a panel opened as a fragment target can be put away");

        // Document links in the seed resolve to the sample site's pages, never to fixtures.
        foreach (var path in new[] { "/enterprise-advisory/financial-services/", "/workforce-solutions/talent-acquisition/", "/our-story/", "/leadership/", "/offices/", "/contact/" })
        {
            nav.ShouldContain($"href=\"{path}\"");
        }

        nav.ShouldNotContain("href=\"/fixture-", customMessage: "the navigation names no fixture, so nothing in it 404s where fixtures are not imported");
        nav.ShouldMatch("<span class=\"c-nav__link\">\\s*<a href=\"/sustainability/\">Sustainability</a>\\s*</span>", "a single page is a top-level item");
        nav.ShouldContain("<a class=\"c-nav__toggle\" href=\"#nav-panel-4\" data-nav-toggle>About</a>", customMessage: "a panel with no page of its own; panel ids follow the item's position");
        // The search form's submit button works without script; every other control starts as a link.
        nav[..nav.IndexOf("<form class=\"c-search-form\"", StringComparison.Ordinal)].ShouldNotContain("<button", customMessage: "buttons that do nothing without script are never served");
        nav.ShouldNotContain("aria-expanded", customMessage: "the module adds disclosure state only once it can honour it");
    }

    [Fact]
    public async Task The_navigation_item_that_holds_the_page_says_so()
    {
        // A seeded page in a panel's section: the panel's toggle is marked, and nothing else is.
        var section = Between(await GetAsync("/enterprise-advisory/financial-services/"), "<nav class=\"c-nav\"", "</nav>");
        section.ShouldContain("<a class=\"c-nav__toggle\" href=\"#nav-panel-1\" data-nav-toggle aria-current=\"true\">Enterprise advisory</a>");
        CountOf(section, "aria-current").ShouldBe(1);
        // The item's list item carries the class a theme styles the mark through (docs/themes.md); the panel's own links,
        // this page among them, never do.
        section.ShouldMatch("<li class=\"c-nav__item c-nav__item--current\">\\s*<a class=\"c-nav__toggle\" href=\"#nav-panel-1\" data-nav-toggle aria-current=\"true\">Enterprise advisory</a>");
        CountOf(section, "c-nav__item--current").ShouldBe(1);

        // A plain top-level item on its own page is the current page.
        var own = Between(await GetAsync("/sustainability/"), "<nav class=\"c-nav\"", "</nav>");
        own.ShouldMatch("<span class=\"c-nav__link\">\\s*<a href=\"/sustainability/\" aria-current=\"page\">Sustainability</a>");
        CountOf(own, "aria-current").ShouldBe(1);
        own.ShouldMatch("<li class=\"c-nav__item c-nav__item--current\">\\s*<span class=\"c-nav__link\">\\s*<a href=\"/sustainability/\" aria-current=\"page\">Sustainability</a>");
        CountOf(own, "c-nav__item--current").ShouldBe(1);

        // The site root holds every page, so on the home page nothing is current.
        var home = Between(await GetAsync("/"), "<nav class=\"c-nav\"", "</nav>");
        home.ShouldNotContain("aria-current");
        home.ShouldNotContain("c-nav__item--current");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task The_notice_is_in_the_header_landmark(string path)
    {
        var header = Between(await GetAsync(path), "<header class=\"c-header\"", "</header>");

        header.ShouldContain("<div class=\"c-notice\">");
        header.ShouldContain("This is a sample site. Every page holds synthetic content.");
        header.ShouldContain("<a href=\"/our-story/\">About this sample</a>", customMessage: "link text that says where it goes, not \"Read more\"");
    }

    [Fact]
    public async Task The_home_page_has_no_breadcrumbs()
    {
        var html = await GetAsync("/");

        html.ShouldNotContain("aria-label=\"Breadcrumb\"");
    }

    [Theory]
    [MemberData(nameof(PagesBelowTheRoot))]
    public async Task Pages_below_the_root_have_breadcrumbs_that_match_their_structured_data(string path)
    {
        var html = await GetAsync(path);

        var nav = Between(html, "<nav class=\"c-breadcrumbs\" aria-label=\"Breadcrumb\">", "</nav>");
        nav.ShouldContain("<ol class=\"c-breadcrumbs__list\">");
        var items = BreadcrumbItem().Matches(nav).ToList();
        items.Count.ShouldBe(2);
        items[0].Groups["href"].Value.ShouldBe("/");
        items[0].Groups["current"].Success.ShouldBeFalse();
        items[^1].Groups["href"].Value.ShouldBe(path);
        items[^1].Groups["current"].Success.ShouldBeTrue("the last item is the current page");
        CountOf(nav, "aria-current").ShouldBe(1);

        // The visible trail and the BreadcrumbList name the same pages in the same order.
        using var json = JsonDocument.Parse(JsonLd().Match(html).Groups["json"].Value);
        var trail = json.RootElement.GetProperty("@graph").EnumerateArray()
            .Single(node => StructuredDataTests.IsType(node, "WebPage"))
            .GetProperty("breadcrumb").GetProperty("itemListElement").EnumerateArray()
            .Select(item => (Name: item.GetProperty("name").GetString() ?? string.Empty, Path: new Uri(item.GetProperty("item").GetString()!).AbsolutePath))
            .ToList();
        trail.ShouldBe(items.Select(item => (Name: WebUtility.HtmlDecode(item.Groups["text"].Value), Path: item.Groups["href"].Value)).ToList());
    }

    [Fact]
    public async Task The_not_found_page_has_chrome_but_no_breadcrumbs()
    {
        using var response = await site.Web.GetAsync("/this-page-does-not-exist/", TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        html.ShouldContain("<nav class=\"c-nav\" id=\"site-nav\" aria-label=\"Main\">");
        html.ShouldNotContain("aria-label=\"Breadcrumb\"");
    }

    [Fact]
    public async Task The_settings_node_is_not_a_page()
    {
        using var response = await site.Web.GetAsync("/site-settings/", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound, "a node without a template is never served as a page");
    }

    private async Task<string> GetAsync(string path) => await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);

    private static string Between(string html, string start, string end)
    {
        var from = html.IndexOf(start, StringComparison.Ordinal);
        from.ShouldBeGreaterThanOrEqualTo(0, $"missing {start}");
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        to.ShouldBeGreaterThan(from, $"missing {end} after {start}");
        return html[from..(to + end.Length)];
    }

    private static int CountOf(string text, string value) => Regex.Count(text, Regex.Escape(value));

    [GeneratedRegex("<li class=\"c-breadcrumbs__item\"><a href=\"(?<href>[^\"]*)\"(?<current> aria-current=\"page\")?>(?<text>[^<]*)</a></li>")]
    private static partial Regex BreadcrumbItem();

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
