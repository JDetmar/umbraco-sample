using System.Text.Json;
using AngleSharp.Dom;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The accordion, tabs and in-page navigation on the seeded fixtures, as the server renders them (before any script),
/// and the FAQPage structured data from an accordion in FAQ mode (TST-05, ARC-08). Each check reads inside the
/// component it names (<see cref="RenderedPage"/>).
/// </summary>
[Trait("Category", "Integration")]
public sealed class InteractiveComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task Accordion_items_are_native_details_with_a_heading_in_the_summary()
    {
        var maximal = await site.Web.MainAsync("/fixture-maximal/");
        var minimal = await site.Web.MainAsync("/fixture-minimal/");

        var faq = maximal.Component("c-accordion", "Frequently asked questions");
        faq.HasAttribute("data-accordion").ShouldBeTrue("the module finds the accordion by this attribute");
        faq.One(".c-accordion__heading").Tag().ShouldBe("h2");
        var items = faq.All("details.c-accordion__item");
        items.Count.ShouldBe(3);
        items.Select(item => item.GetAttribute("name")).Distinct().ShouldHaveSingleItem().ShouldNotBeNull()
            .ShouldMatch(DetailsName, "one open at a time shares one details name");
        items.ShouldAllBe(item => !item.HasAttribute("open"), "every item starts closed");
        var title = items[0].One("summary.c-accordion__summary > h3.c-accordion__title");
        title.Text().ShouldBe("What is this page?");

        var several = maximal.Component("c-accordion", "Accordion with several open");
        var independent = several.All("details.c-accordion__item");
        independent.Count.ShouldBe(2);
        independent.ShouldAllBe(item => !item.HasAttribute("name"), "several may open: no details name");
        several.All("summary > .c-accordion__title").Select(heading => (heading.Tag(), heading.Text()))
            .ShouldBe([("h3", "First open item"), ("h3", "Second open item")]);

        var minimalTitle = minimal.Only("c-accordion").One("summary > .c-accordion__title");
        minimalTitle.Tag().ShouldBe("h2", "without an accordion heading, summaries are level 2");
        minimalTitle.Text().ShouldBe("Minimal accordion item");
    }

    [Fact]
    public async Task Tabs_render_as_links_to_headed_panels_before_any_script()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");
        var tabs = main.Component("c-tabs", "Maximal tabs");

        tabs.HasAttribute("data-tabs").ShouldBeTrue("the module finds the tabs by this attribute");
        var links = tabs.All("a.c-tabs__tab");
        links.Select(link => link.Text()).ShouldBe(["Overview", "Details", "Reference"]);
        foreach (var link in links)
        {
            var id = FragmentTarget(link);
            id.ShouldMatch(PanelId);
            var panel = tabs.One($"section.c-tabs__panel[id='{id}']");
            panel.GetAttribute("aria-labelledby").ShouldBe($"{id}-title");
            var heading = panel.One($"[id='{id}-title']");
            heading.Tag().ShouldBe("h3");
            heading.ClassName.ShouldBe("c-tabs__panel-heading");
            heading.Text().ShouldBe(link.Text(), "the panel is headed with its tab's name");
        }

        tabs.All("[role^='tab']").ShouldBeEmpty("the tabs roles are added by the module, only when it can honour them");
        tabs.All("[aria-selected]").ShouldBeEmpty();
        (await site.Web.MainAsync("/fixture-minimal/")).Only("c-tabs").All(".c-tabs__panel-heading").Select(heading => (heading.Tag(), heading.Text()))
            .ShouldBe([("h2", "Minimal tab one"), ("h2", "Minimal tab two")], "without a tabs heading, panel headings are level 2");
    }

    [Fact]
    public async Task In_page_navigation_links_to_each_visible_block_heading_on_the_page()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var nav = main.Only("c-in-page-nav");
        nav.Tag().ShouldBe("nav");
        var title = nav.One(".c-in-page-nav__title");
        title.Text().ShouldBe("On this page");
        title.Id.ShouldNotBeNull().ShouldMatch(NavTitleId);
        nav.GetAttribute("aria-labelledby").ShouldBe(title.Id, "the navigation is named by its title");

        var targets = nav.All("a").Select(FragmentTarget).ToList();
        targets.Count.ShouldBeGreaterThanOrEqualTo(10);
        targets.Distinct().Count().ShouldBe(targets.Count, "every target id is unique");
        foreach (var id in targets)
        {
            var heading = main.One($"[id='{id}']");
            heading.Tag().ShouldBe("h2", $"{id} is a block heading");
            heading.GetAttribute("tabindex").ShouldBe("-1", $"{id} takes focus when followed");
        }

        targets.ShouldContain("section-maximal-card-grid");
        targets.ShouldContain("section-frequently-asked-questions");
        nav.Text().ShouldNotContain("Maximal logo strip", customMessage: "a heading hidden on screen is not a target");
        var heroes = main.Components("c-hero");
        heroes.ShouldNotBeEmpty();
        var firstHero = heroes[0];
        nav.CompareDocumentPosition(firstHero).HasFlag(DocumentPositions.Following).ShouldBeTrue("the navigation comes before the blocks it lists");

        (await site.Web.MainAsync("/fixture-minimal/")).All("h2[tabindex]").ShouldBeEmpty("without an in-page navigation, headings get no ids");
    }

    [Fact]
    public async Task An_accordion_in_faq_mode_makes_the_page_an_faq_page_from_what_it_shows()
    {
        var page = await site.Web.DocumentAsync("/fixture-maximal/");

        using var json = JsonDocument.Parse(page.QuerySelector("script[type='application/ld+json']").ShouldNotBeNull().TextContent);
        var faqPage = json.RootElement.GetProperty("@graph").EnumerateArray().Single(node => StructuredDataTests.IsType(node, "FAQPage"));
        StructuredDataTests.IsType(faqPage, "WebPage").ShouldBeTrue();
        var questions = faqPage.GetProperty("mainEntity").EnumerateArray().ToList();
        questions.Select(q => q.GetProperty("name").GetString()).ShouldBe(["What is this page?", "Is the content real?", "Where is the source?"], "only the FAQ-mode accordion counts");
        questions[1].GetProperty("acceptedAnswer").GetProperty("text").GetString().ShouldBe("No. Every word on this page is synthetic, written for tests.");

        var minimal = await site.Web.GetStringAsync("/fixture-minimal/", TestContext.Current.CancellationToken);
        minimal.ShouldNotContain("FAQPage");
    }

    private const string DetailsName = "^a-[0-9a-f]{32}$";

    private const string PanelId = "^tab-[0-9a-f]{8}-[1-3]$";

    private const string NavTitleId = "^in-page-nav-[0-9a-f]{32}$";

    /// <summary>The id a link points to on the same page; fails when the link is not a fragment link.</summary>
    private static string FragmentTarget(IElement link)
    {
        var href = link.GetAttribute("href").ShouldNotBeNull(link.OuterHtml);
        href.ShouldStartWith("#", customMessage: "the link stays on the page, so it works before any script");
        return href[1..];
    }
}
