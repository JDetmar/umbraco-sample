using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Html.Parser;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Every address a site renders keeps the host and port the page was served on (docs/multi-site.md, Links): each link
/// and form action leads to a live page there, and every absolute address (the canonical link, structured data, share
/// links, the sitemap and robots.txt) names that port. Each request carries the stack's own port in its Host header, as
/// a browser on <c>make run</c> does. The stack runs on non-default ports, so an address built from a site's bound
/// domain, which has no port, points at port 80 and fails here, as every link on the multi-site host once did.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class SiteLinkTests(SiteFixture site)
{
    private static readonly XNamespace Sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>
    /// Each multi-site hostname, and the flagship on its own address and on every theme hostname, which shares its
    /// layout, views and components.
    /// </summary>
    public static TheoryData<string, string> Hosts => new()
    {
        { "multisite", "site-a.localhost" },
        { "multisite", "site-b.localhost" },
        { "web", "localhost" },
        { "web", "plain.localhost" },
        { "web", "heather.localhost" },
        { "web", "harbour.localhost" },
    };

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task Every_address_on_every_page_keeps_the_requests_port_and_every_link_leads_to_a_live_page(string resource, string hostname)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler)
        {
            BaseAddress = (resource == "web" ? site.Web : site.MultiSite).BaseAddress,
            Timeout = TimeSpan.FromSeconds(60),
        };
        var origin = new Uri($"http://{hostname}:{client.BaseAddress!.Port}/");
        var failures = new ConcurrentBag<string>();

        // The site files: robots.txt names the sitemap, and the sitemap lists the pages, each on this origin.
        var robots = await ReadAsync(client, origin, "/robots.txt", cancellation);
        var sitemapLine = robots.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("Sitemap:", StringComparison.Ordinal));
        if (sitemapLine != $"Sitemap: {origin}sitemap.xml")
        {
            failures.Add($"robots.txt: \"{sitemapLine}\" does not name {origin}sitemap.xml");
        }

        var locations = XDocument.Parse(await ReadAsync(client, origin, "/sitemap.xml", cancellation)).Root!
            .Elements(Sitemap + "url")
            .Select(url => new Uri(url.Element(Sitemap + "loc")!.Value))
            .ToList();
        foreach (var location in locations.Where(location => !SameOrigin(location, origin)))
        {
            failures.Add($"sitemap.xml: <loc>{location}</loc> is not on {origin.Authority}");
        }

        // The pages: the home page and every page in the sitemap.
        var pages = locations.Select(location => location.PathAndQuery).Prepend("/").Distinct(StringComparer.Ordinal).ToList();
        pages.Count.ShouldBeGreaterThan(1, $"the sitemap on {origin} lists the site's pages");

        var targets = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        await Parallel.ForEachAsync(pages, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellation }, async (page, token) =>
        {
            using var response = await GetAsync(client, origin, page, token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                failures.Add($"page {page}: answered {(int)response.StatusCode}");
                return;
            }

            var html = await response.Content.ReadAsStringAsync(token);
            var pageUrl = new Uri(origin, page);

            // Links, and the forms a visitor submits (site search, listing filters), whose action is built the same way.
            foreach (var element in new HtmlParser().ParseDocument(html).QuerySelectorAll("a[href], form[action]"))
            {
                var isForm = element.LocalName == "form";
                var href = element.GetAttribute(isForm ? "action" : "href")!;
                var text = isForm ? $"form {element.GetAttribute("aria-label") ?? element.ClassName}" : element.Text();
                if (!Uri.TryCreate(pageUrl, href, out var resolved))
                {
                    failures.Add($"page {page}: link \"{text}\" href=\"{href}\": it does not parse as an address");
                }
                else if (!href.StartsWith('#') && SameOrigin(resolved, origin))
                {
                    targets.TryAdd(resolved.PathAndQuery, $"page {page}: link \"{text}\" href=\"{href}\"");
                }
            }

            // Every absolute address on one of the stack's local hostnames, wherever it is in the page (links, the
            // canonical link, structured data, share links, which carry it percent-encoded), names this port.
            var decoded = Uri.UnescapeDataString(WebUtility.HtmlDecode(html));
            foreach (var address in LocalAddress().Matches(decoded).Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var uri = new Uri(address);
                if (uri.Scheme != origin.Scheme || uri.Port != origin.Port)
                {
                    failures.Add($"page {page}: the address {address} does not keep {origin.Scheme}://…:{origin.Port}");
                }
            }
        });

        // Follow each link on this origin once, as a browser would.
        await Parallel.ForEachAsync(targets, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellation }, async (target, token) =>
        {
            using var response = await GetAsync(client, origin, target.Key, token);
            if (!response.IsSuccessStatusCode)
            {
                var location = response.Headers.Location is { } moved ? $" to {moved.OriginalString}" : string.Empty;
                failures.Add($"{target.Value}: following it answered {(int)response.StatusCode}{location}");
            }
        });

        failures.ShouldBeEmpty($"every address on {origin} keeps {origin.Authority}'s port and every link leads to a live page:\n{string.Join('\n', failures.Order(StringComparer.Ordinal))}\n");
    }

    /// <summary>An absolute http(s) address on <c>localhost</c> or a <c>*.localhost</c> hostname, with its port if it has one.</summary>
    [GeneratedRegex(@"https?://(?:[a-z0-9-]+\.)*localhost(?::\d+)?(?![a-z0-9.-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocalAddress();

    private static bool SameOrigin(Uri uri, Uri origin) =>
        string.Equals(uri.GetLeftPart(UriPartial.Authority), origin.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    private static async Task<string> ReadAsync(HttpClient client, Uri origin, string path, CancellationToken cancellation)
    {
        using var response = await GetAsync(client, origin, path, cancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path} on {origin}");
        return await response.Content.ReadAsStringAsync(cancellation);
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, Uri origin, string path, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Host = origin.Authority;
        return await client.SendAsync(request, cancellation);
    }
}
