using System.Net;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The sample site's content through the real stack (TST-05, docs/sample-site.md): every link in the header and the
/// footer resolves on the seeded content, and the pages the navigation leads to answer.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class SampleSiteTests(SiteFixture site)
{
    [Fact]
    public async Task Every_header_and_footer_link_resolves_on_the_seeded_content()
    {
        var html = await site.Web.GetStringAsync("/", TestContext.Current.CancellationToken);
        var chrome = html[..html.IndexOf("<main", StringComparison.Ordinal)] + html[html.IndexOf("<footer", StringComparison.Ordinal)..];

        var links = Href().Matches(chrome)
            .Select(match => WebUtility.HtmlDecode(match.Groups["href"].Value))
            .Where(href => href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        links.Count.ShouldBeGreaterThan(30, "the navigation, its panels and the footer");
        foreach (var link in links)
        {
            using var response = await site.Web.GetAsync(link, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, link);
        }
    }

    [Theory]
    [InlineData("/", "Example Advisory Group")]
    [InlineData("/enterprise-advisory/", "Enterprise advisory")]
    [InlineData("/workforce-solutions/", "Workforce solutions")]
    [InlineData("/sustainability/", "Sustainability")]
    [InlineData("/our-story/", "Our story")]
    [InlineData("/leadership/", "Leadership")]
    [InlineData("/news-and-resources/", "News and resources")]
    [InlineData("/media-centre/", "Media centre")]
    [InlineData("/careers/", "Careers")]
    [InlineData("/privacy-notice/", "Privacy notice")]
    public async Task Each_section_answers_with_its_own_heading(string path, string heading)
    {
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);

        H1().Match(html).Groups["text"].Value.ShouldBe(heading);
    }

    [Fact]
    public async Task The_media_centre_downloads_are_real_files()
    {
        var html = await site.Web.GetStringAsync("/media-centre/", TestContext.Current.CancellationToken);

        foreach (var path in new[] { "/media/sample/annual-review.pdf", "/media/sample/fact-sheet.txt" })
        {
            html.ShouldContain($"href=\"{path}\"");
            using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        }
    }

    [GeneratedRegex("<a [^>]*href=\"(?<href>[^\"#]+)\"")]
    private static partial Regex Href();

    [GeneratedRegex("<h1[^>]*>(?<text>[^<]+)</h1>")]
    private static partial Regex H1();
}
