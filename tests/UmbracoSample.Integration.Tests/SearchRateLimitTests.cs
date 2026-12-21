using System.Diagnostics;
using System.Net;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Site search's per-client limit through Umbraco's real content route on both hosts (ES-026, ES-045, ES-006; DEV-021;
/// docs/components/search.md). Each test is a client of its own, named through the run's Front Door headers, so its
/// window starts at its first search and the other tests' searches never count against it. Umbraco's default routing
/// settings let an <c>altTemplate</c> query pick a page's template, so the resolved template decides, not the page's
/// type. The test proves, all inside one window, that another page rendered with the search template runs the search
/// while the client has permits and so counts, that every search up to the limit is served, that the next is refused
/// with 429 and never cached, that the other page with the search template is then refused too, and that the search
/// page rendered with another template and the bare search page are still rendered.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SearchRateLimitTests(SiteFixture site)
{
    // A word no page has, so each search is as cheap as one can be.
    private const string Search = "/search/?q=zzyzx";

    // The home page rendered with the search results template, and the search page rendered with a content page's.
    private const string HomeAsSearch = "/?q=zzyzx&altTemplate=SearchResults";
    private const string SearchAsContentPage = "/search/?q=zzyzx&altTemplate=ContentPage";

    // What only the search results view renders (SearchResults.cshtml): its own search form, and the block it shows
    // once it has searched and found nothing.
    private const string SearchForm = "aria-label=\"New search\"";
    private const string SearchedAndFoundNothing = "class=\"c-search__none\"";

    // The search page's seeded title (on the flagship and each multi-site site), which the content page template renders
    // as its heading: no other seeded page has it.
    private const string SearchPageHeading = "<h1>Search</h1>";

    private const int Batch = 10;

    [Fact]
    public Task The_flagship_refuses_a_client_s_search_over_the_limit() => RefusesOverTheLimit(site.Web, host: null);

    [Fact]
    public Task The_multi_site_host_refuses_a_client_s_search_over_the_limit() => RefusesOverTheLimit(site.MultiSite, "site-a.localhost");

    private async Task RefusesOverTheLimit(HttpClient client, string? host)
    {
        var clientIp = $"198.51.100.{Random.Shared.Next(1, 255)}";

        // The window starts at the client's first search, after the clock and this deadline did, so neither is too
        // generous: a run that cannot finish every request inside one window stops and says so, rather than proving
        // nothing. Every request below, the ones after the refusal included, is sent inside it.
        var clock = Stopwatch.StartNew();
        using var window = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        window.CancelAfter(SiteFixture.SearchWindow);
        try
        {
            // The client's first search: the home page with the search template runs the search, so it spends a permit.
            using (var homeAsSearch = await SendAsync(client, host, clientIp, HomeAsSearch, window.Token))
            {
                homeAsSearch.StatusCode.ShouldBe(HttpStatusCode.OK, "another page rendered with the search template is served while the client has permits");
                var body = await homeAsSearch.Content.ReadAsStringAsync(window.Token);
                body.ShouldContain(SearchForm, customMessage: "the home page with the search template renders the search view");
                body.ShouldContain(SearchedAndFoundNothing, customMessage: "the home page with the search template runs the search");
            }

            for (var sent = 1; sent < SiteFixture.SearchPermitLimit; sent += Batch)
            {
                var batch = await Task.WhenAll(Enumerable.Range(0, Math.Min(Batch, SiteFixture.SearchPermitLimit - sent))
                    .Select(_ => StatusAsync(client, host, clientIp, Search, window.Token)));
                batch.ShouldAllBe(status => status == HttpStatusCode.OK, $"a search before the limit was refused (after {sent} searches)");
            }

            using (var over = await SendAsync(client, host, clientIp, Search, window.Token))
            {
                over.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
                over.Headers.CacheControl!.NoStore.ShouldBeTrue();
            }

            (await StatusAsync(client, host, clientIp, HomeAsSearch, window.Token))
                .ShouldBe(HttpStatusCode.TooManyRequests, "another page rendered with the search template searches, so it is refused over the limit");

            using (var searchAsContentPage = await SendAsync(client, host, clientIp, SearchAsContentPage, window.Token))
            {
                searchAsContentPage.StatusCode.ShouldBe(HttpStatusCode.OK, "the search page rendered with another template does not search, so it is served over the limit");
                var body = await searchAsContentPage.Content.ReadAsStringAsync(window.Token);
                body.ShouldContain(SearchPageHeading, customMessage: "the search page with the content page template renders the search page itself (its seeded title as the heading)");
                body.ShouldNotContain(SearchForm, customMessage: "the search page with the content page template renders the content page view, not the search view");
                body.ShouldNotContain(SearchedAndFoundNothing, customMessage: "the search page with the content page template does not search");
            }

            using (var bare = await SendAsync(client, host, clientIp, "/search/", window.Token))
            {
                bare.StatusCode.ShouldBe(HttpStatusCode.OK, "the bare search page is never limited");
                (await bare.Content.ReadAsStringAsync(window.Token)).ShouldContain(SearchForm, customMessage: "the bare search page renders the search view");
            }
        }
        catch (OperationCanceledException) when (window.IsCancellationRequested && !TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The {SiteFixture.SearchPermitLimit + 4} requests outlasted one window ({SiteFixture.SearchWindow}), so this run proves nothing about the limit.");
        }

        clock.Elapsed.ShouldBeLessThan(SiteFixture.SearchWindow, "the requests outlasted one window, so this run proves nothing about the limit");
    }

    private async Task<HttpStatusCode> StatusAsync(HttpClient client, string? host, string clientIp, string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(client, host, clientIp, path, cancellationToken);
        return response.StatusCode;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string? host, string clientIp, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        request.Headers.Add("X-Azure-FDID", site.FrontDoorId);
        request.Headers.Add("X-Azure-ClientIP", clientIp);
        return await client.SendAsync(request, cancellationToken);
    }
}
