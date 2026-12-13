using System.Net;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Every hosted site's tab icon on the real stack (docs/themes.md, "The tab icon"): each home page links its theme's icon,
/// the icon answers as an SVG image from the site itself, and <c>/favicon.ico</c> sends a client that asks for it without
/// reading the page to the same icon, so no browser logs a missing favicon. Each request names its site with the Host
/// header, so nothing here depends on DNS.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class TabIconTests(SiteFixture site)
{
    /// <summary>
    /// Every site the AppHost serves, the host that serves it and the theme it wears (docs/themes.md). The flagship's rows
    /// cover every theme, as <c>SiteThemeTests.Every_theme_is_rendered_by_the_e2e_suite</c> requires of the AppHost.
    /// </summary>
    public static TheoryData<string, string, string> Sites => new()
    {
        { "web", "localhost", "spruce" },
        { "web", "plain.localhost", "plain" },
        { "web", "heather.localhost", "heather" },
        { "web", "harbour.localhost", "harbour" },
        { "multisite", "site-a.localhost", "heather" },
        { "multisite", "site-b.localhost", "harbour" },
    };

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task The_home_page_links_its_themes_icon_and_the_icon_is_an_svg_image(string resource, string host, string theme)
    {
        using var client = Client(resource);
        var icon = await LinkedIconAsync(client, host);

        icon.ShouldStartWith($"/dist/icon-{theme}.svg?v=", customMessage: $"{host} links the {theme} icon, versioned like the stylesheet");
        using var response = await SendAsync(client, host, icon);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{icon} on {host}");
        response.Content.Headers.ContentType!.MediaType.ShouldBe("image/svg+xml");
        var svg = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        svg.ShouldStartWith("<svg xmlns=\"http://www.w3.org/2000/svg\"");
        svg.ShouldNotContain("var(", customMessage: "the build has replaced every colour token with its value");
    }

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task Favicon_ico_sends_the_client_to_the_icon_the_page_links(string resource, string host, string theme)
    {
        using var client = Client(resource);
        var icon = await LinkedIconAsync(client, host);

        using var response = await SendAsync(client, host, "/favicon.ico");

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect, $"/favicon.ico on {host}");
        response.Headers.Location!.OriginalString.ShouldBe(icon, $"{host} wears {theme}");
        response.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromMinutes(5));
    }

    /// <summary>A client to the host that does not follow redirects, so a test sees where /favicon.ico sends it.</summary>
    private HttpClient Client(string resource) => new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = (resource == "web" ? site.Web : site.MultiSite).BaseAddress,
        Timeout = TimeSpan.FromSeconds(60),
    };

    private static async Task<string> LinkedIconAsync(HttpClient client, string host)
    {
        using var response = await SendAsync(client, host, "/");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"the home page on {host}");
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var links = IconLink().Matches(html);
        links.Count.ShouldBe(1, $"the home page on {host} links one icon");
        return WebUtility.HtmlDecode(links[0].Groups["href"].Value);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string host, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [GeneratedRegex("<link rel=\"icon\" type=\"image/svg\\+xml\" href=\"(?<href>[^\"]+)\"")]
    private static partial Regex IconLink();
}
