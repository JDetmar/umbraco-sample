using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The feature list, steps, downloads, data table, contact panel, contact directory and logo strip components on the
/// seeded fixtures, through the real stack (TST-05). Each check reads inside the component it names (<see cref="RenderedPage"/>).
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ListAndContactComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task Feature_lists_render_both_layouts_with_the_right_heading_levels()
    {
        var maximal = await site.Web.MainAsync("/fixture-maximal/");
        var minimal = await site.Web.MainAsync("/fixture-minimal/");

        var stacked = maximal.Component("c-feature-list", "Maximal stacked feature list");
        var grid = maximal.Component("c-feature-list", "Maximal grid feature list");
        stacked.Tag().ShouldBe("section");
        stacked.ClassList.ShouldBe(["c-feature-list"]);
        grid.ClassList.ShouldBe(["c-feature-list", "c-feature-list--grid"]);
        ItemHeadingTags(stacked).ShouldBe(["h3", "h3", "h3"]);
        ItemHeadingTags(grid).ShouldBe(["h3", "h3", "h3", "h3"]);
        stacked.All(".c-feature__link a").Select(link => link.Text()).ShouldContain("An external feature page (opens in a new tab)");
        ItemHeadingTags(minimal.Only("c-feature-list")).ShouldBe(["h2", "h2"], "without a list heading, item headings are level 2");
    }

    [Fact]
    public async Task Steps_are_an_ordered_list_with_level_three_titles()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var list = main.Component("c-steps", "Maximal steps").One("ol.c-steps__list");
        list.Children.Select(step => $"{step.Tag()}.{step.ClassName}").ShouldBe(["li.c-step", "li.c-step", "li.c-step"]);
        list.Children.Select(step => step.One(".c-step__title")).Select(title => (title.Tag(), title.Text())).ShouldBe(
        [
            ("h3", "Choose a component"),
            ("h3", "Fill in the fields"),
            ("h3", "Preview and publish"),
        ]);
    }

    [Fact]
    public async Task Downloads_link_each_file_with_its_type_and_size()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var files = main.Component("c-downloads", "Maximal downloads").All("li.c-download")
            .Select(item => (item.One("a").GetAttribute("href"), item.One("a").Text(), item.One(".c-download__details").Text()))
            .ToList();
        files.ShouldBe(
        [
            ("/media/fixtures/annual-report.pdf", "Fixture annual report", "(PDF, 664 bytes)"),
            ("/media/fixtures/figures.xlsx", "Fixture figures", "(XLSX, 2.4 KB)"),
            ("/media/fixtures/notes.txt", "Fixture notes", "(TXT, 512 bytes)"),
        ]);

        // The files are seed media (docs/seed-media.md), so every link leads to a real file.
        foreach (var (path, _, _) in files)
        {
            using var file = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
            file.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, path);
        }

        var minimal = await site.Web.MainAsync("/fixture-minimal/");
        minimal.Only("c-downloads").All("li.c-download").Count.ShouldBe(1);
    }

    [Fact]
    public async Task Data_table_has_a_caption_column_headers_and_a_named_focusable_scroll_region()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var table = main.Only("c-table");
        table.Tag().ShouldBe("div");
        var region = table.One(".c-table__scroll");
        region.GetAttribute("tabindex").ShouldBe("0");
        region.GetAttribute("role").ShouldBe("region");
        var captionId = region.GetAttribute("aria-labelledby").ShouldNotBeNull();
        captionId.ShouldMatch("^t-[0-9a-f]{32}-caption$");
        var caption = region.One("table > caption.c-table__caption");
        caption.Id.ShouldBe(captionId, "the region is named by the table's caption");
        caption.Text().ShouldBe("Maximal table with a wide set of columns");
        table.All("thead th[scope='col']").Count.ShouldBe(6);
        table.All("td").Select(cell => cell.Text()).ShouldContain("A | inside a cell");
        main.Text().ShouldNotContain("A table whose rows are wider than its header is not shown");

        var minimal = (await site.Web.MainAsync("/fixture-minimal/")).Only("c-table");
        minimal.All("thead th[scope='col']").Count.ShouldBe(2);
    }

    [Fact]
    public async Task Contact_panel_and_directory_link_only_usable_email_addresses_and_numbers()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var person = main.Component("c-contact-panel", "Maximal contact panel").One("div.c-contact");
        person.One(".c-contact__name").Text().ShouldBe("Sam Sample");
        Methods(person).ShouldBe(
        [
            ("Email: sam@example.com", "mailto:sam@example.com"),
            ("Phone: +44 (0)20 7946 0000", "tel:+4402079460000"),
        ]);

        var groups = main.Component("c-contact-directory", "Maximal contact directory").All(".c-contact-group");
        groups.Count.ShouldBe(2);
        groups.Select(group => (group.One(".c-contact-group__heading").Tag(), group.One(".c-contact-group__heading").Text()))
            .ShouldBe([("h3", "First team"), ("h3", "Second team")]);
        Names(groups[0]).ShouldBe(["Jordan Example", "Riley Example", "Casey Example"]);
        Names(groups[1]).ShouldBe(["Morgan Example"]);
        var firstTeam = groups[0].All("li.c-contact");
        firstTeam.Count.ShouldBe(3);
        Methods(firstTeam[1]).ShouldBe([("Phone: 555-0101", "tel:5550101")], "a contact with only a number lists only the number, unformatted numbers included");
        groups[1].All(".c-contact__methods").ShouldBeEmpty("a contact whose address and number are both unusable has no list");
        main.Text().ShouldNotContain("not an email");
        main.Text().ShouldNotContain("call me");

        var minimal = (await site.Web.MainAsync("/fixture-minimal/")).Component("c-contact-panel", "Minimal contact panel");
        minimal.One(".c-contact-panel__heading").Tag().ShouldBe("h2");
        minimal.All(".c-contact__name").ShouldBeEmpty();
    }

    [Fact]
    public async Task Logo_strip_names_each_logo_and_can_hide_its_heading_on_screen()
    {
        var maximal = await site.Web.MainAsync("/fixture-maximal/");
        var strip = maximal.Component("c-logo-strip", "Maximal logo strip");

        strip.One("h2").ClassList.ShouldBe(["visually-hidden"]);
        var items = strip.All("li.c-logo-strip__item");
        items.Count.ShouldBe(3, "the logo without alt text is left out");
        items.Select(item => item.One("img.c-logo-strip__image").GetAttribute("src") ?? string.Empty)
            .ShouldAllBe(src => LogoSize().IsMatch(src), "logos are requested at logo size");
        strip.All("picture").ShouldBeEmpty("a logo is not a photograph, so it keeps a plain img in its own format");

        var external = items[0].One("a");
        external.GetAttribute("href").ShouldBe("https://example.com/one");
        external.GetAttribute("target").ShouldBe("_blank");
        external.GetAttribute("rel").ShouldBe("noopener noreferrer");
        external.One("img").GetAttribute("alt").ShouldBe("Sample Partner One", "the logo's alt text is the link's name");
        external.One(".visually-hidden").Text().ShouldBe("(opens in a new tab)");

        var internalLink = items[1].One("a");
        internalLink.GetAttribute("href").ShouldBe("/fixture-minimal/");
        internalLink.HasAttribute("target").ShouldBeFalse();
        internalLink.One("img").GetAttribute("alt").ShouldBe("Sample Partner Two");
        items[2].All("a").ShouldBeEmpty("a logo without a link is a plain image");
        items[2].One("img").GetAttribute("alt").ShouldBe("Sample Partner Three");

        var minimal = (await site.Web.MainAsync("/fixture-minimal/")).Component("c-logo-strip", "Minimal logo strip");
        minimal.One("h2").ClassList.ShouldBe(["c-logo-strip__heading"]);
    }

    private static IEnumerable<string> ItemHeadingTags(IElement list) => list.All(".c-feature__heading").Select(heading => heading.Tag());

    private static IEnumerable<string> Names(IElement group) => group.All(".c-contact__name").Select(name => name.Text());

    private static IEnumerable<(string Text, string? Href)> Methods(IElement contact) =>
        contact.All(".c-contact__methods > li").Select(method => (method.Text(), method.One("a").GetAttribute("href")));

    [GeneratedRegex("[?&]width=320(&|$)")]
    private static partial Regex LogoSize();
}
