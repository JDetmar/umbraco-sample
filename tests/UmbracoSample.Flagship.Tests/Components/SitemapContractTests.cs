using System.Xml.Linq;
using Shouldly;
using UmbracoSample.Components.Sitemaps;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>The sitemap's XML and robots.txt (TST-05, docs/components/sitemap.md): shape, encoding, escaping and the cap.</summary>
public sealed class SitemapContractTests
{
    private static readonly XNamespace Sitemap = SitemapXml.Namespace;

    [Fact]
    public void Each_page_is_a_url_with_its_location_and_day_in_the_sitemaps_namespace()
    {
        var xml = SitemapXml.Write([new SitemapEntry(new Uri("https://example.com/about/"), new DateOnly(2026, 11, 30))]);

        xml.ShouldStartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        var root = XDocument.Parse(xml).Root!;
        root.Name.ShouldBe(Sitemap + "urlset");
        var url = root.Elements(Sitemap + "url").ShouldHaveSingleItem();
        url.Element(Sitemap + "loc")!.Value.ShouldBe("https://example.com/about/");
        url.Element(Sitemap + "lastmod")!.Value.ShouldBe("2026-11-30");
    }

    [Fact]
    public void Addresses_are_escaped_and_read_back_unchanged()
    {
        var location = new Uri("https://example.com/caf%C3%A9/?a=1&b=<2>");

        var xml = SitemapXml.Write([new SitemapEntry(location, new DateOnly(2026, 1, 2))]);

        xml.ShouldContain("&amp;");
        xml.ShouldNotContain("&b=");
        XDocument.Parse(xml).Root!.Element(Sitemap + "url")!.Element(Sitemap + "loc")!.Value.ShouldBe(location.AbsoluteUri);
    }

    [Fact]
    public void An_empty_site_is_an_empty_urlset() =>
        XDocument.Parse(SitemapXml.Write([])).Root!.Elements().ShouldBeEmpty();

    [Fact]
    public void A_relative_address_is_never_written()
    {
        var xml = SitemapXml.Write([new SitemapEntry(new Uri("/about/", UriKind.Relative), new DateOnly(2026, 1, 2))]);

        XDocument.Parse(xml).Root!.Elements().ShouldBeEmpty();
    }

    [Fact]
    public void A_sitemap_holds_at_most_the_protocol_s_limit()
    {
        var entries = Enumerable.Range(0, SitemapXml.MaxEntries + 5).Select(i => new SitemapEntry(new Uri($"https://example.com/{i}/"), new DateOnly(2026, 1, 1)));

        XDocument.Parse(SitemapXml.Write(entries)).Root!.Elements().Count().ShouldBe(SitemapXml.MaxEntries);
    }

    [Fact]
    public void Robots_txt_allows_everything_and_names_the_sitemap() =>
        SitemapXml.Robots(new Uri("https://example.com/sitemap.xml")).ShouldBe("User-agent: *\nDisallow:\n\nSitemap: https://example.com/sitemap.xml\n");
}
