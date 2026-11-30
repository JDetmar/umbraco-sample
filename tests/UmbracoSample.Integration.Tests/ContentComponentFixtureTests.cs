using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The page header, media and text, image, quote, key figures, callout and link list components on the seeded fixtures,
/// through the real stack (TST-05). The minimal fixture has each with required fields only; the maximal one fills every
/// field and adds the cases that must not render.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ContentComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task A_leading_page_header_holds_the_only_h1()
    {
        var minimal = await MainAsync("/fixture-minimal/");
        var maximal = await MainAsync("/fixture-maximal/");

        minimal.ShouldMatch("<div class=\"c-page-header\">\\s*<hgroup class=\"c-page-header__titles\">\\s*<h1 class=\"c-page-header__title\">Component fixture: minimal</h1>\\s*</hgroup>\\s*<p class=\"c-page-header__intro\">Minimal page header introduction.</p>");
        minimal.ShouldNotContain("c-page-header__eyebrow");
        maximal.ShouldMatch("<p class=\"c-page-header__eyebrow\">Fixtures</p>\\s*<h1 class=\"c-page-header__title\">Component fixture: maximal</h1>");
        maximal.ShouldContain("Maximal page header link<span class=\"visually-hidden\"> (opens in a new tab)</span>");
        CountOf(maximal, "class=\"c-page-header\"").ShouldBe(1, "a page header that is not the first block is left out");
        CountOf(minimal, "<h1").ShouldBe(1, "the banner holds the page's only h1");
        CountOf(maximal, "<h1").ShouldBe(1, "the banner holds the page's only h1");
        maximal.ShouldNotContain("A page header that is not the first block is not shown.");
    }

    [Fact]
    public async Task Media_and_text_places_the_image_and_keeps_the_text_without_alt_text()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldContain("<section class=\"c-media-text\">");
        main.ShouldContain("<section class=\"c-media-text c-media-text--image-right\">");
        var images = MediaTextImage().Matches(main);
        images.Count.ShouldBe(2, "the block whose media has no alt text renders without its image");
        foreach (Match image in images)
        {
            image.Value.ShouldContain("alt=\"A synthetic test image of a mountain range at dawn\"");
            image.Value.ShouldContain("loading=\"lazy\"");
        }

        main.ShouldMatch("<h2 class=\"c-media-text__heading\"[^>]*>Media and text whose image has no alt text</h2>");
        main.ShouldContain("<h3>A third-level heading</h3>");
    }

    [Fact]
    public async Task Image_is_a_figure_with_its_caption_and_credit_and_is_left_out_without_alt_text()
    {
        var main = await MainAsync("/fixture-maximal/");

        CountOf(main, "<figure class=\"c-image\">").ShouldBe(1);
        main.ShouldContain("<span class=\"c-image__caption-text\">A caption that describes what the image shows and why it is here.</span>");
        main.ShouldContain("<span class=\"c-image__credit\">Credit: Synthetic Studio</span>");
        main.ShouldNotContain("This caption belongs to an image without alt text");

        var minimal = await MainAsync("/fixture-minimal/");
        minimal.ShouldContain("<figure class=\"c-image\">");
        minimal.ShouldNotContain("<figcaption class=\"c-image__caption\">");
    }

    [Fact]
    public async Task Quote_is_a_blockquote_with_its_attribution_outside_it()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldMatch("<figure class=\"c-quote\">\\s*<blockquote class=\"c-quote__text\">\\s*<p>A longer quotation[^<]*</p>\\s*<p>It has a second paragraph.</p>\\s*</blockquote>\\s*<figcaption class=\"c-quote__attribution\">\\s*<span class=\"c-quote__name\">Alex Example</span>\\s*<span class=\"c-quote__role\">Head of Examples, Sample Organisation</span>");
        (await MainAsync("/fixture-minimal/")).ShouldNotContain("c-quote__role");
    }

    [Fact]
    public async Task Key_figures_render_each_figure_as_value_then_label()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldMatch("<h2 class=\"c-key-figures__heading\"[^>]*>Maximal key figures</h2>");
        CountOf(main, "<li class=\"c-key-figure\">").ShouldBe(5);
        main.ShouldContain("<li class=\"c-key-figure\"><span class=\"c-key-figure__value\">98%</span> <span class=\"c-key-figure__label\">of pages pass the checks</span></li>");
        (await MainAsync("/fixture-minimal/")).ShouldNotContain("c-key-figures__heading");
    }

    [Fact]
    public async Task Callouts_write_out_their_tone_and_are_not_alerts()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldMatch("<div class=\"c-callout c-callout--info\">\\s*<p class=\"c-callout__tone\">Information</p>\\s*<h2 class=\"c-callout__heading\"[^>]*>Information callout</h2>");
        main.ShouldMatch("<div class=\"c-callout c-callout--note\">\\s*<p class=\"c-callout__tone\">Note</p>");
        main.ShouldMatch("<div class=\"c-callout c-callout--warning\">\\s*<p class=\"c-callout__tone\">Warning</p>");
        main.ShouldNotContain("role=\"alert\"");
    }

    [Fact]
    public async Task Link_list_keeps_safe_links_in_order_and_drops_unsafe_ones()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldMatch("<h2 class=\"c-link-list__heading\"[^>]*>Maximal link list</h2>");
        main.ShouldContain("<p class=\"c-link-list__intro\">Links to areas of the site, in the editor&#x27;s order.</p>");
        var list = Regex.Match(main, "<ul class=\"c-link-list__list\">(.*?)</ul>", RegexOptions.Singleline).Groups[1].Value;
        CountOf(list, "<li>").ShouldBe(3);
        list.IndexOf("Minimal fixture", StringComparison.Ordinal).ShouldBeLessThan(list.IndexOf("Empty fixture", StringComparison.Ordinal));
        list.ShouldNotContain("javascript:");
        list.ShouldContain("An external page<span class=\"visually-hidden\"> (opens in a new tab)</span>");
    }

    private async Task<string> MainAsync(string path)
    {
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);
        var start = html.IndexOf("<main", StringComparison.Ordinal);
        var end = html.IndexOf("</main>", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        return html[start..end];
    }

    private static int CountOf(string text, string value) => Regex.Count(text, Regex.Escape(value));

    [GeneratedRegex("<img class=\"c-media-text__image\"[^>]*>")]
    private static partial Regex MediaTextImage();
}
