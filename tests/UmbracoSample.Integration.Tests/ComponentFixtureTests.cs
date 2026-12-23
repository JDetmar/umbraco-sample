using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Shouldly;
using UmbracoSample.Tests.Support;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Renders the seeded component fixtures through the real stack (TST-05): empty, minimal and maximal content
/// for every component, plus the page-level accessibility rules the components promise (CMP-04, ES-035). Each check
/// reads the component it is about (<see cref="RenderedPage"/>), so it cannot pass on markup from a neighbouring block.
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ComponentFixtureTests(SiteFixture site)
{
    private const string MaximalHero = "Maximal hero with a long heading that wraps onto a second line on narrow screens";

    [Fact]
    public async Task Empty_fixture_renders_only_the_page_heading()
    {
        var main = await site.Web.MainAsync("/fixture-empty/");

        main.One("h1").Text().ShouldBe("Component fixture: empty");
        foreach (var component in PageComponents.All)
        {
            main.Components(component.Root).ShouldBeEmpty(component.Alias);
        }
    }

    [Fact]
    public async Task Minimal_fixture_renders_every_component_with_required_fields_only()
    {
        var main = await MainWithEveryComponentAsync("/fixture-minimal/", PageComponents.Minimal);

        foreach (var component in PageComponents.On(PageComponents.Minimal))
        {
            main.Components(component.Root).ShouldNotBeEmpty(component.Alias);
        }

        var callout = main.Only("c-callout");
        callout.ClassList.ShouldContain("c-callout--info", "a callout without a tone is informational");
        callout.One(".c-callout__tone").Text().ShouldBe("Information");

        var hero = main.Only("c-hero");
        var heroHeading = hero.One(".c-hero__heading");
        heroHeading.Tag().ShouldBe("h2");
        heroHeading.Text().ShouldBe("Minimal hero");
        hero.All(".c-hero__intro").ShouldBeEmpty();
        hero.All(".c-hero__image").ShouldBeEmpty();

        main.Only("c-rich-text").One("p").Text().ShouldBe("Minimal rich text.");

        var cards = main.Only("c-card-grid");
        cards.All(".c-card-grid__heading").ShouldBeEmpty();
        cards.One(".c-card__title").Tag().ShouldBe("h2", "without a grid heading, card titles are level 2");

        var action = main.Only("c-cta").One(".c-cta__action a");
        action.GetAttribute("href").ShouldBe("/");
        action.Text().ShouldBe("Minimal link");
    }

    [Fact]
    public async Task Maximal_fixture_renders_every_field()
    {
        var main = await MainWithEveryComponentAsync("/fixture-maximal/", PageComponents.Maximal);

        foreach (var component in PageComponents.On(PageComponents.Maximal))
        {
            main.Components(component.Root).ShouldNotBeEmpty(component.Alias);
        }

        main.Component("c-hero", MaximalHero).All(".c-hero__intro").ShouldHaveSingleItem();

        var richText = main.Only("c-rich-text");
        richText.All("h3").Select(heading => heading.Text()).ShouldContain("Third-level heading");
        richText.All("blockquote").ShouldNotBeEmpty();

        var grid = main.Component("c-card-grid", "Maximal card grid");
        grid.One(".c-card-grid__heading").Tag().ShouldBe("h2");
        var cards = grid.All(".c-card");
        cards.Count.ShouldBe(3);
        cards.Select(card => card.One(".c-card__title").Tag()).ShouldAllBe(tag => tag == "h3", "under a grid heading, card titles are level 3");

        main.Component("c-cta", "Maximal call to action").One(".c-cta__text").Text().ShouldBe("Supporting text for the call to action.");
    }

    [Fact]
    public async Task Call_to_action_reads_heading_text_then_its_one_link()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var cta = main.Component("c-cta", "Maximal call to action");
        ReadingOrder(cta).ShouldBe(["c-cta__heading", "c-cta__text", "c-cta__action"], "the action comes after what it asks the reader to act on");
        cta.One(".c-cta__heading").Tag().ShouldBe("h2");
        var link = cta.One(".c-cta__action > a");
        link.GetAttribute("href").ShouldBe("https://example.com/start");
        link.Text().ShouldBe("Get started");
        link.HasAttribute("target").ShouldBeFalse("this link opens in the same tab");
        cta.All("a").ShouldHaveSingleItem("a call to action has one action");

        var minimal = (await site.Web.MainAsync("/fixture-minimal/")).Component("c-cta", "Minimal call to action");
        ReadingOrder(minimal).ShouldBe(["c-cta__heading", "c-cta__action"], "without text, the heading leads straight to the action");
    }

    [Fact]
    public async Task Rich_text_keeps_the_editor_s_structure_and_inline_formatting()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var richText = main.Only("c-rich-text");
        richText.HasAttribute("role").ShouldBeFalse("rich text adds no landmark of its own");
        richText.Children.Select(child => child.Tag()).ShouldBe(["h2", "p", "h3", "ul", "ol", "blockquote"], "the editor's markup, with no heading or wrapper added");
        richText.Children[0].Text().ShouldBe("Second-level heading");
        var paragraph = richText.Children[1];
        paragraph.Text().ShouldBe("Paragraph with bold, italic and a link.");
        paragraph.One("strong").Text().ShouldBe("bold");
        paragraph.One("em").Text().ShouldBe("italic");
        var link = paragraph.One("a");
        link.GetAttribute("href").ShouldBe("https://example.com/");
        link.Text().ShouldBe("a link");
        richText.Children[2].Text().ShouldBe("Third-level heading");
        richText.All("ul > li").Select(item => item.Text()).ShouldBe(["First item", "Second item"]);
        richText.All("ol > li").Select(item => item.Text()).ShouldBe(["Step one", "Step two"]);
        richText.One("blockquote > p").Text().ShouldBe("A quotation.");
    }

    [Fact]
    public async Task Hero_and_card_links_follow_the_link_rules()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var heroLink = main.Component("c-hero", MaximalHero).One(".c-hero__link > a");
        heroLink.GetAttribute("href").ShouldBe("https://example.com/");
        heroLink.GetAttribute("target").ShouldBe("_blank");
        heroLink.Text().ShouldBe("Maximal hero link (opens in a new tab)");
        (await site.Web.MainAsync("/fixture-minimal/")).Only("c-hero").All("a").ShouldBeEmpty("a hero without a link has none");

        var titles = main.Component("c-card-grid", "Maximal card grid").All(".c-card__title");
        titles.Count.ShouldBe(3);
        // The fixture's links are named "Read about card one" and "Read about card two", so these fail if a card shows
        // its link's name instead of its title.
        var relativeLink = titles[0].One("a");
        relativeLink.GetAttribute("href").ShouldBe("/fixture-minimal/");
        relativeLink.HasAttribute("target").ShouldBeFalse();
        relativeLink.Text().ShouldBe("Card one", "the card's title is its link text");
        var external = titles[1].One("a");
        external.GetAttribute("href").ShouldBe("https://example.com/two");
        external.GetAttribute("target").ShouldBe("_blank");
        external.Text().ShouldBe("Card two (opens in a new tab)");
        titles[2].All("a").ShouldBeEmpty("a card without a link has a plain title");
        titles[2].Text().ShouldBe("Card three without a link");
    }

    [Fact]
    public async Task Hero_image_renders_with_its_alt_text_and_is_omitted_without_one()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var image = main.Component("c-hero", MaximalHero).One("img.c-hero__image");
        image.GetAttribute("alt").ShouldBe("Abstract circles and bars in blue, orange and grey");
        image.GetAttribute("src").ShouldStartWith("/media/fixtures/hero-with-alt.png?");
        image.GetAttribute("width").ShouldBe("1200", "the file is 1200 by 675 px and is never enlarged to the 1600 px request");
        image.GetAttribute("height").ShouldBe("675", "the media item's pixel size reserves the image's space");
        ContentComponentFixtureTests.SrcSetWidths(image).ShouldBe([400, 800, 1200]);
        image.GetAttribute("sizes").ShouldBe("(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw");

        var withoutAlt = main.Component("c-hero", "Hero whose image has no alt text");
        withoutAlt.One(".c-hero__heading").Tag().ShouldBe("h2");
        withoutAlt.All("img").ShouldBeEmpty("the hero whose media has no alt text renders without an image");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fixture-maximal/")]
    [InlineData("/leadership/")]
    public async Task Every_image_has_a_width_and_height_so_the_page_does_not_shift_as_it_loads(string path)
    {
        var main = await site.Web.MainAsync(path);

        var images = main.All("img");
        images.ShouldNotBeEmpty($"{path} is expected to show images");
        images.Where(image => !IsPixelSize(image.GetAttribute("width")) || !IsPixelSize(image.GetAttribute("height")))
            .Select(image => image.OuterHtml)
            .ShouldBeEmpty("an image without width and height moves the content below it when it loads (CLS)");
    }

    /// <summary>
    /// No image's src or srcset candidate asks for more pixels than its file has, so the image pipeline never enlarges
    /// one. The oracle is the file itself: its width from its PNG header, not from the media item. Each candidate's own
    /// URL is read for the width it asks for (<see cref="ContentComponentFixtureTests.SrcSetWidths"/>). A route whose
    /// cards come from the article index, or whose images are the point of the row, names what it must show first
    /// (<paramref name="ready"/>, at least <paramref name="count"/>), so the check never passes on a page with those
    /// images missing; the assertions run on the same response it waited for.
    /// </summary>
    [Theory]
    [InlineData("/fixture-minimal/", "img.c-article-card__image", 1)]
    [InlineData("/fixture-maximal/", "img.c-hero__image", 1)]
    [InlineData("/fixture-page-header-on-image/", "img", 0)]
    [InlineData("/fixture-page-header-title-only/", "img", 0)]
    [InlineData("/fixture-page-header-hidden-title/", "img", 0)]
    [InlineData("/fixture-page-header-video/", "img", 0)]
    [InlineData("/fixture-page-header-video-white/", "img", 0)]
    [InlineData("/fixture-page-header-video-title-only/", "img", 0)]
    [InlineData("/fixture-form/", "img", 0)]
    [InlineData("/fixture-articles/", "img.c-article-card__image", 3)]
    [InlineData("/fixture-articles/?page=2", ".c-article-card", 3)]
    [InlineData("/fixture-articles/designing-forms-everyone-can-finish/", "img.c-article__image", 1)]
    [InlineData("/fixture-articles/case-study-a-faster-listing-page/", "img.c-article__image", 1)]
    [InlineData("/fixture-articles/case-study-removing-third-party-scripts/", "img.c-article__image", 1)]
    [InlineData("/fixture-leadership/", "img.c-person-card__photo", 1)]
    [InlineData("/fixture-leadership-single/", "img", 0)]
    [InlineData("/fixture-offices/", "img", 0)]
    [InlineData("/fixture-offices/northbridge-office/", "img", 0)]
    [InlineData("/fixture-expertise/", "img.c-page-card__image", 2)]
    [InlineData("/fixture-expertise/manufacturing/", "img.c-article-card__image", 1)]
    [InlineData("/fixture-expertise/risk-advisory/", ".c-article-card", 2)]
    [InlineData("/fixture-expertise/project-delivery/", "img", 0)]
    [InlineData("/fixture-expertise/data-services/", "img.c-page-card__image", 1)]
    [InlineData("/fixture-expertise/public-sector/", "img.c-page-card__image", 1)]
    [InlineData("/fixture-search-body/", "img", 0)]
    [InlineData("/people/alex-example/", "img.c-person__photo", 1)]
    public async Task No_image_asks_for_more_pixels_than_its_file_has(string path, string ready, int count)
    {
        var main = await ContentComponentFixtureTests.MainShowingAsync(site, path, ready, count);
        main.All(ready).Count.ShouldBeGreaterThanOrEqualTo(count, $"{path} shows {ready}");
        var files = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var image in main.All("img"))
        {
            var src = image.GetAttribute("src").ShouldNotBeNull(image.OuterHtml);
            var file = src.Split('?')[0];
            if (!files.TryGetValue(file, out var fileWidth))
            {
                fileWidth = files[file] = await PngWidthAsync(file);
            }

            var requested = ContentComponentFixtureTests.RequestedWidth(src);
            requested.ShouldBeLessThanOrEqualTo(fileWidth, $"{path}: the src of {file}, {fileWidth} px wide");
            image.GetAttribute("width").ShouldBe(requested.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{path}: {image.OuterHtml}");
            if (image.HasAttribute("srcset"))
            {
                ContentComponentFixtureTests.SrcSetWidths(image)
                    .ShouldAllBe(width => width <= fileWidth, $"{path}: the srcset of {file}, {fileWidth} px wide");
            }
        }
    }

    /// <summary>The width of the original file at <paramref name="path"/>, big-endian at offset 16 of its PNG header.</summary>
    private async Task<int> PngWidthAsync(string path)
    {
        using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, path);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        bytes.Length.ShouldBeGreaterThanOrEqualTo(24, path);
        bytes.Take(8).ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, $"{path} is not a PNG: every seed image is, and this check reads only PNG headers");
        return (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
    }

    [Fact]
    public async Task Text_fields_are_html_encoded()
    {
        var html = await site.Web.GetStringAsync("/fixture-maximal/", TestContext.Current.CancellationToken);

        // The raw markup is the oracle here: encoding is about the bytes sent, which a parsed document hides.
        html.ShouldContain("Encoding check: Tom &amp; &quot;Jerry&quot; &lt;script&gt;alert(1)&lt;/script&gt;");
        html.ShouldNotContain("<script>alert(1)</script>");

        var main = RenderedPage.MainOf(html);
        main.Component("c-card-grid", "Maximal card grid").All(".c-card__text").Select(text => text.Text())
            .ShouldContain("Encoding check: Tom & \"Jerry\" <script>alert(1)</script>", "the reader sees the text as typed");
        main.All("script").ShouldBeEmpty();
    }

    [Fact]
    public async Task Links_that_open_a_new_tab_say_so_and_cannot_reach_back()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var newTabLinks = main.All("a[target='_blank']");
        newTabLinks.ShouldNotBeEmpty();
        foreach (var link in newTabLinks)
        {
            (link.GetAttribute("rel") ?? string.Empty).Split(' ').ShouldBe(["noopener", "noreferrer"], ignoreOrder: true, link.OuterHtml);
            link.One(".visually-hidden").Text().ShouldBe("(opens in a new tab)", link.OuterHtml);
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fixture-empty/")]
    [InlineData("/fixture-minimal/")]
    [InlineData("/fixture-maximal/")]
    [InlineData("/fixture-page-header-on-image/")]
    [InlineData("/fixture-page-header-title-only/")]
    [InlineData("/fixture-page-header-hidden-title/")]
    [InlineData("/fixture-page-header-video/")]
    [InlineData("/fixture-page-header-video-white/")]
    [InlineData("/fixture-page-header-video-title-only/")]
    [InlineData("/fixture-form/")]
    [InlineData("/contact/")]
    [InlineData("/fixture-articles/")]
    [InlineData("/fixture-articles/?page=2")]
    [InlineData("/fixture-articles/designing-forms-everyone-can-finish/")]
    [InlineData("/fixture-leadership/")]
    [InlineData("/fixture-leadership-single/")]
    [InlineData("/people/alex-example/")]
    [InlineData("/fixture-offices/")]
    [InlineData("/fixture-offices/northbridge-office/")]
    [InlineData("/fixture-expertise/")]
    [InlineData("/fixture-expertise/manufacturing/")]
    [InlineData("/fixture-expertise/risk-advisory/")]
    [InlineData("/fixture-expertise/project-delivery/")]
    [InlineData("/enterprise-advisory/")]
    [InlineData("/enterprise-advisory/financial-services/")]
    [InlineData("/enterprise-advisory/risk-and-compliance/")]
    [InlineData("/workforce-solutions/")]
    [InlineData("/sustainability/")]
    [InlineData("/our-story/")]
    [InlineData("/news-and-resources/")]
    [InlineData("/news-and-insights/")]
    [InlineData("/news-and-insights/five-questions-to-ask-before-a-transformation/")]
    [InlineData("/media-centre/")]
    [InlineData("/leadership/")]
    [InlineData("/offices/")]
    [InlineData("/careers/")]
    [InlineData("/careers/graduate-programme/")]
    [InlineData("/privacy-notice/")]
    [InlineData("/search/")]
    [InlineData("/search/?q=synthetic")]
    [InlineData("/search/?q=zzyzx")]
    [InlineData("/fixture-search-body/")]
    public async Task Every_page_has_one_h1_and_never_skips_a_heading_level(string path)
    {
        var page = await site.Web.DocumentAsync(path);
        var levels = page.QuerySelectorAll("h1, h2, h3, h4, h5, h6")
            .Select(heading => heading.LocalName[1] - '0')
            .ToList();

        levels.Count(level => level == 1).ShouldBe(1);
        levels[0].ShouldBe(1);
        for (var i = 1; i < levels.Count; i++)
        {
            (levels[i] - levels[i - 1]).ShouldBeLessThanOrEqualTo(1, $"{path}: h{levels[i - 1]} is followed by h{levels[i]}");
        }
    }

    /// <summary>
    /// The page's main element once every component listed for it renders, or after the deadline so the caller's
    /// assertions name what is missing. ES-043: a bounded wait on a condition, not a sleep: the content list is empty,
    /// and so left out, until the article index fills in the background after the first-boot import.
    /// </summary>
    private async Task<IElement> MainWithEveryComponentAsync(string path, string fixturePage)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(2);
        var expected = PageComponents.On(fixturePage).Select(component => component.Root).ToList();
        var main = await site.Web.MainAsync(path);
        while (!expected.TrueForAll(root => main.Components(root).Count > 0) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            main = await site.Web.MainAsync(path);
        }

        return main;
    }

    /// <summary>The parts of a call to action in document order, by their first class, whatever wraps them.</summary>
    private static IEnumerable<string> ReadingOrder(IElement cta) =>
        cta.All(".c-cta__heading, .c-cta__text, .c-cta__action").Select(part => part.ClassList[0] ?? string.Empty);

    private static bool IsPixelSize(string? value) => value is not null && PixelSize().IsMatch(value);

    [GeneratedRegex("^[1-9][0-9]*$")]
    private static partial Regex PixelSize();
}
