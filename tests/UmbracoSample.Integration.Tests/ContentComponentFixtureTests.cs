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
        header.One("img").ParentElement.ShouldBe(header, "the fixture file is a PNG, which is not offered as WebP");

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
        ShouldBeTheBannerImage(header.One("img"), "Abstract circles and bars in blue, orange and grey", "hero-with-alt.png", 1200, 675, [400, 800, 1200]);
        var title = main.All("h1").ShouldHaveSingleItem();
        title.Closest(".c-page-header").ShouldBe(header);
        title.ClassList.ToArray().ShouldBe(["visually-hidden"], customMessage: "hidden from view, not from the accessibility tree");
        title.Text().ShouldBe("Page header fixture: a hidden title");
        header.All(".c-page-header__eyebrow, .c-page-header__intro, .c-page-header__link, .c-page-header__title").ShouldBeEmpty();
    }

    /// <summary>
    /// The markup of contracts/page-header-video.md: the image, then the video over it, then the text, then the control,
    /// so the control follows the text in the tab order. The video and the control are hidden until the script shows them.
    /// </summary>
    [Theory]
    [InlineData("/fixture-page-header-video/", "/media/fixtures/page-header-video.mp4", true)]
    [InlineData("/fixture-page-header-video-white/", "/media/fixtures/page-header-white.mp4", true)]
    [InlineData("/fixture-page-header-video-title-only/", "/media/fixtures/page-header-white.mp4", false)]
    public async Task A_background_video_lies_between_the_image_and_the_text_and_is_hidden_with_its_control(string path, string file, bool centred)
    {
        var main = await site.Web.MainAsync(path);

        var header = main.Only("c-page-header");
        string[] centredModifier = centred ? ["c-page-header--centred"] : [];
        header.ClassList.ShouldBe(["c-page-header", "c-page-header--on-image", .. centredModifier, "c-page-header--video"]);
        header.Children.Select(child => child.ClassName)
            .ShouldBe(["c-page-header__image", "c-page-header__video", "c-page-header__body", "c-page-header__control"]);

        var video = header.One("video");
        video.Attributes.ToDictionary(attribute => attribute.Name, attribute => attribute.Value).ShouldBe(
            new Dictionary<string, string>
            {
                ["class"] = "c-page-header__video",
                ["data-page-header-video"] = "",
                ["src"] = file,
                ["muted"] = "",
                ["playsinline"] = "",
                ["preload"] = "none",
                ["aria-hidden"] = "true",
                ["hidden"] = "",
            },
            ignoreOrder: true,
            customMessage: "no autoplay, loop, controls or poster");
        video.Children.ShouldBeEmpty();

        var control = header.One("button");
        control.Attributes.ToDictionary(attribute => attribute.Name, attribute => attribute.Value).ShouldBe(
            new Dictionary<string, string> { ["type"] = "button", ["class"] = "c-page-header__control", ["hidden"] = "" },
            ignoreOrder: true,
            customMessage: "the name says what it does, so no aria-pressed");
        control.Text().ShouldBe("Play background video");
        control.One("svg").GetAttribute("aria-hidden").ShouldBe("true");

        main.All("h1").ShouldHaveSingleItem().Closest(".c-page-header__body").ShouldNotBeNull();
    }

    /// <summary>
    /// The banner's image: its media item's alt text, requested and sized at <paramref name="width"/> by
    /// <paramref name="height"/>, the four widths with a sizes that matches the banner, and loaded at once, because it is
    /// usually the largest paint. A file narrower than the 1600 px request is served at its own width and never offered
    /// wider (<paramref name="widths"/>): hero-with-alt.png is 1200 by 675 px, page-header-white.png 1600 by 900 px.
    /// </summary>
    private static void ShouldBeTheBannerImage(IElement image, string alt, string file, int width, int height, int[]? widths = null)
    {
        image.ClassName.ShouldBe("c-page-header__image");
        image.GetAttribute("alt").ShouldBe(alt);
        image.GetAttribute("src").ShouldNotBeNull().ShouldContain(file);
        image.GetAttribute("src").ShouldNotBeNull().ShouldContain($"width={width}&");
        image.GetAttribute("width").ShouldBe(width.ToString(System.Globalization.CultureInfo.InvariantCulture));
        image.GetAttribute("height").ShouldBe(height.ToString(System.Globalization.CultureInfo.InvariantCulture));
        image.HasAttribute("loading").ShouldBeFalse("the banner image is not lazy-loaded");
        image.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 74rem, calc(100vw - 2rem)");
        var candidates = image.GetAttribute("srcset").ShouldNotBeNull().Split(", ");
        candidates.Select(candidate => candidate[(candidate.LastIndexOf(' ') + 1)..]).ShouldBe((widths ?? [400, 800, 1200, 1600]).Select(w => $"{w}w"));
        foreach (var parts in candidates.Select(candidate => candidate.Split(' ')))
        {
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
            SrcSetWidths(image).ShouldBe([400, 800, 1200], "hero-with-alt.png is 1200 px wide");
            image.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw");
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
        SrcSetWidths(minimal.One("img")).ShouldBe([400, 800, 1200], "the image spans the column; the fixture file is 1200 px wide");
        minimal.One("img").GetAttribute("sizes").ShouldBe("(min-width: 76rem) 74rem, 100vw");
    }

    /// <summary>
    /// A JPEG photograph is offered as WebP in front of its JPEG (docs/components/image.md, "WebP"). The fixture file is
    /// fixtures/photograph.jpg, 800 by 450 px, so the image block requested at 1600 offers 400 and 800 in both formats.
    /// Expected values are literals (ES-004); one WebP candidate is fetched, so the signature and the encoder are real.
    /// </summary>
    [Fact]
    public async Task A_jpeg_photograph_is_offered_as_webp_in_front_of_its_jpeg()
    {
        var figure = (await site.Web.MainAsync("/fixture-image-jpeg/")).Only("c-image");

        var picture = figure.All("picture").ShouldHaveSingleItem();
        picture.Children.Select(child => child.LocalName).ShouldBe(["source", "img"], customMessage: "the WebP source comes before the JPEG it stands in for");
        var source = picture.Children[0];
        var image = picture.Children[1];

        image.ClassName.ShouldBe("c-image__image");
        image.GetAttribute("alt").ShouldBe("A dark disc and a white rectangle on a blue gradient");
        image.GetAttribute("width").ShouldBe("800");
        image.GetAttribute("height").ShouldBe("450");
        image.GetAttribute("loading").ShouldBe("lazy");
        var src = image.GetAttribute("src").ShouldNotBeNull();
        src.ShouldStartWith("/media/fixtures/photograph.jpg?");
        src.ShouldNotContain("format=");
        SrcSetWidths(image).ShouldBe([400, 800], "the fixture file is 800 px wide");
        image.GetAttribute("srcset").ShouldNotBeNull().ShouldNotContain("format=");
        image.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 74rem, 100vw");

        source.GetAttribute("type").ShouldBe("image/webp");
        source.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 74rem, 100vw");
        var candidates = source.GetAttribute("srcset").ShouldNotBeNull().Split(", ").Select(candidate => candidate.Split(' ')).ToList();
        candidates.ShouldAllBe(parts => parts.Length == 2);
        candidates.Select(parts => parts[1]).ShouldBe(["400w", "800w"], customMessage: "the same widths as the JPEG");
        foreach (var parts in candidates)
        {
            parts[0].ShouldStartWith("/media/fixtures/photograph.jpg?", Case.Sensitive, parts[0]);
            parts[0].ShouldContain($"width={parts[1][..^1]}&", Case.Sensitive, parts[0]);
            parts[0].ShouldContain("format=webp", Case.Sensitive, parts[0]);
            parts[0].ShouldContain("autoorient=true", Case.Sensitive, "a browser ignores the EXIF orientation of a WebP, so the pixels are turned");
            parts[0].ShouldContain("hmac=", Case.Sensitive, parts[0]);
        }

        using var response = await site.Web.GetAsync(candidates[1][0], TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, candidates[1][0]);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("image/webp");
    }

    /// <summary>
    /// The widths a <c>srcset</c> offers, after checking that each candidate is the image's own crop URL at that width,
    /// signed like the <c>src</c>.
    /// </summary>
    internal static int[] SrcSetWidths(IElement image)
    {
        var path = (image.GetAttribute("src") ?? string.Empty).Split('?')[0];
        return [.. (image.GetAttribute("srcset") ?? string.Empty).Split(", ").Select(candidate =>
        {
            var parts = candidate.Split(' ');
            parts.Length.ShouldBe(2, candidate);
            var width = int.Parse(parts[1].TrimEnd('w'), System.Globalization.CultureInfo.InvariantCulture);
            parts[0].ShouldStartWith(path + "?", Case.Sensitive, candidate);
            parts[0].ShouldContain($"width={width}&", Case.Sensitive, candidate);
            parts[0].ShouldContain("hmac=", Case.Sensitive, candidate);
            return width;
        })];
    }

    /// <summary>
    /// Each content image offers the smaller widths below its request (400, 800 and 1200, then the file's own width or
    /// the request, whichever is smaller) with the sizes of its stylesheet, and its src asks for the last of them at the
    /// size it is served at. Expected values are literals: every image here is hero-with-alt.png, 1200 by 675 px, so a
    /// block requested at 1600 is served at 1200 by 675, and a card or article requested at 800 at 800 by 450.
    /// </summary>
    [Theory]
    [InlineData("/fixture-minimal/", "img.c-image__image", 1, new[] { 400, 800, 1200 }, 675, "(min-width: 76rem) 74rem, 100vw")]
    [InlineData("/fixture-maximal/", "img.c-hero__image", 1, new[] { 400, 800, 1200 }, 675, "(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw")]
    [InlineData("/fixture-minimal/", "img.c-media-text__image", 1, new[] { 400, 800, 1200 }, 675, "(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw")]
    [InlineData("/fixture-minimal/", "img.c-article-card__image", 1, new[] { 400, 800 }, 450, "(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw")]
    [InlineData("/fixture-articles/", "img.c-article-card__image", 3, new[] { 400, 800 }, 450, "(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw")]
    [InlineData("/fixture-articles/designing-forms-everyone-can-finish/", "img.c-article__image", 1, new[] { 400, 800 }, 450, "(min-width: 50rem) 50rem, 100vw")]
    [InlineData("/fixture-expertise/", "img.c-page-card__image", 2, new[] { 400, 800 }, 450, "(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw")]
    public async Task Each_content_image_offers_its_smaller_widths_with_the_sizes_of_its_stylesheet(string path, string selector, int count, int[] widths, int height, string sizes)
    {
        var images = (await MainShowingAsync(site, path, selector, count)).All(selector);

        images.Count.ShouldBe(count, $"{selector} on {path}");
        foreach (var image in images)
        {
            SrcSetWidths(image).ShouldBe(widths, image.OuterHtml);
            image.GetAttribute("sizes").ShouldBe(sizes, image.OuterHtml);
            RequestedWidth(image.GetAttribute("src")).ShouldBe(widths[^1], "the src is the widest candidate, the file's own width or the request");
            image.GetAttribute("width").ShouldBe(widths[^1].ToString(System.Globalization.CultureInfo.InvariantCulture));
            image.GetAttribute("height").ShouldBe(height.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Every seeded portrait is 240 px wide, narrower than every candidate, so it offers no srcset and no sizes, and its
    /// src asks for the file's own width, not the 480 px request.
    /// </summary>
    [Theory]
    [InlineData("/fixture-leadership/", "img.c-person-card__photo")]
    [InlineData("/people/alex-example/", "img.c-person__photo")]
    public async Task A_portrait_narrower_than_every_candidate_is_served_at_its_own_width_alone(string path, string selector)
    {
        var images = (await site.Web.MainAsync(path)).All(selector);

        images.ShouldNotBeEmpty($"{path} shows portraits");
        foreach (var image in images)
        {
            image.HasAttribute("srcset").ShouldBeFalse(image.OuterHtml);
            image.HasAttribute("sizes").ShouldBeFalse(image.OuterHtml);
            RequestedWidth(image.GetAttribute("src")).ShouldBe(240, image.OuterHtml);
            image.GetAttribute("width").ShouldBe("240");
            image.GetAttribute("height").ShouldBe("240");
        }
    }

    /// <summary>The width a crop URL asks the image pipeline for, from its <c>width</c> query parameter.</summary>
    internal static int RequestedWidth(string? url)
    {
        var match = System.Text.RegularExpressions.Regex.Match(url ?? string.Empty, "[?&]width=(?<width>[0-9]+)(&|$)");
        match.Success.ShouldBeTrue($"{url} asks for a width");
        return int.Parse(match.Groups["width"].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The page's main element once it shows <paramref name="count"/> of <paramref name="selector"/>, or after the
    /// deadline so the caller's assertions name what is missing. ES-043: a bounded wait on a condition, not a sleep:
    /// article cards appear once the article index fills in the background after the first-boot import.
    /// </summary>
    internal static async Task<IElement> MainShowingAsync(SiteFixture site, string path, string selector, int count)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(2);
        while (true)
        {
            var main = await site.Web.MainAsync(path);
            if (main.All(selector).Count >= count || DateTimeOffset.UtcNow > deadline)
            {
                return main;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        }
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
