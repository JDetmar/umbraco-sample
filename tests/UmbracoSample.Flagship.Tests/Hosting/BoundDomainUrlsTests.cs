using Shouldly;
using Umbraco.Cms.Core.Models.PublishedContent;
using UmbracoSample.Hosting.Web;
using UmbracoSample.Security;

namespace UmbracoSample.Flagship.Tests.Hosting;

/// <summary>
/// How a page address Umbraco built from a bound domain (a hostname without a port) is rendered for a request
/// (docs/multi-site.md, Links). The examples are the multi-site host under <c>make run</c> (port 43836) and deployed.
/// </summary>
public sealed class BoundDomainUrlsTests
{
    private static readonly SiteNames Sites = new(["site-a.localhost", "site-b.localhost"]);

    private static string Render(string url, UrlMode mode, string current, bool development = true) =>
        BoundDomainUrls.Rewrite(new Uri(url, UriKind.RelativeOrAbsolute), mode, new Uri(current), Sites, development).OriginalString;

    [Theory]
    [InlineData("http://site-a.localhost/about-us/", "http://site-a.localhost:43836/news/", "/about-us/")]
    [InlineData("http://site-a.localhost/", "http://site-a.localhost:43836/", "/")]
    [InlineData("http://site-a.localhost/news/?page=2#list", "http://site-a.localhost:43836/", "/news/?page=2#list")]
    [InlineData("https://site-a.localhost/about-us/", "https://site-a.localhost:8443/", "/about-us/")]
    public void A_link_within_the_requests_site_is_a_site_path_on_any_port(string url, string current, string expected) =>
        Render(url, UrlMode.Auto, current).ShouldBe(expected);

    [Fact]
    public void A_link_within_the_site_is_a_site_path_outside_Development_too() =>
        Render("http://site-a.localhost/about-us/", UrlMode.Auto, "http://site-a.localhost:43836/", development: false).ShouldBe("/about-us/");

    [Fact]
    public void A_link_to_another_site_stays_absolute_on_the_requests_port() =>
        Render("http://site-b.localhost/about-us/", UrlMode.Auto, "http://site-a.localhost:43836/").ShouldBe("http://site-b.localhost:43836/about-us/");

    [Fact]
    public void An_absolute_address_on_the_site_takes_the_requests_port() =>
        Render("http://site-a.localhost/news/", UrlMode.Absolute, "http://site-a.localhost:43836/news/").ShouldBe("http://site-a.localhost:43836/news/");

    [Fact]
    public void The_back_office_links_a_page_on_its_site_with_the_port() =>
        Render("http://site-a.localhost/about-us/", UrlMode.Auto, "http://localhost:43836/umbraco/").ShouldBe("http://site-a.localhost:43836/about-us/");

    [Theory]
    [InlineData("http://site-a.localhost/news/", UrlMode.Absolute)]
    [InlineData("http://site-b.localhost/about-us/", UrlMode.Auto)]
    public void Outside_Development_a_forged_port_never_reaches_an_absolute_address(string url, UrlMode mode) =>
        Render(url, mode, "http://site-a.localhost:1234/", development: false).ShouldBe(url);

    [Theory]
    [InlineData("http://site-a.localhost/news/", UrlMode.Absolute, "http://site-a.localhost/news/")]
    [InlineData("http://site-b.localhost/", UrlMode.Auto, "http://site-a.localhost/")]
    public void On_the_default_port_nothing_changes(string url, UrlMode mode, string current) =>
        Render(url, mode, current).ShouldBe(url);

    [Theory]
    [InlineData("https://www.example.org/page/")]
    [InlineData("http://site-c.localhost/about-us/")]
    [InlineData("http://site-a.localhost:9000/about-us/")]
    [InlineData("mailto:someone@example.org")]
    [InlineData("/about-us/")]
    public void Any_other_address_is_left_as_it_is(string url) =>
        Render(url, UrlMode.Auto, "http://site-a.localhost:43836/").ShouldBe(url);

    [Fact]
    public void A_relative_mode_link_is_left_as_it_is() =>
        Render("/about-us/", UrlMode.Relative, "http://site-a.localhost:43836/").ShouldBe("/about-us/");
}
