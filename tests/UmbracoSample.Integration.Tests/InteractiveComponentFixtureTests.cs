using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The accordion, tabs and in-page navigation on the seeded fixtures, as the server renders them (before any script),
/// and the FAQPage structured data from an accordion in FAQ mode (TST-05, ARC-08).
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class InteractiveComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task Accordion_items_are_native_details_with_a_heading_in_the_summary()
    {
        var maximal = await MainAsync("/fixture-maximal/");
        var minimal = await MainAsync("/fixture-minimal/");

        var faq = Section(maximal, "<section class=\"c-accordion\" data-accordion>", "</section>");
        faq.ShouldMatch("<h2 class=\"c-accordion__heading\"[^>]*>Frequently asked questions</h2>");
        var names = DetailsName().Matches(faq).Select(match => match.Groups["name"].Value).Distinct().ToList();
        names.ShouldHaveSingleItem().ShouldMatch("^a-[0-9a-f]{32}$", "one open at a time shares one details name");
        CountOf(faq, "<details class=\"c-accordion__item\"").ShouldBe(3);
        faq.ShouldMatch("<summary class=\"c-accordion__summary\">\\s*<h3 class=\"c-accordion__title\">What is this page\\?</h3>\\s*</summary>");
        faq.ShouldNotContain(" open", customMessage: "every item starts closed");

        maximal.ShouldMatch("<details class=\"c-accordion__item\">\\s*<summary class=\"c-accordion__summary\">\\s*<h3 class=\"c-accordion__title\">First open item</h3>", "several may open: no details name");
        minimal.ShouldMatch("<h2 class=\"c-accordion__title\">Minimal accordion item</h2>", "without an accordion heading, summaries are level 2");
    }

    [Fact]
    public async Task Tabs_render_as_links_to_headed_panels_before_any_script()
    {
        var main = await MainAsync("/fixture-maximal/");
        var tabs = Section(main, "<section class=\"c-tabs\" data-tabs>", "</div>\n</section>");

        var ids = PanelLink().Matches(tabs).Select(match => match.Groups["id"].Value).ToList();
        ids.Count.ShouldBe(3);
        ids.ShouldAllBe(id => Regex.IsMatch(id, "^tab-[0-9a-f]{8}-[1-3]$"));
        foreach (var id in ids)
        {
            tabs.ShouldContain($"<section class=\"c-tabs__panel\" id=\"{id}\" aria-labelledby=\"{id}-title\">");
            tabs.ShouldContain($"<h3 class=\"c-tabs__panel-heading\" id=\"{id}-title\">");
        }

        tabs.ShouldNotContain("role=\"tab", customMessage: "the tabs roles are added by the module, only when it can honour them");
        tabs.ShouldNotContain("aria-selected");
        (await MainAsync("/fixture-minimal/")).ShouldContain("<h2 class=\"c-tabs__panel-heading\"");
    }

    [Fact]
    public async Task In_page_navigation_links_to_each_visible_block_heading_on_the_page()
    {
        var main = await MainAsync("/fixture-maximal/");

        var nav = Section(main, "<nav class=\"c-in-page-nav\"", "</nav>");
        nav.ShouldMatch("^<nav class=\"c-in-page-nav\" aria-labelledby=\"(?<id>in-page-nav-[0-9a-f]{32})\">\\s*<p class=\"c-in-page-nav__title\" id=\"\\k<id>\">On this page</p>");
        var targets = NavLink().Matches(nav).Select(match => match.Groups["id"].Value).ToList();
        targets.Count.ShouldBeGreaterThanOrEqualTo(10);
        targets.Distinct().Count().ShouldBe(targets.Count, "every target id is unique");
        foreach (var id in targets)
        {
            CountOf(main, $"id=\"{id}\" tabindex=\"-1\"").ShouldBe(1, $"{id} is one focusable heading");
        }

        nav.ShouldContain("href=\"#section-maximal-card-grid\"");
        nav.ShouldContain("href=\"#section-frequently-asked-questions\"");
        nav.ShouldNotContain("Maximal logo strip", customMessage: "a heading hidden on screen is not a target");
        main.IndexOf("c-in-page-nav", StringComparison.Ordinal).ShouldBeLessThan(main.IndexOf("c-hero", StringComparison.Ordinal));

        Regex.IsMatch(await MainAsync("/fixture-minimal/"), "<h2[^>]*tabindex=").ShouldBeFalse("without an in-page navigation, headings get no ids");
    }

    [Fact]
    public async Task An_accordion_in_faq_mode_makes_the_page_an_faq_page_from_what_it_shows()
    {
        var html = await site.Web.GetStringAsync("/fixture-maximal/", TestContext.Current.CancellationToken);

        using var json = JsonDocument.Parse(JsonLd().Match(html).Groups["json"].Value);
        var page = json.RootElement.GetProperty("@graph").EnumerateArray().Single(node => StructuredDataTests.IsType(node, "FAQPage"));
        StructuredDataTests.IsType(page, "WebPage").ShouldBeTrue();
        var questions = page.GetProperty("mainEntity").EnumerateArray().ToList();
        questions.Select(q => q.GetProperty("name").GetString()).ShouldBe(["What is this page?", "Is the content real?", "Where is the source?"], "only the FAQ-mode accordion counts");
        questions[1].GetProperty("acceptedAnswer").GetProperty("text").GetString().ShouldBe("No. Every word on this page is synthetic, written for tests.");

        var minimal = await site.Web.GetStringAsync("/fixture-minimal/", TestContext.Current.CancellationToken);
        minimal.ShouldNotContain("FAQPage");
    }

    private async Task<string> MainAsync(string path)
    {
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);
        var start = html.IndexOf("<main", StringComparison.Ordinal);
        var end = html.IndexOf("</main>", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        return html[start..end];
    }

    private static string Section(string html, string start, string end)
    {
        var from = html.IndexOf(start, StringComparison.Ordinal);
        from.ShouldBeGreaterThanOrEqualTo(0, $"missing {start}");
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        to.ShouldBeGreaterThan(from, $"missing {end}");
        return html[from..(to + end.Length)];
    }

    private static int CountOf(string text, string value) => Regex.Count(text, Regex.Escape(value));

    [GeneratedRegex("<details class=\"c-accordion__item\" name=\"(?<name>[^\"]+)\"")]
    private static partial Regex DetailsName();

    [GeneratedRegex("<a class=\"c-tabs__tab\" href=\"#(?<id>[^\"]+)\"")]
    private static partial Regex PanelLink();

    [GeneratedRegex("<a href=\"#(?<id>[^\"]+)\">")]
    private static partial Regex NavLink();

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
