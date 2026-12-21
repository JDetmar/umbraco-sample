using System.Diagnostics;
using System.Net;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Site search's per-client limit through Umbraco's real content route on both hosts (ES-026, ES-045, ES-006; DEV-021;
/// docs/components/search.md). Each test is a client of its own, named through the run's Front Door headers, so its
/// window starts at its first search and the other tests' searches never count against it. It proves that every search
/// up to the limit is served, the next is refused with 429 and never cached, and the bare page is still served.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SearchRateLimitTests(SiteFixture site)
{
    // The fixture leaves the window at its default.
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    // A word no page has, so each search is as cheap as one can be.
    private const string Search = "/search/?q=zzyzx";

    private const int Batch = 10;

    [Fact]
    public Task The_flagship_refuses_a_client_s_search_over_the_limit() => RefusesOverTheLimit(site.Web, host: null);

    [Fact]
    public Task The_multi_site_host_refuses_a_client_s_search_over_the_limit() => RefusesOverTheLimit(site.MultiSite, "site-a.localhost");

    private async Task RefusesOverTheLimit(HttpClient client, string? host)
    {
        var clientIp = $"198.51.100.{Random.Shared.Next(1, 255)}";
        var clock = Stopwatch.StartNew();
        for (var sent = 0; sent < SiteFixture.SearchPermitLimit; sent += Batch)
        {
            var batch = await Task.WhenAll(Enumerable.Range(0, Math.Min(Batch, SiteFixture.SearchPermitLimit - sent))
                .Select(_ => StatusAsync(client, host, clientIp, Search)));
            batch.ShouldAllBe(status => status == HttpStatusCode.OK, $"a search before the limit was refused (after {sent} searches)");
        }

        using var over = await SendAsync(client, host, clientIp, Search);

        // The window starts at the client's first search, after the clock did, so this bound is never too generous.
        clock.Elapsed.ShouldBeLessThan(Window, "the searches outlasted one window, so this run proves nothing about the limit");
        over.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        over.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await StatusAsync(client, host, clientIp, "/search/")).ShouldBe(HttpStatusCode.OK, "the bare search page is never limited");
    }

    private async Task<HttpStatusCode> StatusAsync(HttpClient client, string? host, string clientIp, string path)
    {
        using var response = await SendAsync(client, host, clientIp, path);
        return response.StatusCode;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string? host, string clientIp, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        request.Headers.Add("X-Azure-FDID", site.FrontDoorId);
        request.Headers.Add("X-Azure-ClientIP", clientIp);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
