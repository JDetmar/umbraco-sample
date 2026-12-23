using System.Net;
using Shouldly;
using UmbracoSample.Domain.Redirects;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The multi-site host on the real stack (ADR 0024, ADR 0026): each hostname serves its own root, with its own search,
/// listings, page-not-found page, content security policy, redirect map and theme, and an unknown host is refused. Each
/// request names its site with the Host header, so nothing here depends on DNS.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MultiSiteTests(SiteFixture site)
{
    private const string SiteA = "site-a.localhost";
    private const string SiteB = "site-b.localhost";

    public static TheoryData<string, string, string> Sites => new()
    {
        { SiteA, "Example Garden Society", "Sample Cycling Club" },
        { SiteB, "Sample Cycling Club", "Example Garden Society" },
    };

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task Each_hostname_serves_its_own_root(string host, string own, string other)
    {
        using var response = await GetAsync(host, "/");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        html.ShouldContain(own);
        html.ShouldNotContain(other);
    }

    [Theory]
    [InlineData("site-c.localhost")]
    [InlineData("site-a.attacker.example")]
    public async Task An_unknown_host_is_refused(string host)
    {
        using var response = await GetAsync(host, "/");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, "AllowedHosts admits only the sites' hostnames and the app's own address");
    }

    [Fact]
    public async Task Every_site_is_bound_to_its_hostnames_and_its_editor_group_matches_configuration()
    {
        // /health/sites reads back from Umbraco each root's hostnames, and each editor group's start nodes, sections and
        // permissions.
        using var response = await site.MultiSite.GetAsync(new Uri("/health/sites", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(SiteA)]
    [InlineData(SiteB)]
    public async Task Every_site_takes_video_from_itself_only(string host) =>
        (await PolicyAsync(host)).Split("; ").ShouldContain("media-src 'self'", "ADR 0039");

    /// <summary>The seed keys of each site's root and media folder (scripts/multisite-content.mjs, appsettings.json).</summary>
    public static TheoryData<string, string, string, string> EditorBoundaries => new()
    {
        { "site-a", "69059a89-e0c2-5442-9aee-feca09981557", "5a470100-40e6-5049-8627-422c6e95e4eb", "site-b" },
        { "site-b", "d862194f-7274-5fd8-bdcf-4e15b2883c3c", "c8809903-fdf7-5698-9b9a-c377006915f4", "site-a" },
    };

    [Theory]
    [MemberData(nameof(EditorBoundaries))]
    public async Task A_sites_editor_reaches_its_own_content_and_media_and_is_refused_the_other_sites(string own, string root, string media, string other)
    {
        // ADR 0027: signed in to the Management API as a member of the site's editor group, through the real back office.
        var otherRow = EditorBoundaries.Select(row => row.Data).Single(row => row.Item1 == other);
        using var client = new HttpClient { BaseAddress = site.MultiSite.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await TokenAsync(client, own));

        (await StatusAsync(client, $"document/{root}")).ShouldBe(HttpStatusCode.OK, $"{own}'s editor reads {own}'s root");
        (await StatusAsync(client, $"media/{media}")).ShouldBe(HttpStatusCode.OK, $"{own}'s editor reads {own}'s media folder");
        (await StatusAsync(client, $"document/{otherRow.Item2}")).ShouldBe(HttpStatusCode.Forbidden, $"{own}'s editor is refused {other}'s root");
        (await StatusAsync(client, $"media/{otherRow.Item3}")).ShouldBe(HttpStatusCode.Forbidden, $"{own}'s editor is refused {other}'s media folder");
    }

    [Fact]
    public async Task The_back_office_links_a_page_on_its_sites_hostname_with_the_port_the_host_answers_on()
    {
        // docs/multi-site.md, Links: the back office runs on the app's own address, so it links a page absolutely, on its
        // site's bound domain, which has no port; the host gives it the port it answers on. Site-a's About us page
        // (scripts/multisite-content.mjs).
        const string aboutUs = "485402a0-961e-5391-a6ce-11b014be6459";
        using var client = new HttpClient { BaseAddress = site.MultiSite.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await TokenAsync(client, "site-a"));

        using var response = await client.GetAsync(new Uri($"/umbraco/management/api/v1/document/urls?id={aboutUs}", UriKind.Relative), TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        var urls = json.RootElement.EnumerateArray().ShouldHaveSingleItem().GetProperty("urlInfos").EnumerateArray()
            .Select(info => info.GetProperty("url").GetString()).OfType<string>().ToList();
        urls.ShouldBe([$"http://{SiteA}:{site.MultiSite.BaseAddress!.Port}/about-us/"], body);
    }

    private async Task<string> TokenAsync(HttpClient client, string own)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = $"umbraco-back-office-{own}-test-editor",
            ["client_secret"] = site.TestEditorSecret,
        });
        using var response = await client.PostAsync(new Uri("/umbraco/management/api/v1/security/back-office/token", UriKind.Relative), form, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri($"/umbraco/management/api/v1/{path}", UriKind.Relative), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Theory]
    [InlineData(SiteA + ":8080", "Example Garden Society", "maps.example.org")]
    [InlineData(SiteB + ":8080", "Sample Cycling Club", null)]
    public async Task A_host_header_with_a_port_names_the_same_site(string host, string own, string? policyOrigin)
    {
        // Browsers under `make run` send the port; routing, the policy, the 404 page and redirects must not depend on it.
        using var home = await GetAsync(host, "/");
        home.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await home.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain(own);
        var policy = home.Headers.GetValues("Content-Security-Policy").Single();
        if (policyOrigin is null)
        {
            policy.ShouldNotContain("maps.example.org");
        }
        else
        {
            policy.ShouldContain(policyOrigin);
        }

        using var missing = await GetAsync(host, "/no-such-page/");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain(own);

        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = site.MultiSite.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        using var redirect = await SendAsync(client, host, "/old-news");
        ((int)redirect.StatusCode).ShouldBe(host.StartsWith(SiteA, StringComparison.Ordinal) ? 301 : 404);
    }

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task Each_site_has_its_own_page_not_found_page(string host, string own, string other)
    {
        using var response = await GetAsync(host, "/no-such-page/");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        html.ShouldContain("Page not found");
        html.ShouldContain(own);
        html.ShouldNotContain(other);
    }

    [Theory]
    [InlineData(SiteA, "marigold", "Planning a marigold border", "tandem", "Riding a tandem for the first time")]
    [InlineData(SiteB, "tandem", "Riding a tandem for the first time", "marigold", "Planning a marigold border")]
    public async Task Search_finds_only_the_sites_own_pages(string host, string own, string ownTitle, string other, string otherTitle)
    {
        (await ReadAsync(host, $"/search/?q={own}")).ShouldContain(ownTitle);
        (await ReadAsync(host, $"/search/?q={other}")).ShouldNotContain(otherTitle, customMessage: "another site's pages never appear in this site's search");
    }

    [Theory]
    [InlineData(SiteA, "Planning a marigold border", "Riding a tandem for the first time")]
    [InlineData(SiteB, "Riding a tandem for the first time", "Planning a marigold border")]
    public async Task Listings_show_only_the_sites_own_articles(string host, string own, string other)
    {
        foreach (var page in new[] { "/news/", "/" })
        {
            var html = await ReadAsync(host, page);
            html.ShouldContain(own, customMessage: $"{page} lists this site's articles");
            html.ShouldNotContain(other, customMessage: $"{page} never lists another site's articles");
        }
    }

    [Fact]
    public async Task A_sites_allowlist_entry_appears_only_in_that_sites_policy()
    {
        (await PolicyAsync(SiteA)).ShouldContain("https://maps.example.org");
        (await PolicyAsync(SiteB)).ShouldNotContain("maps.example.org", customMessage: "site-a's entry never widens site-b's policy");
        (await PolicyAsync("localhost")).ShouldNotContain("maps.example.org", customMessage: "a host that names no site gets the shared policy");
    }

    [Theory]
    [InlineData(SiteA, "site-heather.css")]
    [InlineData(SiteB, "site-harbour.css")]
    public async Task Each_site_wears_its_own_theme(string host, string bundle) =>
        (await ReadAsync(host, "/")).ShouldContain(bundle);

    [Fact]
    public async Task A_sites_redirect_map_applies_to_that_site_only()
    {
        using var other = await GetAsync(SiteB, "/old-news");

        other.StatusCode.ShouldBe(HttpStatusCode.NotFound, "site-a's rules never apply to site-b");
    }

    /// <summary>Every rule of every map, with the host of the site it belongs to (the default map: every site).</summary>
    public static TheoryData<string, string> Rules
    {
        get
        {
            var rules = new TheoryData<string, string>();
            foreach (var (host, map) in new[] { (SiteA, Map("redirects.site-a.csv")), (SiteB, Map("redirects.csv")) })
            {
                foreach (var rule in map.Rules)
                {
                    rules.Add(host, rule.Source.Value);
                }
            }

            return rules;
        }
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task Every_old_address_redirects_once_to_a_live_page_of_its_site(string host, string source)
    {
        var rule = Map(host == SiteA ? "redirects.site-a.csv" : "redirects.csv").Find(source)!;
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = site.MultiSite.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };

        using var redirect = await SendAsync(client, host, source);

        ((int)redirect.StatusCode).ShouldBe((int)rule.Kind);
        var location = redirect.Headers.Location!.OriginalString;
        location.ShouldBe(rule.Target.LocationFor(string.Empty));
        if (rule.Target.SitePath is not null)
        {
            using var target = await SendAsync(client, host, location);
            ((int)target.StatusCode).ShouldBe(200, $"{source} on {host} redirects to {location}, which must be a live page of that site");
        }
    }

    private static RedirectMap Map(string file) =>
        RedirectMap.Parse(File.ReadAllText(Path.Join(AppContext.BaseDirectory, "MultiSite", file))).Map
        ?? throw new InvalidOperationException($"{file} is invalid; see the unit tests.");

    private async Task<string> PolicyAsync(string host)
    {
        using var response = await GetAsync(host, "/");
        return response.Headers.GetValues("Content-Security-Policy").Single();
    }

    private async Task<string> ReadAsync(string host, string path)
    {
        using var response = await GetAsync(host, path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path} on {host}");
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> GetAsync(string host, string path) => SendAsync(site.MultiSite, host, path);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string host, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
