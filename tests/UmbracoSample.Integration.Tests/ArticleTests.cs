using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Articles, the article listing and the content list through the real stack and its Examine index (TST-05, TST-15,
/// ARC-08): paging, filters, canonical and robots, structured data and related articles, on the synthetic fixtures.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ArticleTests(SiteFixture site)
{
    private const string Listing = "/fixture-articles/";
    private const string Article = "/fixture-articles/designing-forms-everyone-can-finish/";

    /// <summary>Fifteen fixture articles; the index fills in the background after the first-boot import.</summary>
    private const int FixtureArticles = 15;

    // ES-043: a bounded wait on a condition, not a sleep: the listing is read until the index holds every fixture article.
    private static readonly TimeSpan IndexDeadline = TimeSpan.FromMinutes(2);

    [Fact]
    public async Task The_listing_shows_twelve_articles_a_page_newest_first_with_pagination()
    {
        var first = await ListingAsync(string.Empty);
        first.ShouldContain($"<p class=\"c-listing__count\">{FixtureArticles} articles, page 1 of 2</p>");
        var titles = CardTitle().Matches(first).Select(match => match.Groups["title"].Value).ToList();
        titles.Count.ShouldBe(12);
        titles[0].ShouldBe("Designing forms everyone can finish", "the newest article comes first");
        var dates = Dates().Matches(first).Select(match => DateOnly.Parse(match.Groups["date"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        dates.ShouldBe(dates.OrderDescending().ToList(), "newest first");

        first.ShouldMatch("<nav class=\"c-pagination\" aria-label=\"Pagination\">");
        first.ShouldContain("<a class=\"c-pagination__page\" href=\"/fixture-articles/\" aria-current=\"page\"><span class=\"visually-hidden\">Page </span>1</a>");
        first.ShouldContain("href=\"/fixture-articles/?page=2\" rel=\"next\"");
        first.ShouldNotContain("rel=\"prev\"");

        var second = await ListingAsync("?page=2");
        CardTitle().Count(second).ShouldBe(3);
        second.ShouldContain("aria-current=\"page\"><span class=\"visually-hidden\">Page </span>2</a>");
        second.ShouldContain("href=\"/fixture-articles/\" rel=\"prev\"");
    }

    [Theory]
    [InlineData("?type=news-release", 3)]
    [InlineData("?topic=performance", 5)]
    [InlineData("?year=2025", 5)]
    [InlineData("?type=insight&topic=content-design", 3)]
    [InlineData("?type=webinar&year=2025", 0)]
    public async Task Filters_narrow_the_listing_and_keep_their_state(string query, int count)
    {
        var html = await ListingAsync(query);

        html.ShouldContain($"<p class=\"c-listing__count\">{(count == 1 ? "1 article" : $"{count} articles")}</p>");
        CardTitle().Count(html).ShouldBe(Math.Min(count, 12));
        foreach (var value in query.TrimStart('?').Split('&').Select(pair => pair.Split('=')[1]))
        {
            html.ShouldContain($"<option value=\"{value}\" selected=\"selected\">", customMessage: "the form keeps the chosen filter");
        }

        if (count == 0)
        {
            html.ShouldContain("<p class=\"c-listing__empty\">No articles match these filters.");
        }
    }

    [Theory]
    [InlineData("?type=blog")]
    [InlineData("?topic=%25")]
    [InlineData("?topic=%E0%A4%A")]
    [InlineData("?year=1999")]
    [InlineData("?year=２０２５")]
    [InlineData("?page=0")]
    [InlineData("?page=-3")]
    [InlineData("?page=abc")]
    [InlineData("?page=99999999999")]
    [InlineData("?TYPE=NEWS-RELEASE")]
    public async Task Unknown_or_malformed_parameters_are_ignored(string query)
    {
        using var response = await site.Web.GetAsync(Listing + query, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        html.ShouldNotContain("selected=\"selected\"", Case.Sensitive, "nothing the listing does not offer is selected");
    }

    [Fact]
    public async Task A_repeated_parameter_uses_its_first_value_only()
    {
        (await ListingAsync("?type=news-release&type=insight")).ShouldContain("<p class=\"c-listing__count\">3 articles</p>");
        (await ListingAsync("?type=blog&type=insight")).ShouldContain($"<p class=\"c-listing__count\">{FixtureArticles} articles, page 1 of 2</p>", customMessage: "an unknown first value is ignored, not replaced by the second");
    }

    [Fact]
    public async Task A_page_past_the_end_shows_the_last_page()
    {
        var html = await ListingAsync("?page=99");

        html.ShouldContain($"{FixtureArticles} articles, page 2 of 2");
        CardTitle().Count(html).ShouldBe(3);
    }

    [Theory]
    [InlineData("?type=news-release")]
    [InlineData("?topic=performance&page=2")]
    [InlineData("?year=2025")]
    public async Task Filtered_addresses_are_not_indexed_and_name_the_unfiltered_first_page(string query)
    {
        var html = await ListingAsync(query);

        html.ShouldContain("<meta name=\"robots\" content=\"noindex,follow\">");
        html.ShouldMatch("<link rel=\"canonical\" href=\"https?://[^\"]+/fixture-articles/\">");
    }

    [Theory]
    [InlineData("", "/fixture-articles/")]
    [InlineData("?page=1", "/fixture-articles/")]
    [InlineData("?page=2", "/fixture-articles/?page=2")]
    [InlineData("?page=99", "/fixture-articles/?page=2")]
    [InlineData("?page=abc", "/fixture-articles/")]
    [InlineData("?page=0", "/fixture-articles/")]
    [InlineData("?type=blog&page=2", "/fixture-articles/?page=2")]
    public async Task Unfiltered_pages_are_indexed_and_their_own_canonical_page(string query, string canonical)
    {
        var html = await ListingAsync(query);

        html.ShouldNotContain("name=\"robots\"");
        html.ShouldMatch($"<link rel=\"canonical\" href=\"https?://[^\"/]+{Regex.Escape(canonical)}\">");
    }

    [Fact]
    public async Task The_filter_form_works_without_script()
    {
        var html = await ListingAsync(string.Empty);

        html.ShouldContain("<form class=\"c-filters\" method=\"get\" action=\"/fixture-articles/\" aria-label=\"Filter articles\">");
        html.ShouldContain("<label class=\"c-filters__label\" for=\"filter-type\">Type</label>");
        html.ShouldContain("<select class=\"c-filters__select\" id=\"filter-topic\" name=\"topic\">");
        html.ShouldContain("<option value=\"2026\">2026</option>");
        html.ShouldContain("<button class=\"c-filters__submit\" type=\"submit\">Show articles</button>");
    }

    [Fact]
    public async Task An_article_shows_its_type_date_author_topics_disclaimer_and_plain_share_links()
    {
        await ListingAsync(string.Empty);
        var html = await site.Web.GetStringAsync(Article, TestContext.Current.CancellationToken);

        html.ShouldContain("<p class=\"c-article__type\">Insight</p>");
        html.ShouldContain("<h1 class=\"c-article__title\">Designing forms everyone can finish</h1>");
        html.ShouldContain("<time datetime=\"2026-11-02\">2 November 2026</time>");
        html.ShouldContain("<span class=\"c-article__author\">Pat Example</span>");
        html.ShouldContain("<a href=\"/fixture-articles/?topic=accessibility\">Accessibility</a>");
        html.ShouldContain("This article has its own disclaimer. It is synthetic.");
        html.ShouldContain("href=\"mailto:?subject=Designing%20forms%20everyone%20can%20finish&amp;body=http");
        html.ShouldContain("target=\"_blank\" rel=\"noopener noreferrer\">LinkedIn<span class=\"visually-hidden\"> (opens in a new tab)</span>");
        html.ShouldContain("<meta name=\"description\" content=\"A synthetic summary of", customMessage: "the summary is the meta description");
    }

    [Fact]
    public async Task An_article_without_its_own_disclaimer_shows_none_when_the_site_has_no_default()
    {
        var html = await site.Web.GetStringAsync("/fixture-articles/november-newsletter/", TestContext.Current.CancellationToken);

        html.ShouldNotContain("c-article__disclaimer");
    }

    [Fact]
    public async Task Video_and_podcast_articles_link_out_and_embed_nothing()
    {
        var html = await site.Web.GetStringAsync("/fixture-articles/podcast-small-budgets-fast-pages/", TestContext.Current.CancellationToken);

        html.ShouldContain("<p class=\"c-article__media\">");
        html.ShouldContain("href=\"https://example.com/podcast\" target=\"_blank\"");
        html.ShouldNotContain("<iframe");
        html.ShouldNotContain("<audio");
    }

    [Fact]
    public async Task An_article_is_described_as_an_article_from_what_its_page_shows()
    {
        var html = await site.Web.GetStringAsync(Article, TestContext.Current.CancellationToken);

        using var json = JsonDocument.Parse(JsonLd().Match(html).Groups["json"].Value);
        var article = json.RootElement.GetProperty("@graph").EnumerateArray().Single(node => StructuredDataTests.IsType(node, "Article"));
        article.GetProperty("headline").GetString().ShouldBe("Designing forms everyone can finish");
        article.GetProperty("datePublished").GetString().ShouldBe("2026-11-02");
        article.GetProperty("author").GetProperty("name").GetString().ShouldBe("Pat Example");
        article.GetProperty("publisher").GetProperty("name").GetString().ShouldBe("Example Advisory Group");
        article.GetProperty("image").GetString()!.ShouldContain("/media/fixtures/hero-with-alt.png");

        var noImage = await site.Web.GetStringAsync("/fixture-articles/november-newsletter/", TestContext.Current.CancellationToken);
        using var other = JsonDocument.Parse(JsonLd().Match(noImage).Groups["json"].Value);
        var plain = other.RootElement.GetProperty("@graph").EnumerateArray().Single(node => StructuredDataTests.IsType(node, "Article"));
        plain.TryGetProperty("image", out _).ShouldBeFalse();
        plain.TryGetProperty("author", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Related_articles_share_a_topic_and_leave_the_page_out()
    {
        await ListingAsync(string.Empty);
        var html = await ReadUntilAsync(Article, page => CardTitle3().Count(page) == 3);

        var related = html[html.IndexOf("<section class=\"c-content-list\">", StringComparison.Ordinal)..];
        related.ShouldContain("<h2 class=\"c-content-list__heading\"");
        var titles = CardTitle3().Matches(related).Select(match => match.Groups["title"].Value).ToList();
        titles.Count.ShouldBe(3);
        titles.ShouldNotContain("Designing forms everyone can finish");
        titles[0].ShouldBe("Sample site passes its accessibility checks", "newest first among articles about accessibility or content design");
    }

    [Fact]
    public async Task Content_lists_on_the_fixtures_show_the_latest_and_the_picked_articles()
    {
        await ListingAsync(string.Empty);
        var maximal = await ReadUntilAsync("/fixture-maximal/", html => html.Contains(">Picked articles</h2>", StringComparison.Ordinal));
        var minimal = await ReadUntilAsync("/fixture-minimal/", html => CardTitle3().Count(html) == 3);

        var news = maximal[maximal.IndexOf(">Latest news releases</h2>", StringComparison.Ordinal)..];
        CardTitle3().Matches(news[..news.IndexOf("</section>", StringComparison.Ordinal)]).Select(match => match.Groups["title"].Value)
            .ShouldBe(["Sample site passes its accessibility checks", "Sample site adds structured data"]);

        var picked = maximal[maximal.IndexOf(">Picked articles</h2>", StringComparison.Ordinal)..];
        picked = picked[..picked.IndexOf("</section>", StringComparison.Ordinal)];
        picked.ShouldContain("<ul class=\"c-content-list__list\">");
        picked.IndexOf("Case study: a faster listing page", StringComparison.Ordinal)
            .ShouldBeLessThan(picked.IndexOf("Designing forms everyone can finish", StringComparison.Ordinal), "picked items keep the editor's order");

        CardTitle3().Count(minimal).ShouldBe(3, "the minimal content list shows the latest three");
    }

    [Theory]
    [InlineData("/taxonomy/")]
    [InlineData("/taxonomy/accessibility/")]
    public async Task Taxonomy_nodes_are_not_pages(string path)
    {
        using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>Reads the listing once the index holds every fixture article, then the listing with the query.</summary>
    private async Task<string> ListingAsync(string query)
    {
        var all = await ReadUntilAsync(Listing, html => html.Contains($"<p class=\"c-listing__count\">{FixtureArticles} articles", StringComparison.Ordinal));
        return query.Length == 0 ? all : await site.Web.GetStringAsync(Listing + query, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads a page until it shows what the test expects, within <see cref="IndexDeadline"/>. The index is filled in the
    /// background after the first-boot import, so a page that lists articles is eventually complete; the test asserts
    /// on the same response it waited for, so nothing can change between the wait and the assertion.
    /// </summary>
    private async Task<string> ReadUntilAsync(string path, Func<string, bool> ready)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(IndexDeadline);
        string html;
        while (!ready(html = await site.Web.GetStringAsync(path, deadline.Token)))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), deadline.Token);
        }

        return html;
    }

    [GeneratedRegex("<h2 class=\"c-article-card__title\"><a href=\"[^\"]+\">(?<title>[^<]+)</a></h2>")]
    private static partial Regex CardTitle();

    [GeneratedRegex("<h3 class=\"c-article-card__title\"><a href=\"[^\"]+\">(?<title>[^<]+)</a></h3>")]
    private static partial Regex CardTitle3();

    [GeneratedRegex("<p class=\"c-article-card__date\"><time datetime=\"(?<date>[0-9-]+)\">")]
    private static partial Regex Dates();

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
