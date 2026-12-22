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
    [InlineData(1200, 675, 1600, 1200, 675)] // a file narrower than the request is served at its own size, never enlarged
    [InlineData(3200, 1800, 1600, 1600, 900)] // a wider one at the requested width
    [InlineData(1000, 333, 320, 320, 107)] // the height rounds to the nearest pixel
    [InlineData(1600, 900, 1600, 1600, 900)]
    [InlineData(240, 240, 480, 240, 240)]
    [InlineData(1000, 333, 1600, 1000, 333)]
    public void Served_size_keeps_the_aspect_ratio(int width, int height, int requested, int servedWidth, int servedHeight) =>
        ImageModel.ServedSize(width, height, requested).ShouldBe((servedWidth, servedHeight));

    [Theory]
    [InlineData(null, 450)]
    [InlineData(800, null)]
    [InlineData(0, 450)]
    [InlineData(800, -1)]
    public void Unknown_size_gives_no_dimensions(int? width, int? height) =>
        ImageModel.ServedSize(width, height, 1600).ShouldBeNull();

    [Fact]
    public void Image_keeps_the_smaller_widths_it_offers() =>
        ImageModel.TryCreate("/media/a.jpg", "A cat", (800, 450), "/media/a.jpg?width=400 400w, /media/a.jpg 800w")
            .ShouldBe(new ImageModel("/media/a.jpg", "A cat", 800, 450, "/media/a.jpg?width=400 400w, /media/a.jpg 800w"));

    [Theory]
    [InlineData(1600, 1600, new[] { 400, 800, 1200, 1600 })] // the requested width ends the list once
    [InlineData(1200, 1600, new[] { 400, 800, 1200 })] // wider than requested is never offered
    [InlineData(1600, 1000, new[] { 400, 800, 1000 })] // nor wider than the file: its own width ends the list
    [InlineData(1600, 500, new[] { 400, 500 })]
    [InlineData(1600, null, new[] { 400, 800, 1200, 1600 })] // an unknown file width limits nothing
    [InlineData(400, 1600, new int[0])] // one candidate offers nothing the src does not
    [InlineData(1600, 300, new int[0])]
    public void Srcset_offers_the_smaller_widths_up_to_the_requested_or_the_files_own(int requested, int? native, int[] expected) =>
        ImageModel.SrcSetWidths([1600, 800, 400, 1200, 800, 0], requested, native).ShouldBe(expected);

    [Theory]
    [InlineData(1600, null)]
    [InlineData(1600, 1600)]
    [InlineData(480, 240)]
    public void No_srcset_widths_asked_for_gives_none(int requested, int? native) =>
        ImageModel.SrcSetWidths(null, requested, native).ShouldBeEmpty();

    [Theory]
    [InlineData(800, 1200, new[] { 400, 800 })] // a card's 800 px request keeps the candidates below it
    [InlineData(480, 1200, new[] { 400, 480 })] // a portrait's 480 px request
    [InlineData(480, 240, new int[0])] // a portrait file narrower than every candidate
    public void Cards_and_portraits_offer_the_candidates_below_their_request(int requested, int? native, int[] expected) =>
        ImageModel.SrcSetWidths(ImageModel.CandidateWidths, requested, native).ShouldBe(expected);

    [Theory]
    [InlineData(1600, 1200, 1200)] // a file narrower than the request caps it
    [InlineData(1600, 3200, 1600)] // a wider one does not
    [InlineData(1600, 1600, 1600)]
    [InlineData(1600, null, 1600)] // an unknown width caps nothing
    [InlineData(1600, 0, 1600)]
    [InlineData(1600, -5, 1600)]
    [InlineData(480, 240, 240)]
    public void Served_width_is_the_requested_or_the_files_own_whichever_is_smaller(int requested, int? native, int served) =>
        ImageModel.ServedWidth(requested, native).ShouldBe(served);

    [Theory]
    [InlineData("/media/photo.jpg?width=1600&v=1", true)]
    [InlineData("/media/PHOTO.JPEG", true)]
    [InlineData("/media/photo.jpeg#top", true)]
    [InlineData("/media/Photo.JpG", true)]
    [InlineData("/media/photo.png?name=a.jpg", false)]
    [InlineData("/media/photo.jpg.png", false)]
    [InlineData("/media/drawing.png?width=800", false)]
    [InlineData("/media/mark.svg", false)]
    [InlineData("/media/loop.gif?width=400", false)]
    [InlineData("/media/already.webp?width=400", false)]
    [InlineData("/media/report.pdf", false)]
    [InlineData("/media/no-extension", false)]
    [InlineData(null, false)]
    public void Only_jpeg_files_are_offered_as_webp_too(string? url, bool offered) =>
        ImageModel.OffersWebp(url).ShouldBe(offered);
}
