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
    public async Task Hero_image_renders_with_its_alt_text_and_is_omitted_without_one()
    {
        var main = await site.Web.MainAsync("/fixture-maximal/");

        var image = main.Component("c-hero", MaximalHero).One("img.c-hero__image");
        image.GetAttribute("alt").ShouldBe("Abstract circles and bars in blue, orange and grey");
        image.GetAttribute("src").ShouldStartWith("/media/fixtures/hero-with-alt.png?");
        image.GetAttribute("width").ShouldBe("1600", "the media item's pixel size reserves the image's space");
        image.GetAttribute("height").ShouldBe("900", "the media item's pixel size reserves the image's space");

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

    private static bool IsPixelSize(string? value) => value is not null && PixelSize().IsMatch(value);

    [GeneratedRegex("^[1-9][0-9]*$")]
    private static partial Regex PixelSize();
}
