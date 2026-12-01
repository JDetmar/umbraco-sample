using System.Net;
using System.Xml.Linq;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The sitemap, robots.txt and seed media through the real stack (TST-05, TST-15, docs/components/sitemap.md,
/// docs/seed-media.md): the XML shape and encoding, which pages are listed, and that seeded images serve and crop.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SiteFilesTests(SiteFixture site)
{
    private static readonly XNamespace Sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";

    [Fact]
    public async Task The_sitemap_is_utf8_xml_in_the_sitemaps_namespace_with_a_location_and_date_for_each_page()
    {
        using var response = await site.Web.GetAsync("/sitemap.xml", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/xml");
        response.Content.Headers.ContentType.CharSet.ShouldBe("utf-8");
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        text.ShouldStartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>");

        var urls = XDocument.Parse(text).Root!.Elements(Sitemap + "url").ToList();
        urls.ShouldNotBeEmpty();
        foreach (var url in urls)
        {
            Uri.TryCreate(url.Element(Sitemap + "loc")!.Value, UriKind.Absolute, out var location).ShouldBeTrue();
            location!.Scheme.ShouldStartWith("http");
            DateOnly.TryParseExact(url.Element(Sitemap + "lastmod")!.Value, "yyyy-MM-dd", out _).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task The_sitemap_lists_the_real_pages_and_nothing_that_is_not_for_search_engines()
    {
        var paths = await PathsAsync();

        paths.ShouldContain("/", customMessage: "the home page");
        paths.ShouldContain("/contact/", customMessage: "a real content page");
        paths.ShouldNotContain("/search/", customMessage: "search results are noindex");
        paths.ShouldNotContain("/page-not-found/", customMessage: "the not-found page");
        paths.ShouldAllBe(path => !path.StartsWith("/fixture-", StringComparison.Ordinal), "every fixture page is left out of the sitemap");
        paths.ShouldContain("/enterprise-advisory/financial-services/", customMessage: "the sample site's pages are listed");
        paths.ShouldContain("/people/alex-example/", customMessage: "the sample site's people are listed");
        paths.ShouldContain("/offices/example-city-office/", customMessage: "the sample site's offices are listed");
        paths.Count.ShouldBeGreaterThan(90, "every sample page, person and office");
        paths.ShouldAllBe(path => !path.Contains("taxonomy", StringComparison.Ordinal) && !path.Contains("site-settings", StringComparison.Ordinal), "nodes without a template are not pages");
        paths.Distinct().Count().ShouldBe(paths.Count);
    }

    [Fact]
    public async Task Robots_txt_allows_crawling_and_names_the_sitemap_on_the_same_host()
    {
        using var response = await site.Web.GetAsync("/robots.txt", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        text.ShouldContain("User-agent: *\nDisallow:\n");
        text.ShouldContain($"Sitemap: {new Uri(site.Web.BaseAddress!, "/sitemap.xml").AbsoluteUri}\n");
    }

    [Theory]
    [InlineData("/media/fixtures/hero-with-alt.png")]
    [InlineData("/media/fixtures/logo-1.png")]
    // Two folders deep, as the versioned sample images are (docs/seed-media.md).
    [InlineData("/media/sample/v2/portrait-01.png")]
    public async Task Seeded_images_are_in_the_media_store(string path)
    {
        var bytes = await PngAsync(path);

        bytes.Take(4).ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
    }

    [Fact]
    public async Task The_image_pipeline_resizes_a_seeded_image_at_the_signed_address_the_page_renders()
    {
        var html = await site.Web.GetStringAsync("/fixture-maximal/", TestContext.Current.CancellationToken);
        var src = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, "src=\"(?<src>/media/fixtures/hero-with-alt\\.png\\?[^\"]+)\"").Groups["src"].Value);
        src.ShouldNotBeEmpty();
        var width = int.Parse(System.Text.RegularExpressions.Regex.Match(src, "width=(?<w>[0-9]+)").Groups["w"].Value, System.Globalization.CultureInfo.InvariantCulture);

        var bytes = await PngAsync(src);

        // PNG width, big-endian at offset 16: the pipeline made the size the page asked for.
        ((bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19]).ShouldBe(width);
    }

    [Fact]
    public async Task A_page_renders_a_seeded_image_with_its_alt_text_from_the_media_item()
    {
        var html = await site.Web.GetStringAsync("/fixture-maximal/", TestContext.Current.CancellationToken);

        html.ShouldMatch("<img [^>]*src=\"/media/fixtures/hero-with-alt\\.png\\?[^\"]*\"[^>]*alt=\"Abstract circles and bars in blue, orange and grey\"");
    }

    private async Task<byte[]> PngAsync(string path)
    {
        using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<string>> PathsAsync()
    {
        var text = await site.Web.GetStringAsync("/sitemap.xml", TestContext.Current.CancellationToken);
        return [.. XDocument.Parse(text).Root!.Elements(Sitemap + "url").Select(url => new Uri(url.Element(Sitemap + "loc")!.Value).AbsolutePath)];
    }
}
