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
        header.ClassList.ToArray().ShouldBe(["c-page-header"], customMessage: "no layout set is the panel");
        header.One("hgroup.c-page-header__titles > h1.c-page-header__title").Text().ShouldBe("Component fixture: minimal");
        header.All(".c-page-header__intro").ShouldBeEmpty("an empty intro leaves no empty paragraph");
        header.All(".c-page-header__eyebrow, .c-page-header__link, img, .c-page-header__body").ShouldBeEmpty();
        minimal.One("h1").Closest(".c-page-header").ShouldBe(header, "the banner holds the page's only h1");

        var full = maximal.Only("c-page-header");
        full.One(".c-page-header__titles").Children.Select(child => child.ClassName)
            .ShouldBe(["c-page-header__eyebrow", "c-page-header__title"], "the eyebrow comes before the title it introduces");
        full.ClassList.ShouldBe(["c-page-header"]);
        full.One(".c-page-header__eyebrow").Text().ShouldBe("Fixtures");
        full.One(".c-page-header__intro").Text().ShouldStartWith("An introduction to the maximal fixture");
        full.One("h1").Text().ShouldBe("Component fixture: maximal");
        full.One(".c-page-header__link a").Text().ShouldBe("Maximal page header link (opens in a new tab)");
        maximal.One("h1").Closest(".c-page-header").ShouldBe(full, "the banner holds the page's only h1");
        maximal.Text().ShouldNotContain("A page header that is not the first block is not shown.");
    }

    [Fact]
    public async Task A_page_header_centres_every_field_on_its_image()
    {
        var main = await site.Web.MainAsync("/fixture-page-header-on-image/");

        var header = main.Only("c-page-header");
        main.FirstElementChild.ShouldBe(header);
        header.ClassList.ShouldBe(["c-page-header", "c-page-header--on-image", "c-page-header--centred"]);
        header.Children.Select(child => child.ClassName).ShouldBe(["c-page-header__image", "c-page-header__body"], customMessage: "the image first, then the text on it");
        ShouldBeTheBannerImage(header.One("img"), "A plain white field with nothing in it", "page-header-white.png", 1600, 900);

        var body = header.One(".c-page-header__body");
        body.One(".c-page-header__titles").Children.Select(child => child.ClassName).ShouldBe(["c-page-header__eyebrow", "c-page-header__title"]);
        body.One(".c-page-header__eyebrow").Text().ShouldBe("Fixtures");
        body.One("h1").Text().ShouldBe("Page header fixture: the title centred on an image, with every field");
        body.One(".c-page-header__intro").Text().ShouldStartWith("The longest introduction a page header fixture holds");
        body.One(".c-page-header__link a").Text().ShouldBe("Page header link on an image (opens in a new tab)");
        main.All("h1").ShouldHaveSingleItem().ShouldBe(body.One("h1"));
    }

    [Fact]
    public async Task A_page_header_can_hold_only_the_title_on_its_image()
    {
        var main = await site.Web.MainAsync("/fixture-page-header-title-only/");

        var header = main.Only("c-page-header");
        header.ClassList.ToArray().ShouldBe(["c-page-header", "c-page-header--on-image"], customMessage: "start alignment has no modifier of its own");
        ShouldBeTheBannerImage(header.One("img"), "A plain white field with nothing in it", "page-header-white.png", 1600, 900);
        header.One(".c-page-header__body > hgroup > h1.c-page-header__title").Text().ShouldBe("Page header fixture: only the title, on an image");
        header.All(".c-page-header__eyebrow, .c-page-header__intro, .c-page-header__link").ShouldBeEmpty("no empty paragraph for what the editor left out");
    }

    [Fact]
    public async Task A_hidden_title_is_still_the_page_s_only_h1()
    {
        var main = await site.Web.MainAsync("/fixture-page-header-hidden-title/");

        var header = main.Only("c-page-header");
        header.ClassList.ShouldBe(["c-page-header", "c-page-header--on-image"]);
        ShouldBeTheBannerImage(header.One("img"), "Abstract circles and bars in blue, orange and grey", "hero-with-alt.png", 1600, 900);
        var title = main.All("h1").ShouldHaveSingleItem();
        title.Closest(".c-page-header").ShouldBe(header);
        title.ClassList.ToArray().ShouldBe(["visually-hidden"], customMessage: "hidden from view, not from the accessibility tree");
        title.Text().ShouldBe("Page header fixture: a hidden title");
        header.All(".c-page-header__eyebrow, .c-page-header__intro, .c-page-header__link, .c-page-header__title").ShouldBeEmpty();
    }

    /// <summary>
    /// The banner's image: its media item's alt text, its size for the 1600 px request, the four widths with a sizes
    /// that matches the banner, and loaded at once, because it is usually the largest paint.
    /// </summary>
    private static void ShouldBeTheBannerImage(IElement image, string alt, string file, int width, int height)
    {
        image.ClassName.ShouldBe("c-page-header__image");
        image.GetAttribute("alt").ShouldBe(alt);
        image.GetAttribute("src").ShouldNotBeNull().ShouldContain(file);
        image.GetAttribute("src").ShouldNotBeNull().ShouldContain("width=1600");
        image.GetAttribute("width").ShouldBe(width.ToString(System.Globalization.CultureInfo.InvariantCulture));
        image.GetAttribute("height").ShouldBe(height.ToString(System.Globalization.CultureInfo.InvariantCulture));
        image.HasAttribute("loading").ShouldBeFalse("the banner image is not lazy-loaded");
        image.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 74rem, calc(100vw - 2rem)");
        var candidates = image.GetAttribute("srcset").ShouldNotBeNull().Split(", ");
        candidates.Select(candidate => candidate[(candidate.LastIndexOf(' ') + 1)..]).ShouldBe(["400w", "800w", "1200w", "1600w"]);
        foreach (var candidate in candidates)
        {
            var parts = candidate.Split(' ');
            parts[0].ShouldContain(file);
            parts[0].ShouldContain($"width={parts[1][..^1]}");
        }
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
