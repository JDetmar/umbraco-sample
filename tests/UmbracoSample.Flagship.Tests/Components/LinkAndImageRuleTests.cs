using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

public sealed class LinkAndImageRuleTests
{
    [Theory]
    [InlineData("https://example.com/page")]
    [InlineData("http://example.com/")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("tel:+15550100")]
    [InlineData("tel:2025550132;ext=2")]
    [InlineData("tel:+12025550132;ext=2")]
    [InlineData("/relative/path/")]
    [InlineData("#section")]
    [InlineData("?page=2")]
    public void Safe_urls_are_kept(string url) =>
        LinkModel.TryCreate("Text", url, target: null).ShouldNotBeNull().Url.ShouldBe(url);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:alert(1)")]
    [InlineData(" javascript:alert(1)")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=")]
    [InlineData("vbscript:msgbox")]
    [InlineData("//evil.example/path")]
    [InlineData("file:///etc/passwd")]
    [InlineData("/\\evil.example/x")]
    [InlineData("/\t/evil.example")]
    [InlineData("/\n/evil.example")]
    [InlineData("https:/\\evil.example")]
    [InlineData("/path with space")]
    [InlineData("http:/no-host")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Unsafe_or_missing_urls_are_dropped(string? url) =>
        LinkModel.TryCreate("Text", url, target: null).ShouldBeNull();

    [Fact]
    public void Missing_link_text_falls_back_to_the_url() =>
        LinkModel.TryCreate(" ", "https://example.com/", null).ShouldNotBeNull().Text.ShouldBe("https://example.com/");

    [Theory]
    [InlineData("_blank", true)]
    [InlineData("_BLANK", true)]
    [InlineData("_self", false)]
    [InlineData(null, false)]
    public void Only_blank_target_opens_a_new_tab(string? target, bool expected) =>
        LinkModel.TryCreate("Text", "/", target).ShouldNotBeNull().OpensInNewTab.ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Image_without_alt_text_is_not_rendered(string? alt) =>
        ImageModel.TryCreate("/media/a.jpg", alt).ShouldBeNull();

    [Fact]
    public void Image_without_url_is_not_rendered() =>
        ImageModel.TryCreate(null, "Alt").ShouldBeNull();

    [Fact]
    public void Image_with_alt_text_is_rendered_with_trimmed_alt() =>
        ImageModel.TryCreate("/media/a.jpg", "  A cat  ").ShouldBe(new ImageModel("/media/a.jpg", "A cat"));

    [Fact]
    public void Image_keeps_its_pixel_size_so_its_space_is_reserved() =>
        ImageModel.TryCreate("/media/a.jpg", "A cat", (800, 450)).ShouldBe(new ImageModel("/media/a.jpg", "A cat", 800, 450));

    [Theory]
    [InlineData(1200, 675, 1600, 1600, 900)] // the crop URL asks for the requested width, smaller or larger
    [InlineData(3200, 1800, 1600, 1600, 900)]
    [InlineData(1000, 333, 320, 320, 107)] // the height rounds to the nearest pixel
    [InlineData(1600, 900, 1600, 1600, 900)]
    public void Served_size_keeps_the_aspect_ratio(int width, int height, int requested, int servedWidth, int servedHeight) =>
        ImageModel.ServedSize(width, height, requested).ShouldBe((servedWidth, servedHeight));

    [Theory]
    [InlineData(null, 450)]
    [InlineData(800, null)]
    [InlineData(0, 450)]
    [InlineData(800, -1)]
    public void Unknown_size_gives_no_dimensions(int? width, int? height) =>
        ImageModel.ServedSize(width, height, 1600).ShouldBeNull();
}
