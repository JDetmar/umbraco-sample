using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Landing, service and industry pages through the real stack and its Examine index (TST-05, ARC-01): the landing
/// page's child grid, related pages (published, of the right type, never the page itself), key contacts, related
/// insights by picker, the related content list, the fixed order of the automatic sections after the editor's blocks,
/// and the landing page as a top-level navigation item.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class OfferingTests(SiteFixture site)
{
    private const string Landing = "/fixture-expertise/";
    private const string Manufacturing = "/fixture-expertise/manufacturing/";
    private const string RiskAdvisory = "/fixture-expertise/risk-advisory/";

    // ES-043: a bounded wait on an observable condition: the page lists its related insights once the index has them.
    private static readonly TimeSpan IndexDeadline = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task A_landing_page_lists_its_published_child_pages_after_its_blocks()
    {
        var main = MainOf(await site.Web.GetStringAsync(Landing, TestContext.Current.CancellationToken));

        main.IndexOf("<h2>How we work</h2>", StringComparison.Ordinal).ShouldBeLessThan(main.IndexOf("c-page-grid", StringComparison.Ordinal), "the grid follows the editor's blocks");
        main.ShouldContain("<h2 class=\"c-page-grid__heading\">Services and industries</h2>");
        TileTitle().Matches(main).Select(match => match.Groups["title"].Value).ShouldBe(
            ["Risk advisory", "Data services", "Project delivery", "Manufacturing", "Public sector", "Retail and consumer", "Our approach"],
            "published children in the editor's order; the unpublished service is left out");
        main.ShouldContain("<p class=\"c-page-card__summary\">Helps synthetic organisations find and reduce the risks in their plans.</p>");
        main.ShouldContain("<img class=\"c-page-card__image\"");

        var lastTile = main[main.IndexOf(">Our approach</a>", StringComparison.Ordinal)..];
        lastTile[..lastTile.IndexOf("</article>", StringComparison.Ordinal)].ShouldNotContain("c-page-card__summary", customMessage: "a child without a summary shows its title only");
    }

    [Fact]
    public async Task A_landing_page_is_a_top_level_navigation_item()
    {
        var html = await site.Web.GetStringAsync("/", TestContext.Current.CancellationToken);

        var header = html[..html.IndexOf("<main", StringComparison.Ordinal)];
        header.ShouldContain($"<a href=\"{Landing}\">Expertise</a>");
    }

    [Fact]
    public async Task Related_pages_are_published_pages_of_the_picked_type_and_never_the_page_itself()
    {
        var main = await WithInsightsAsync(Manufacturing, 3);

        Section(main, "Related services").ShouldBe(["Risk advisory", "Project delivery"], "the unpublished service and the landing page are left out");
        Section(main, "Related industries").ShouldBe(["Retail and consumer"], "the page itself is left out");
        main.ShouldNotContain("Unpublished service");
    }

    [Fact]
    public async Task Key_contacts_link_to_each_person_s_bio_with_their_job_title()
    {
        var main = await WithInsightsAsync(Manufacturing, 3);

        main.ShouldContain("<h2 class=\"c-contact-directory__heading\">Key contacts</h2>");
        main.ShouldContain("<p class=\"c-contact__name\"><a href=\"/people/jordan-example/\">Jordan Example</a></p>");
        main.ShouldContain("<p class=\"c-contact__role\">Chief Financial Officer</p>");
        main.ShouldContain("<li>Email: <a href=\"mailto:jordan@example.com\">jordan@example.com</a></li>");
    }

    [Fact]
    public async Task Related_insights_are_the_newest_three_articles_that_pick_the_page()
    {
        var manufacturing = await WithInsightsAsync(Manufacturing, 3);
        Section(manufacturing, "Related insights").ShouldBe(
            ["Podcast: small budgets, fast pages", "Webinar: keyboard testing in practice", "Case study: a faster listing page"],
            "four articles pick it: the newest three show, newest first");

        var risk = await WithInsightsAsync(RiskAdvisory, 2);
        Section(risk, "Related insights").ShouldBe(["Podcast: small budgets, fast pages", "Webinar: keyboard testing in practice"]);
    }

    [Fact]
    public async Task A_related_content_list_on_an_industry_page_lists_the_articles_that_pick_it()
    {
        var main = await WithInsightsAsync("/fixture-expertise/retail-and-consumer/", 1);

        var list = main[main.IndexOf("More on retail", StringComparison.Ordinal)..];
        list = list[..list.IndexOf("</section>", StringComparison.Ordinal)];
        list.ShouldContain("<a href=\"/fixture-articles/video-security-headers-explained/\">Video: security headers explained</a>");
    }

    [Fact]
    public async Task The_automatic_sections_follow_the_editor_s_blocks_in_their_fixed_order()
    {
        var main = await WithInsightsAsync(Manufacturing, 3);

        Heading().Matches(main).Where(match => match.Groups["level"].Value is "1" or "2").Select(match => match.Groups["text"].Value).ShouldBe(
            ["Manufacturing", "Areas of expertise", "What we offer", "Related services", "Related industries", "Key contacts", "Related insights"]);
    }

    [Fact]
    public async Task A_page_with_only_a_summary_adds_no_section()
    {
        // Once the index holds the articles that pick other pages, a page that no article picks has no insights.
        await WithInsightsAsync(Manufacturing, 3);
        var html = await site.Web.GetStringAsync("/fixture-expertise/project-delivery/", TestContext.Current.CancellationToken);

        var main = MainOf(html);
        Heading().Matches(main).Select(match => match.Groups["text"].Value).ShouldBe(["Project delivery"]);
        html.ShouldContain("<meta name=\"description\" content=\"Plans and runs synthetic projects from start to finish.\">", customMessage: "the summary is the meta description when the page has none");
    }

    /// <summary>Reads the page once it lists this many related insights, which come from the index.</summary>
    private async Task<string> WithInsightsAsync(string path, int insights)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(IndexDeadline);
        var seen = new List<string>();
        try
        {
            while (true)
            {
                var main = MainOf(await site.Web.GetStringAsync(path, deadline.Token));
                seen = Section(main, "Related insights");
                if (seen.Count == insights)
                {
                    return main;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"{path} did not list {insights} related insights within {IndexDeadline}; it last listed [{string.Join(", ", seen)}].");
        }
    }

    /// <summary>The linked titles in the section under this h2.</summary>
    private static List<string> Section(string main, string heading)
    {
        var start = main.IndexOf($">{heading}</h2>", StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        var section = main[start..];
        section = section[..section.IndexOf("</section>", StringComparison.Ordinal)];
        return [.. LinkedHeading().Matches(section).Select(match => match.Groups["title"].Value)];
    }

    private static string MainOf(string html)
    {
        var start = html.IndexOf("<main", StringComparison.Ordinal);
        return html[start..html.IndexOf("</main>", start, StringComparison.Ordinal)];
    }

    [GeneratedRegex("<h[23] class=\"c-page-card__title\"><a href=\"[^\"]+\">(?<title>[^<]+)</a></h[23]>")]
    private static partial Regex TileTitle();

    [GeneratedRegex("<h3 class=\"[^\"]+\"><a href=\"[^\"]+\">(?<title>[^<]+)</a></h3>")]
    private static partial Regex LinkedHeading();

    [GeneratedRegex("<h(?<level>[1-6])[^>]*>(?<text>[^<]*)</h[1-6]>")]
    private static partial Regex Heading();
}
