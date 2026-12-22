using System.Net;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Site search through the real stack and its Examine index (TST-05, TST-15, ES-026): body text indexed from blocks,
/// accent folding, exclusions, ranking, paging edges, hostile and echoed input, robots and canonical, and the header form.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class SearchTests(SiteFixture site)
{
    private const string Search = "/search/";
    private const string TitlePage = "/fixture-search-title/";
    private const string BodyPage = "/fixture-search-body/";

    // ES-043: a bounded wait on an observable condition: the search finds a fixture page once the index has it.
    private static readonly TimeSpan IndexDeadline = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task The_header_has_a_plain_get_form_to_the_site_s_search_page()
    {
        var html = await site.Web.GetStringAsync("/", TestContext.Current.CancellationToken);

        var header = html[..html.IndexOf("<main", StringComparison.Ordinal)];
        header.ShouldContain("<form class=\"c-search-form\" action=\"/search/\" method=\"get\" role=\"search\" aria-label=\"Site\">");
        header.ShouldContain("<label class=\"visually-hidden\" for=\"site-search\">Search this site</label>");
        header.ShouldContain("<input class=\"c-search-form__input\" id=\"site-search\" type=\"search\" name=\"q\" maxlength=\"100\" autocomplete=\"off\">");
        header.ShouldContain("<button class=\"c-search-form__submit\" type=\"submit\">Search</button>");
    }

    [Theory]
    [InlineData("pulsar", "card titles")]
    [InlineData("magnetar", "card text")]
    [InlineData("quasar", "accordion items")]
    [InlineData("nebula", "tab text")]
    [InlineData("field", "rich text headings")]
    public async Task Text_inside_blocks_is_searchable(string word, string where)
    {
        var titles = Titles(await SearchAsync($"?q={word}", BodyPage));

        titles.ShouldContain("Search fixture with body text", customMessage: where);
    }

    [Theory]
    [InlineData("lodz")]
    [InlineData("%C5%81%C3%B3d%C5%BA")]
    [InlineData("cafe")]
    [InlineData("CAF%C3%89")]
    public async Task Accented_and_plain_spellings_find_the_same_page(string query) =>
        Titles(await SearchAsync($"?q={query}", BodyPage)).ShouldBe(["Search fixture with body text"]);

    [Theory]
    [InlineData("zeph")]
    [InlineData("ZEPHY")]
    [InlineData("zephyr%20plan")]
    public async Task A_word_matches_the_start_of_a_page_word(string query) =>
        Titles(await SearchAsync($"?q={query}", TitlePage)).ShouldBe(["Zephyr planning guide", "Search fixture with body text"]);

    [Fact]
    public async Task A_title_match_ranks_above_a_body_match()
    {
        var titles = Titles(await SearchAsync("?q=zephyr", TitlePage));

        titles.ShouldBe(["Zephyr planning guide", "Search fixture with body text"]);
    }

    [Theory]
    [InlineData("guardrails", "Site settings", "the site settings have no template")]
    [InlineData("accessibility", "Accessibility", "a topic has no template")]
    [InlineData("taxonomy", "Taxonomy", "the taxonomy folder has no template")]
    [InlineData("asked", "Page not found", "the not-found page is never a result")]
    [InlineData("empty", "Component fixture: empty", "the empty fixture is hidden from search by its editor")]
    [InlineData("search", "Search", "the search page never lists itself")]
    public async Task Pages_that_are_not_for_search_are_never_results(string word, string title, string reason)
    {
        // The index holds the fixtures by now, so a page that is not listed was left out, not missed.
        var html = await SearchAsync($"?q={word}", null);

        Titles(html).ShouldNotContain(title, reason);
        Hrefs(html).ShouldNotContain(Search, reason);
        Hrefs(html).ShouldNotContain("/fixture-empty/", reason);
    }

    [Theory]
    [InlineData("", "1", "Showing 1–10 of")]
    [InlineData("&page=2", "2", "Showing 11–20 of")]
    [InlineData("&page=0", "1", "Showing 1–10 of")]
    [InlineData("&page=abc", "1", "Showing 1–10 of")]
    [InlineData("&page=-1", "1", "Showing 1–10 of")]
    [InlineData("&page=99999", "last", "Showing ")]
    public async Task Pages_are_ten_results_and_a_bad_page_is_a_real_page(string page, string current, string showing)
    {
        var html = await SearchAsync($"?q=synthetic{page}", null);

        html.ShouldContain($"<p class=\"c-listing__count\">{showing}");
        ResultTitle().Count(html).ShouldBeInRange(1, 10);
        var marked = CurrentPage().Match(html).Groups["page"].Value;
        if (current == "last")
        {
            html.ShouldNotContain("rel=\"next\"", customMessage: "a page past the end shows the last page");
            var pages = PageNumber().Matches(html).Select(match => int.Parse(match.Groups["page"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
            marked.ShouldBe(pages.Max().ToString(System.Globalization.CultureInfo.InvariantCulture), "a page past the end shows the last page");
            ResultTitle().Count(html).ShouldBeInRange(1, 10);
        }
        else
        {
            marked.ShouldBe(current);
        }
    }

    [Fact]
    public async Task Pagination_links_keep_the_query_and_mark_the_current_page()
    {
        var html = await SearchAsync("?q=synthetic&page=2", null);

        html.ShouldContain("<a class=\"c-pagination__step\" href=\"/search/?q=synthetic\" rel=\"prev\">");
        html.ShouldContain("<a class=\"c-pagination__step\" href=\"/search/?q=synthetic&amp;page=3\" rel=\"next\">");
        html.ShouldContain("<a class=\"c-pagination__page\" href=\"/search/?q=synthetic&amp;page=2\" aria-current=\"page\">");
    }

    [Fact]
    public async Task The_echoed_query_is_encoded()
    {
        var html = await SearchAsync("?q=%3Cscript%3Ealert(%22x%22)%3C%2Fscript%3E%20'zephyr'", null);

        html.ShouldNotContain("<script>alert");
        html.ShouldContain("value=\"&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &#x27;zephyr&#x27;\"");
        html.ShouldContain("for “&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &#x27;zephyr&#x27;”");
    }

    [Theory]
    [InlineData("?q=*")]
    [InlineData("?q=%22%22%20()")]
    [InlineData("?q=%E6%9D%B1%E4%BA%AC")]
    public async Task Text_with_nothing_to_search_for_asks_for_words_instead_of_listing_every_page(string query)
    {
        var html = await site.Web.GetStringAsync(Search + query, TestContext.Current.CancellationToken);

        html.ShouldContain("Enter a word to search for, using letters or digits.");
        ResultTitle().Count(html).ShouldBe(0);
    }

    [Fact]
    public async Task The_bare_search_page_prompts_for_words()
    {
        var html = await site.Web.GetStringAsync(Search, TestContext.Current.CancellationToken);

        html.ShouldContain("Enter a word or two to search this site.");
        ResultTitle().Count(html).ShouldBe(0);
    }

    [Theory]
    [InlineData("?q=\"*:*\"")]
    [InlineData("?q=zephyr%20OR%20*")]
    [InlineData("?q=title:zephyr%5E9")]
    [InlineData("?q=zeph~2")]
    [InlineData("?q=%E0%A4%A")]
    [InlineData("?q=a&q=b&page=2&page=3")]
    public async Task Query_syntax_is_never_a_query_and_never_an_error(string query)
    {
        using var response = await site.Web.GetAsync(Search + query, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Titles(html).Count.ShouldBeLessThanOrEqualTo(10);
    }

    [Fact]
    public async Task Very_long_text_is_cut_and_still_searches()
    {
        var html = await SearchAsync("?q=zephyr" + new string('x', 5_000), null);

        var value = SearchValue().Match(html).Groups["value"].Value;
        value.Length.ShouldBe(Domain.Search.SearchQuery.MaxTextLength);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?q=zephyr")]
    [InlineData("?q=zephyr&page=2")]
    public async Task Search_pages_are_not_indexed_and_name_the_bare_search_page(string query)
    {
        var html = await site.Web.GetStringAsync(Search + query, TestContext.Current.CancellationToken);

        html.ShouldContain("<meta name=\"robots\" content=\"noindex,follow\">");
        CanonicalLink().Match(html).Groups["href"].Value.ShouldEndWith(Search);
    }

    [Fact]
    public async Task A_result_shows_its_type_its_summary_and_an_article_s_date()
    {
        var html = await SearchAsync("?q=newsletter", "/fixture-articles/november-newsletter/");

        html.ShouldContain("<p class=\"c-search-result__type\">Newsletter</p>");
        html.ShouldContain("<h2 class=\"c-search-result__title\"><a href=\"/fixture-articles/november-newsletter/\">November newsletter</a></h2>");
        html.ShouldContain("<p class=\"c-search-result__date\"><time datetime=\"2026-10-01\">1 October 2026</time>");

        var body = await SearchAsync("?q=magnetar", BodyPage);
        body.ShouldContain("<p class=\"c-search-result__type\">Page</p>");
        body.ShouldContain("<p class=\"c-search-result__text\">Field notes Notes on zephyr planning", customMessage: "without a summary, the start of the body is the excerpt");
    }

    [Fact]
    public async Task No_results_suggests_what_to_try()
    {
        var html = await SearchAsync("?q=zzyzx", null);

        html.ShouldContain("No results for “zzyzx”.");
        html.ShouldContain("<h2 class=\"c-search__suggestions-heading\">Suggestions</h2>");
        html.ShouldContain("Check the spelling of your words.");
        html.ShouldContain("Browse a section:");
    }

    /// <summary>
    /// Both hosts limit searches per client on Umbraco's own route for the search page (docs/components/search.md,
    /// Limits): one client's searches past the limit get 429 and are not cached, while its bare search page still
    /// loads. The client is a random address behind this run's Front Door ID, so no other test shares its window. Every
    /// request shares a deadline of one window, started before the client's first search, so the counts cannot span a reset.
    /// </summary>
    [Theory]
    [InlineData("web", null)]
    [InlineData("multisite", "site-a.localhost")]
    public async Task Searches_past_the_limit_from_one_client_are_refused(string host, string? hostname)
    {
        var client = host == "web" ? site.Web : site.MultiSite;
        var address = $"10.{Random.Shared.Next(0, 256)}.{Random.Shared.Next(0, 256)}.{Random.Shared.Next(1, 255)}";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(SiteFixture.SearchWindow);

        for (var i = 0; i < SiteFixture.SearchPermitLimit; i++)
        {
            using var allowed = await SendAsync(client, hostname, address, Search + "?q=zzyzx", deadline.Token);
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK, $"search {i + 1} on {host}");
        }

        using var refused = await SendAsync(client, hostname, address, Search + "?q=zzyzx", deadline.Token);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests, host);
        refused.Headers.CacheControl!.NoStore.ShouldBeTrue();

        using var bare = await SendAsync(client, hostname, address, Search, deadline.Token);
        bare.StatusCode.ShouldBe(HttpStatusCode.OK, "the bare search page is never limited");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string? hostname, string address, string path, CancellationToken deadline)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (hostname is not null)
        {
            request.Headers.Host = hostname;
        }

        request.Headers.Add("X-Azure-FDID", site.FrontDoorId);
        request.Headers.Add("X-Azure-ClientIP", address);
        try
        {
            return await client.SendAsync(request, deadline);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The searches took longer than one rate-limit window ({SiteFixture.SearchWindow}), so the counts would no longer be in one window.");
        }
    }

    /// <summary>
    /// Reads the search once the index holds the fixtures: first until <paramref name="expected"/> is a result (when
    /// given), then the query itself.
    /// </summary>
    private async Task<string> SearchAsync(string query, string? expected)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(IndexDeadline);
        var ready = "?q=zephyr";
        var last = string.Empty;
        try
        {
            while (!(last = await site.Web.GetStringAsync(Search + ready, deadline.Token)).Contains($"href=\"{TitlePage}\"", StringComparison.Ordinal)
                || (expected is not null && !(last = await site.Web.GetStringAsync(Search + query, deadline.Token)).Contains($"href=\"{expected}\"", StringComparison.Ordinal)))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The search for {query} did not list {expected ?? TitlePage} within {IndexDeadline}; it last listed [{string.Join(", ", Titles(last))}].");
        }

        return await site.Web.GetStringAsync(Search + query, TestContext.Current.CancellationToken);
    }

    private static List<string> Titles(string html) => [.. ResultTitle().Matches(html).Select(match => WebUtility.HtmlDecode(match.Groups["title"].Value))];

    private static List<string> Hrefs(string html) => [.. ResultTitle().Matches(html).Select(match => match.Groups["href"].Value)];

    [GeneratedRegex("<h2 class=\"c-search-result__title\"><a href=\"(?<href>[^\"]+)\">(?<title>[^<]+)</a></h2>")]
    private static partial Regex ResultTitle();

    [GeneratedRegex("aria-current=\"page\"><span class=\"visually-hidden\">Page </span>(?<page>[0-9]+)</a>")]
    private static partial Regex CurrentPage();

    [GeneratedRegex("<span class=\"visually-hidden\">Page </span>(?<page>[0-9]+)</a>")]
    private static partial Regex PageNumber();

    [GeneratedRegex("id=\"search-query\" type=\"search\" name=\"q\" value=\"(?<value>[^\"]*)\"")]
    private static partial Regex SearchValue();

    [GeneratedRegex("<link rel=\"canonical\" href=\"(?<href>[^\"]+)\">")]
    private static partial Regex CanonicalLink();
}
