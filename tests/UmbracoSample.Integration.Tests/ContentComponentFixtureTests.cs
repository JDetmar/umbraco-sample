using AngleSharp.Dom;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The page header, media and text, image, quote, key figures, callout and link list components on the seeded fixtures,
/// through the real stack (TST-05). The minimal fixture has each with required fields only; the maximal one fills every
/// field and adds the cases that must not render. Each check reads inside the component it names (<see cref="RenderedPage"/>).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ContentComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task A_leading_page_header_holds_the_only_h1()
    {
        var minimal = await site.Web.MainAsync("/fixture-minimal/");
        var maximal = await site.Web.MainAsync("/fixture-maximal/");

        var header = minimal.Only("c-page-header");
        header.Tag().ShouldBe("div");
        minimal.FirstElementChild.ShouldBe(header, "the page header is the first block");
        header.One("hgroup.c-page-header__titles > h1.c-page-header__title").Text().ShouldBe("Component fixture: minimal");
        header.One(".c-page-header__intro").Text().ShouldBe("Minimal page header introduction.");
        header.All(".c-page-header__eyebrow").ShouldBeEmpty();
        minimal.One("h1").Closest(".c-page-header").ShouldBe(header, "the banner holds the page's only h1");

        var full = maximal.Only("c-page-header");
        full.One(".c-page-header__titles").Children.Select(child => child.ClassName)
            .ShouldBe(["c-page-header__eyebrow", "c-page-header__title"], "the eyebrow comes before the title it introduces");
        full.One(".c-page-header__eyebrow").Text().ShouldBe("Fixtures");
        full.One("h1").Text().ShouldBe("Component fixture: maximal");
        full.One(".c-page-header__link a").Text().ShouldBe("Maximal page header link (opens in a new tab)");
        maximal.One("h1").Closest(".c-page-header").ShouldBe(full, "the banner holds the page's only h1");
        maximal.Text().ShouldNotContain("A page header that is not the first block is not shown.");
    }

    [Fact]
    public async Task Media_and_text_places_the_image_and_keeps_the_text_without_alt_text()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        main.Components("c-media-text").Count.ShouldBe(3);
        var left = main.Component("c-media-text", "Media and text with the image on the left");
        var right = main.Component("c-media-text", "Media and text with the image on the right");
        left.Tag().ShouldBe("section");
        right.Tag().ShouldBe("section");
        left.ClassList.ShouldBe(["c-media-text"]);
        right.ClassList.ShouldBe(["c-media-text", "c-media-text--image-right"]);
        foreach (var image in new[] { left, right }.Select(block => block.One("img.c-media-text__image")))
        {
            image.GetAttribute("alt").ShouldBe("Abstract circles and bars in blue, orange and grey");
            image.GetAttribute("loading").ShouldBe("lazy");
        }

        left.One(".c-media-text__text h3").Text().ShouldBe("A third-level heading");

        var withoutAlt = main.Component("c-media-text", "Media and text whose image has no alt text");
        withoutAlt.One(".c-media-text__heading").Tag().ShouldBe("h2");
        withoutAlt.All("img").ShouldBeEmpty("the block whose media has no alt text renders without its image");
        withoutAlt.One(".c-media-text__text").Text().ShouldBe("The image is left out; the text still shows.");
    }

    [Fact]
    public async Task Image_is_a_figure_with_its_caption_and_credit_and_is_left_out_without_alt_text()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var figure = main.Only("c-image");
        figure.Tag().ShouldBe("figure");
        var caption = figure.One("figcaption.c-image__caption");
        caption.One(".c-image__caption-text").Text().ShouldBe("A caption that describes what the image shows and why it is here.");
        caption.One(".c-image__credit").Text().ShouldBe("Credit: Synthetic Studio");
        main.Text().ShouldNotContain("This caption belongs to an image without alt text");

        var minimal = (await site.Web.MainAsync("/fixture-minimal/")).Only("c-image");
        minimal.Tag().ShouldBe("figure");
        minimal.All("figcaption").ShouldBeEmpty();
    }

    [Fact]
    public async Task Quote_is_a_blockquote_with_its_attribution_outside_it()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var quote = main.Only("c-quote");
        quote.Tag().ShouldBe("figure");
        quote.One("blockquote.c-quote__text").All("p").Select(paragraph => paragraph.Text()).ShouldBe(
        [
            "A longer quotation that runs across several lines, so the layout of the quotation and its attribution can be checked.",
            "It has a second paragraph.",
        ]);
        quote.Children.Select(child => child.Tag()).ShouldBe(["blockquote", "figcaption"], "the attribution follows the quotation, outside it");
        var attribution = quote.One("figcaption.c-quote__attribution");
        attribution.One(".c-quote__name").Text().ShouldBe("Alex Example");
        attribution.One(".c-quote__role").Text().ShouldBe("Head of Examples, Sample Organisation");

        (await site.Web.MainAsync("/fixture-minimal/")).Only("c-quote").All(".c-quote__role").ShouldBeEmpty();
    }

    [Fact]
    public async Task Key_figures_render_each_figure_as_value_then_label()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var figures = main.Component("c-key-figures", "Maximal key figures");
        figures.One(".c-key-figures__heading").Tag().ShouldBe("h2");
        var items = figures.All("li.c-key-figure");
        items.Count.ShouldBe(5);
        items[0].Children.Select(child => (child.ClassName, child.Text())).ShouldBe([("c-key-figure__value", "98%"), ("c-key-figure__label", "of pages pass the checks")]);
        items[0].Text().ShouldBe("98% of pages pass the checks", "the value and label read as one phrase");

        (await site.Web.MainAsync("/fixture-minimal/")).Only("c-key-figures").All(".c-key-figures__heading").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Information callout", "info", "Information")]
    [InlineData("Note callout", "note", "Note")]
    [InlineData("Warning callout", "warning", "Warning")]
    public async Task Callouts_write_out_their_tone_and_are_not_alerts(string heading, string tone, string label)
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var callout = main.Component("c-callout", heading);
        callout.Tag().ShouldBe("div", "a callout is part of the page, not a landmark");
        callout.ClassList.ShouldBe(["c-callout", $"c-callout--{tone}"]);
        var toneLabel = callout.FirstElementChild.ShouldNotBeNull();
        toneLabel.ClassName.ShouldBe("c-callout__tone", "the tone is read before the heading");
        toneLabel.Text().ShouldBe(label);
        callout.One(".c-callout__heading").Tag().ShouldBe("h2");
        main.All("[role='alert']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Link_list_keeps_safe_links_in_order_and_drops_unsafe_ones()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var list = main.Component("c-link-list", "Maximal link list");
        list.One(".c-link-list__heading").Tag().ShouldBe("h2");
        list.One(".c-link-list__intro").Text().ShouldBe("Links to areas of the site, in the editor's order.");
        var links = list.All(".c-link-list__list > li > a");
        links.Select(link => link.Text()).ShouldBe(["Minimal fixture", "Empty fixture", "An external page (opens in a new tab)"]);
        list.All("li").Count.ShouldBe(3, "the unsafe link is left out, not rendered without its link");
        links.Select(link => link.GetAttribute("href") ?? string.Empty)
            .ShouldAllBe(href => !href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase));
    }
}
