using System.Text.RegularExpressions;
using Shouldly;
using UmbracoSample.Tests.Support;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Renders the seeded component fixtures through the real stack (TST-05): empty, minimal and maximal content
/// for every component, plus the page-level accessibility rules the components promise (CMP-04, ES-035).
/// </summary>
[Trait("Category", "Integration")]
public sealed partial class ComponentFixtureTests(SiteFixture site)
{
    [Fact]
    public async Task Empty_fixture_renders_only_the_page_heading()
    {
        var main = await MainAsync("/fixture-empty/");

        main.ShouldContain("<h1>Component fixture: empty</h1>");
        foreach (var component in PageComponents.All)
        {
            main.ShouldNotMatch(RootPattern(component), component.Alias);
        }
    }

    [Fact]
    public async Task Minimal_fixture_renders_every_component_with_required_fields_only()
    {
        var main = await MainWithEveryComponentAsync("/fixture-minimal/", PageComponents.Minimal);

        foreach (var component in PageComponents.On(PageComponents.Minimal))
        {
            main.ShouldMatch(RootPattern(component), component.Alias);
        }

        main.ShouldContain("class=\"c-callout c-callout--info\"", customMessage: "a callout without a tone is informational");
        main.ShouldContain("<h2 class=\"c-hero__heading\">Minimal hero</h2>");
        main.ShouldNotContain("c-hero__intro");
        main.ShouldNotContain("c-hero__image");
        main.ShouldContain("<p>Minimal rich text.</p>");
        main.ShouldNotContain("c-card-grid__heading");
        main.ShouldContain("<h2 class=\"c-card__title\">", customMessage: "without a grid heading, card titles are level 2");
        main.ShouldContain("<a href=\"/\">Minimal link</a>");
    }

    [Fact]
    public async Task Maximal_fixture_renders_every_field()
    {
        var main = await MainWithEveryComponentAsync("/fixture-maximal/", PageComponents.Maximal);

        foreach (var component in PageComponents.On(PageComponents.Maximal))
        {
            main.ShouldMatch(RootPattern(component), component.Alias);
        }

        main.ShouldContain("c-hero__intro");
        main.ShouldContain("<h3>Third-level heading</h3>");
        main.ShouldContain("<blockquote>");
        main.ShouldMatch("<h2 class=\"c-card-grid__heading\"[^>]*>Maximal card grid</h2>");
        CountOf(main, "class=\"c-card\"").ShouldBe(3);
        main.ShouldContain("<h3 class=\"c-card__title\">");
        main.ShouldContain("<p class=\"c-cta__text\">Supporting text for the call to action.</p>");
    }

    [Fact]
    public async Task Hero_image_renders_with_its_alt_text_and_is_omitted_without_one()
    {
        var main = await MainAsync("/fixture-maximal/");

        var images = HeroImage().Matches(main);
        images.Count.ShouldBe(1, "the hero whose media has no alt text renders without an image");
        images[0].Value.ShouldContain("alt=\"Abstract circles and bars in blue, orange and grey\"");
        images[0].Value.ShouldContain("src=\"/media/fixtures/hero-with-alt.png?");
        images[0].Value.ShouldContain("width=\"1600\" height=\"900\"", Case.Sensitive, "the media item's pixel size reserves the image's space");
        main.ShouldMatch("<h2 class=\"c-hero__heading\"[^>]*>Hero whose image has no alt text</h2>");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fixture-maximal/")]
    [InlineData("/leadership/")]
    public async Task Every_image_has_a_width_and_height_so_the_page_does_not_shift_as_it_loads(string path)
    {
        var main = await MainAsync(path);

        var images = AnyImage().Matches(main);
        images.ShouldNotBeEmpty($"{path} is expected to show images");
        images.Where(image => !SizedImage().IsMatch(image.Value)).Select(image => image.Value)
            .ShouldBeEmpty("an image without width and height moves the content below it when it loads (CLS)");
    }

    [Fact]
    public async Task Text_fields_are_html_encoded()
    {
        var main = await MainAsync("/fixture-maximal/");

        main.ShouldContain("Encoding check: Tom &amp; &quot;Jerry&quot; &lt;script&gt;alert(1)&lt;/script&gt;");
        main.ShouldNotContain("<script>alert(1)</script>");
    }

    [Fact]
    public async Task Links_that_open_a_new_tab_say_so_and_cannot_reach_back()
    {
        var main = await MainAsync("/fixture-maximal/");

        var newTabLinks = NewTabLink().Matches(main);
        newTabLinks.Count.ShouldBeGreaterThan(0);
        foreach (Match link in newTabLinks)
        {
            link.Value.ShouldContain("rel=\"noopener noreferrer\"");
            link.Value.ShouldContain("(opens in a new tab)");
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
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);
        var levels = HeadingTag().Matches(html).Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();

        levels.Count(level => level == 1).ShouldBe(1);
        levels[0].ShouldBe(1);
        for (var i = 1; i < levels.Count; i++)
        {
            (levels[i] - levels[i - 1]).ShouldBeLessThanOrEqualTo(1, $"{path}: h{levels[i - 1]} is followed by h{levels[i]}");
        }
    }

    private async Task<string> MainAsync(string path)
    {
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);
        var start = html.IndexOf("<main", StringComparison.Ordinal);
        var end = html.IndexOf("</main>", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        return html[start..end];
    }

    /// <summary>
    /// The page's main element once every component listed for it renders, or after the deadline so the caller's
    /// assertions name what is missing. ES-043: a bounded wait on a condition, not a sleep: the content list is empty,
    /// and so left out, until the article index fills in the background after the first-boot import.
    /// </summary>
    private async Task<string> MainWithEveryComponentAsync(string path, string fixturePage)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(2);
        var expected = PageComponents.On(fixturePage).Select(RootPattern).ToList();
        var main = await MainAsync(path);
        while (!expected.TrueForAll(pattern => Regex.IsMatch(main, pattern)) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            main = await MainAsync(path);
        }

        return main;
    }

    /// <summary>The component's root element: its class first, alone or followed by a modifier.</summary>
    private static string RootPattern(PageComponent component) => $"class=\"{Regex.Escape(component.Root)}[\" ]";

    private static int CountOf(string text, string value) => Regex.Count(text, Regex.Escape(value));

    [GeneratedRegex("<h([1-6])[\\s>]")]
    private static partial Regex HeadingTag();

    [GeneratedRegex("<img class=\"c-hero__image\"[^>]*>")]
    private static partial Regex HeroImage();

    [GeneratedRegex("<img [^>]*>")]
    private static partial Regex AnyImage();

    [GeneratedRegex(" width=\"[1-9][0-9]*\" height=\"[1-9][0-9]*\"")]
    private static partial Regex SizedImage();

    [GeneratedRegex("<a [^>]*target=\"_blank\"[^>]*>.*?</a>", RegexOptions.Singleline)]
    private static partial Regex NewTabLink();
}
