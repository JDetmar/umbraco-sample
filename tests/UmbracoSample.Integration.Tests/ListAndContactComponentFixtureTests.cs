using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The feature list, steps, downloads, data table, contact panel, contact directory and logo strip components on the
/// seeded fixtures, through the real stack (TST-05).
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ListAndContactComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task Feature_lists_render_both_layouts_with_the_right_heading_levels()
    {
        var maximal = await MainAsync("/fixture-maximal/");
        var minimal = await MainAsync("/fixture-minimal/");

        maximal.ShouldContain("<section class=\"c-feature-list\">");
        maximal.ShouldContain("<section class=\"c-feature-list c-feature-list--grid\">");
        CountOf(maximal, "<h3 class=\"c-feature__heading\">").ShouldBe(7);
        maximal.ShouldContain("An external feature page<span class=\"visually-hidden\"> (opens in a new tab)</span>");
        CountOf(minimal, "<h2 class=\"c-feature__heading\">").ShouldBe(2, "without a list heading, item headings are level 2");
    }

    [Fact]
    public async Task Steps_are_an_ordered_list_with_level_three_titles()
    {
        var main = await MainAsync("/fixture-maximal/");

        var list = Section(main, "<ol class=\"c-steps__list\">", "</ol>");
        CountOf(list, "<li class=\"c-step\">").ShouldBe(3);
        list.ShouldContain("<h3 class=\"c-step__title\">Choose a component</h3>");
    }

    [Fact]
    public async Task Downloads_link_each_file_with_its_type_and_size()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldMatch("<a href=\"/media/fixtures/annual-report.pdf\">Fixture annual report</a>\\s*<span class=\"c-download__details\">\\(PDF, 664 bytes\\)</span>");
        main.ShouldMatch("<a href=\"/media/fixtures/figures.xlsx\">Fixture figures</a>\\s*<span class=\"c-download__details\">\\(XLSX, 2.4 KB\\)</span>");
        main.ShouldMatch("<a href=\"/media/fixtures/notes.txt\">Fixture notes</a>\\s*<span class=\"c-download__details\">\\(TXT, 512 bytes\\)</span>");

        // The files are seed media (docs/seed-media.md), so every link leads to a real file.
        foreach (var path in new[] { "/media/fixtures/annual-report.pdf", "/media/fixtures/figures.xlsx", "/media/fixtures/notes.txt" })
        {
            using var file = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
            file.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, path);
        }

        var minimal = await MainAsync("/fixture-minimal/");
        CountOf(minimal, "<li class=\"c-download\">").ShouldBe(1);
    }

    [Fact]
    public async Task Data_table_has_a_caption_column_headers_and_a_named_focusable_scroll_region()
    {
        var main = await MainAsync("/fixture-maximal/");

        var region = DataTableRegion().Match(main);
        region.Success.ShouldBeTrue();
        var captionId = region.Groups["id"].Value;
        main.ShouldContain($"<caption class=\"c-table__caption\" id=\"{captionId}\">Maximal table with a wide set of columns</caption>");
        CountOf(main, "<th scope=\"col\">").ShouldBe(6);
        main.ShouldContain("<td>A | inside a cell</td>");
        main.ShouldNotContain("A table whose rows are wider than its header is not shown");
        CountOf(main, "<div class=\"c-table\">").ShouldBe(1);

        var minimal = await MainAsync("/fixture-minimal/");
        CountOf(minimal, "<div class=\"c-table\">").ShouldBe(1);
        CountOf(minimal, "<th scope=\"col\">").ShouldBe(2);
    }

    [Fact]
    public async Task Contact_panel_and_directory_link_only_usable_email_addresses_and_numbers()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldContain("<p class=\"c-contact__name\">Sam Sample</p>");
        main.ShouldContain("<li>Email: <a href=\"mailto:sam@example.com\">sam@example.com</a></li>");
        main.ShouldContain("<li>Phone: <a href=\"tel:&#x2B;4402079460000\">&#x2B;44 (0)20 7946 0000</a></li>");
        main.ShouldContain("<h3 class=\"c-contact-group__heading\">First team</h3>");
        main.ShouldContain("<li>Phone: <a href=\"tel:5550101\">555-0101</a></li>");
        main.ShouldContain("<p class=\"c-contact__name\">Morgan Example</p>");
        main.ShouldNotContain("not an email");
        main.ShouldNotContain("call me");

        var minimal = await MainAsync("/fixture-minimal/");
        minimal.ShouldContain("<h2 class=\"c-contact-panel__heading\">Minimal contact panel</h2>");
        Section(minimal, "<section class=\"c-contact-panel\">", "</section>").ShouldNotContain("c-contact__name");
    }

    [Fact]
    public async Task Logo_strip_names_each_logo_and_can_hide_its_heading_on_screen()
    {
        var maximal = await MainAsync("/fixture-maximal/");
        var strip = Section(maximal, "<section class=\"c-logo-strip\">", "</section>");

        strip.ShouldContain("<h2 class=\"visually-hidden\">Maximal logo strip</h2>");
        CountOf(strip, "<li class=\"c-logo-strip__item\">").ShouldBe(3, "the logo without alt text is left out");
        strip.ShouldContain("logo-1.png?width=320", customMessage: "logos are requested at logo size");
        strip.ShouldMatch("<a href=\"https://example.com/one\" target=\"_blank\" rel=\"noopener noreferrer\"><img class=\"c-logo-strip__image\" src=\"[^\"]*\" alt=\"Sample Partner One\"[^>]*><span class=\"visually-hidden\"> \\(opens in a new tab\\)</span></a>");
        (await MainAsync("/fixture-minimal/")).ShouldContain("<h2 class=\"c-logo-strip__heading\">Minimal logo strip</h2>");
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
        return html[from..(html.IndexOf(end, from, StringComparison.Ordinal) + end.Length)];
    }

    private static int CountOf(string text, string value) => Regex.Count(text, Regex.Escape(value));

    [GeneratedRegex("<div class=\"c-table__scroll\" tabindex=\"0\" role=\"region\" aria-labelledby=\"(?<id>t-[0-9a-f]{32}-caption)\">")]
    private static partial Regex DataTableRegion();
}
