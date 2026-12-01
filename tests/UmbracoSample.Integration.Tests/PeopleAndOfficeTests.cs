using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// People, leadership and offices through the real stack and its Examine index (TST-05, TST-15, ARC-08): the
/// leadership tabs before script, bio and office structured data, the office finder's filters, hostile input,
/// canonical and robots, grouping and the empty state, article authors and contact panel offices.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class PeopleAndOfficeTests(SiteFixture site)
{
    private const string Finder = "/fixture-offices/";
    private const string Bio = "/people/alex-example/";
    private const int FixtureOffices = 12;

    // ES-043: a bounded wait on an observable condition: the finder lists every fixture office once the index has them.
    private static readonly TimeSpan IndexDeadline = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task Leadership_with_two_groups_renders_as_links_to_headed_panels_before_script()
    {
        var html = await site.Web.GetStringAsync("/fixture-leadership/", TestContext.Current.CancellationToken);

        html.ShouldContain("<section class=\"c-tabs c-leadership\" data-tabs>");
        var panels = PanelLink().Matches(html).Select(match => match.Groups["id"].Value).ToList();
        panels.Count.ShouldBe(2);
        html.ShouldContain($"<a class=\"c-tabs__tab\" href=\"#{panels[0]}\" id=\"{panels[0]}-tab\">Executive team</a>");
        html.ShouldContain($"<h2 class=\"c-tabs__panel-heading\" id=\"{panels[1]}-title\">Board</h2>");
        html.ShouldNotContain("role=\"tab", customMessage: "the tabs roles come from the module");

        var names = PersonName().Matches(html).Select(match => match.Groups["name"].Value).ToList();
        names.Count.ShouldBe(12);
        names.Take(3).ShouldBe(["Alex Example", "Sam Sample", "Jordan Example"], "people keep the editor's order");
        html.ShouldContain("<h3 class=\"c-person-card__name\"><a href=\"/people/alex-example/\">Alex Example</a></h3>");
        html.ShouldContain("<p class=\"c-person-card__job\">Chief Executive</p>");
    }

    [Fact]
    public async Task Leadership_with_one_group_is_a_plain_list()
    {
        var html = await site.Web.GetStringAsync("/fixture-leadership-single/", TestContext.Current.CancellationToken);

        html.ShouldNotContain("data-tabs");
        html.ShouldContain("<h2 class=\"c-leadership__heading\">Board</h2>");
        PersonName().Count(html).ShouldBe(3);
    }

    [Fact]
    public async Task A_bio_page_shows_the_person_and_describes_them_from_what_it_shows()
    {
        var html = await site.Web.GetStringAsync(Bio, TestContext.Current.CancellationToken);

        html.ShouldContain("<h1 class=\"c-person__name\">Alex Example</h1>");
        html.ShouldContain("<p class=\"c-person__job\">Chief Executive</p>");
        html.ShouldContain("<li>Email: <a href=\"mailto:alex@example.com\">alex@example.com</a></li>");
        html.ShouldContain("<a href=\"/offices/example-city-office/\">Example City office</a>");
        html.ShouldContain("<h2>Background</h2>");
        html.ShouldNotContain("<meta name=\"robots\"", customMessage: "bio pages are indexed");

        var person = Node(html, "Person");
        person.GetProperty("name").GetString().ShouldBe("Alex Example");
        person.GetProperty("jobTitle").GetString().ShouldBe("Chief Executive");
        person.GetProperty("worksFor").GetProperty("name").GetString().ShouldBe("Example Advisory Group");
        person.GetProperty("email").GetString().ShouldBe("alex@example.com");
        person.GetProperty("image").GetString()!.ShouldContain("/media/sample/v2/portrait-01.png");
    }

    [Fact]
    public async Task Breadcrumbs_and_their_structured_data_leave_out_folders_that_are_not_pages()
    {
        var html = await site.Web.GetStringAsync(Bio, TestContext.Current.CancellationToken);

        var crumbs = html[html.IndexOf("aria-label=\"Breadcrumb\"", StringComparison.Ordinal)..];
        crumbs = crumbs[..crumbs.IndexOf("</nav>", StringComparison.Ordinal)];
        crumbs.ShouldNotContain("href=\"/people/\"");
        Regex.Count(crumbs, "<li class=\"c-breadcrumbs__item\">").ShouldBe(2);
        html.ShouldNotContain("\"name\":\"People\"");
    }

    [Theory]
    [InlineData("/people/")]
    [InlineData("/taxonomy/north/")]
    public async Task People_folders_and_regions_are_not_pages(string path)
    {
        using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_office_page_shows_its_address_and_describes_it_as_a_local_business()
    {
        var html = await site.Web.GetStringAsync("/fixture-offices/northbridge-office/", TestContext.Current.CancellationToken);

        html.ShouldContain("<p class=\"c-office__region\">North</p>");
        html.ShouldMatch("<address class=\"c-office-address\">\\s*<span class=\"c-office-address__line\">10 Example Street</span>\\s*<span class=\"c-office-address__line\">Suite 100</span>\\s*<span class=\"c-office-address__line\">Northbridge, North County <span class=\"c-office-address__postcode\">NB1 2AA</span></span>\\s*<span class=\"c-office-address__line\">Exampleland</span>");
        html.ShouldContain("href=\"https://example.com/directions/1\" target=\"_blank\" rel=\"noopener noreferrer\">Directions");
        html.ShouldNotContain("<iframe");

        var office = Node(html, "LocalBusiness");
        office.GetProperty("name").GetString().ShouldBe("Northbridge office");
        office.GetProperty("telephone").GetString().ShouldBe("+44 20 7946 0101");
        var address = office.GetProperty("address");
        address.GetProperty("streetAddress").GetString().ShouldBe("10 Example Street, Suite 100");
        address.GetProperty("addressLocality").GetString().ShouldBe("Northbridge");
        address.GetProperty("postalCode").GetString().ShouldBe("NB1 2AA");
        address.GetProperty("addressCountry").GetString().ShouldBe("Exampleland");
    }

    [Fact]
    public async Task The_finder_groups_every_office_by_region_in_taxonomy_order_and_is_indexed()
    {
        var html = await FinderAsync(string.Empty);

        html.ShouldContain($"<p class=\"c-listing__count\">{FixtureOffices} offices</p>");
        GroupHeading().Matches(html).Select(match => match.Groups["region"].Value).ShouldBe(["North", "South", "East", "West"]);
        OfficeName().Count(html).ShouldBe(FixtureOffices);
        var north = html[html.IndexOf(">North</h2>", StringComparison.Ordinal)..html.IndexOf(">South</h2>", StringComparison.Ordinal)];
        OfficeName().Matches(north).Select(match => match.Groups["name"].Value).ShouldBe(["Northbridge Harbour office", "Northbridge office", "Upper Fellwick office"], "sorted by name within a region");
        html.ShouldNotContain("name=\"robots\"");
        html.ShouldMatch("<link rel=\"canonical\" href=\"https?://[^\"/]+/fixture-offices/\">");
    }

    [Theory]
    [InlineData("?region=north", 3)]
    [InlineData("?q=northbridge", 2)]
    [InlineData("?q=NB1", 1)]
    [InlineData("?q=nb", 2)]
    [InlineData("?q=pc73dd", 1)]
    [InlineData("?region=east&q=eastford", 2)]
    [InlineData("?region=west&q=eastford", 0)]
    [InlineData("?q=Port+Calloway", 1)]
    public async Task Filters_narrow_the_offices_and_are_not_indexed(string query, int count)
    {
        var html = await FinderAsync(query);

        html.ShouldContain($"<p class=\"c-listing__count\">{(count == 1 ? "1 office" : $"{count} offices")}</p>");
        OfficeName().Count(html).ShouldBe(count);
        html.ShouldContain("<meta name=\"robots\" content=\"noindex,follow\">");
        html.ShouldMatch("<link rel=\"canonical\" href=\"https?://[^\"/]+/fixture-offices/\">");
        if (count == 0)
        {
            html.ShouldContain("<p class=\"c-listing__empty\">No offices match.");
        }
    }

    [Theory]
    [InlineData("?q=%22*%3A*%22", 0)]
    [InlineData("?q=*", 0)]
    [InlineData("?q=north*+OR+south*", 0)]
    [InlineData("?q=nb~2", 1)]
    [InlineData("?q=title%3A(a+%7C%7C+b)", 0)]
    [InlineData("?q=%5C%5C", 0)]
    [InlineData("?q=)%5B%7B", 0)]
    [InlineData("?q=%E0%A4%A", 0)]
    [InlineData("?region=north%22+OR+%22", FixtureOffices)]
    // Syntax only separates plain tokens, matched as word prefixes: "*:*" leaves no token, so nothing matches; "nb~2"
    // is the tokens "nb" and "2", which only NB1 2AA has, not a fuzzy match; "north* OR south*" needs the word "or" too;
    // a malformed escape decodes to a stray "%A", the token "a", which no office has.
    public async Task Query_syntax_in_the_text_is_never_a_query(string query, int count)
    {
        await FinderAsync(string.Empty);
        using var response = await site.Web.GetAsync(Finder + query, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        OfficeName().Count(html).ShouldBe(count);
        if (query.Contains("q=", StringComparison.Ordinal))
        {
            html.ShouldContain("<meta name=\"robots\" content=\"noindex,follow\">", customMessage: "any text is a filter");
        }
    }

    [Fact]
    public async Task Text_with_nothing_to_search_for_says_so_instead_of_listing_every_office()
    {
        var html = await FinderAsync("?q=%E6%9D%B1%E4%BA%AC");

        html.ShouldContain("<p class=\"c-listing__count\">0 offices</p>");
        html.ShouldContain("Enter a city or postal code using letters or digits");
        html.ShouldContain("<a class=\"c-filters__clear\"");
    }

    [Fact]
    public async Task Very_long_text_is_cut_and_shown_back_safely()
    {
        var html = await FinderAsync("?q=" + new string('a', 5000) + "%3Cscript%3E");

        html.ShouldNotContain("<script>");
        var value = Regex.Match(html, "id=\"filter-place\" name=\"q\" type=\"search\" value=\"(?<value>[^\"]*)\"").Groups["value"].Value;
        value.Length.ShouldBe(Domain.Offices.OfficeFinderQuery.MaxTextLength);
        html.ShouldContain("<p class=\"c-listing__count\">0 offices</p>");
    }

    [Fact]
    public async Task A_picked_author_links_the_byline_and_the_structured_data_to_their_bio()
    {
        var html = await site.Web.GetStringAsync("/fixture-articles/sample-site-passes-its-accessibility-checks/", TestContext.Current.CancellationToken);

        html.ShouldContain("<span class=\"c-article__author\"><a href=\"/people/sam-sample/\">Sam Sample</a></span>");
        var author = Node(html, "Article").GetProperty("author");
        author.GetProperty("name").GetString().ShouldBe("Sam Sample");
        author.GetProperty("url").GetString()!.ShouldEndWith("/people/sam-sample/");
    }

    [Fact]
    public async Task A_contact_panel_shows_its_picked_office()
    {
        var html = await site.Web.GetStringAsync("/fixture-maximal/", TestContext.Current.CancellationToken);

        var panel = html[html.IndexOf("<section class=\"c-contact-panel\">", StringComparison.Ordinal)..];
        panel = panel[..panel.IndexOf("</section>", StringComparison.Ordinal)];
        panel.ShouldContain("<p class=\"c-contact__name\">Sam Sample</p>", customMessage: "the named contact still shows");
        panel.ShouldContain("<a href=\"/fixture-offices/northbridge-office/\">Northbridge office</a>");
        panel.ShouldContain("<span class=\"c-office-address__line\">Exampleland</span>");
    }

    /// <summary>Reads the finder once the index holds every fixture office, then the finder with the query.</summary>
    private async Task<string> FinderAsync(string query)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(IndexDeadline);
        string html;
        while (!(html = await site.Web.GetStringAsync(Finder, deadline.Token)).Contains($"<p class=\"c-listing__count\">{FixtureOffices} offices</p>", StringComparison.Ordinal))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), deadline.Token);
        }

        return query.Length == 0 ? html : await site.Web.GetStringAsync(Finder + query, TestContext.Current.CancellationToken);
    }

    private static JsonElement Node(string html, string type)
    {
        using var json = JsonDocument.Parse(JsonLd().Match(html).Groups["json"].Value);
        return json.RootElement.GetProperty("@graph").EnumerateArray().Single(node => StructuredDataTests.IsType(node, type)).Clone();
    }

    [GeneratedRegex("<a class=\"c-tabs__tab\" href=\"#(?<id>[^\"]+)\"")]
    private static partial Regex PanelLink();

    [GeneratedRegex("<h3 class=\"c-person-card__name\"><a href=\"[^\"]+\">(?<name>[^<]+)</a></h3>")]
    private static partial Regex PersonName();

    [GeneratedRegex("<h2 class=\"c-office-group__heading\">(?<region>[^<]+)</h2>")]
    private static partial Regex GroupHeading();

    [GeneratedRegex("<h3 class=\"c-office-card__name\"><a href=\"[^\"]+\">(?<name>[^<]+)</a></h3>")]
    private static partial Regex OfficeName();

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
