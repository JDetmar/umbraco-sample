using AngleSharp.Dom;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The page header's fallbacks (docs/components/page-header.md, "Fallbacks and warnings"): an editor's choice the header
/// cannot use renders something sensible, and the site logs a warning that names the block, the page and the property.
/// Each case is a page made in the back office as an editor would, because only the first block renders a page header.
/// The pages are published and count in the governance summary while they exist, so these tests run in the governance
/// collection, one at a time with the tests that read its counts, and each moves its page to the recycle bin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class PageHeaderFallbackTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    // Seeded media (src/UmbracoSample.Flagship/uSync/v17/Media): one image with alt text and one without.
    private static readonly Guid ImageWithAltText = Guid.Parse("24d064ce-7638-41a1-afc4-b4d1e35a5210");
    private static readonly Guid ImageWithoutAltText = Guid.Parse("5a54a657-d85b-46dd-a040-143115c2a412");
    private static readonly Guid PageHeaderType = Guid.Parse("bc98684b-8a7a-41d7-8d34-9028247c3c84");

    // The layout dropdown's stored values (src/UmbracoSample.Schema/uSync/Root/DataTypes/PageHeaderLayout.config).
    private static readonly string[] CentredOnImage = ["Title on image, centred"];
    private static readonly string[] Panel = ["Panel"];

    [Fact]
    public async Task A_title_on_an_image_whose_image_has_no_alt_text_is_the_panel_and_shows_its_title()
    {
        var block = Guid.NewGuid();
        var header = await RenderAsync(
            block,
            [Value("layout", CentredOnImage), Value("image", Media(ImageWithoutAltText)), Value("hideTitle", true), Value("intro", "Intro.")],
            [("layout", "it has no image with alt text."), ("hideTitle", "a title is hidden only on an image.")]);

        header.ClassList.ShouldBe(["c-page-header"]);
        header.All("img").ShouldBeEmpty();
        header.One("h1").ClassList.ToArray().ShouldBe(["c-page-header__title"], customMessage: "a title hidden without its image would leave an empty band");
        header.One(".c-page-header__intro").Text().ShouldBe("Intro.");
    }

    [Fact]
    public async Task The_panel_shows_no_image_and_no_hidden_title()
    {
        var block = Guid.NewGuid();
        var header = await RenderAsync(
            block,
            [Value("layout", Panel), Value("image", Media(ImageWithAltText)), Value("hideTitle", true)],
            [("image", "the panel layout shows no image."), ("hideTitle", "a title is hidden only on an image.")]);

        header.ClassList.ShouldBe(["c-page-header"]);
        header.All("img").ShouldBeEmpty();
        header.One("h1").ClassList.ShouldBe(["c-page-header__title"]);
    }

    /// <summary>
    /// Publishes a page whose first block is a page header with these values, renders it, and waits for each warning,
    /// found by its reason, which must name the block, the page and the property. The property is matched on its own,
    /// because the log formatter may quote it. Returns the rendered page header.
    /// </summary>
    private async Task<IElement> RenderAsync(Guid block, DocumentValue[] values, (string Alias, string Reason)[] warnings)
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        await using var logs = new SiteLogs(site);
        var name = Unique("Page header fallback");
        var page = await session.CreatePageAsync(Seeded.Home, name, new Dictionary<string, object?> { ["blocks"] = Blocks(block, values) }, Cancel);
        try
        {
            var main = await MainOnceItAnswersAsync($"/{name.ToLowerInvariant().Replace(' ', '-')}/");
            var header = main.Only("c-page-header");
            main.FirstElementChild.ShouldBe(header);

            foreach (var (alias, reason) in warnings)
            {
                var named = $"page header {block} on page {page}";
                var line = (await logs.UntilAsync(reason)).Split('\n')
                    .FirstOrDefault(text => text.Contains(named, StringComparison.Ordinal) && text.Contains(reason, StringComparison.Ordinal));
                line.ShouldNotBeNull($"the warning \"{reason}\" names the block and the page ({named})");
                line.ShouldContain(alias, customMessage: "the warning names the property");
            }

            return header;
        }
        finally
        {
            await session.TrashAsync(page, Cancel);
        }
    }

    /// <summary>A page published a moment ago, once the site serves it: a bounded wait on the cache, not a sleep (ES-043).</summary>
    private async Task<IElement> MainOnceItAnswersAsync(string path)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            using var response = await site.Web.GetAsync(path, Cancel);
            if (response.IsSuccessStatusCode || DateTimeOffset.UtcNow > deadline)
            {
                response.EnsureSuccessStatusCode();
                return RenderedPage.MainOf(await response.Content.ReadAsStringAsync(Cancel));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancel);
        }
    }

    private static DocumentValue Value(string alias, object? value) => new(alias, value);

    private static object[] Media(Guid media) =>
        [new MediaPick(Guid.NewGuid(), media, "Image", [])];

    /// <summary>A Block List value holding one page header, as the back office saves it.</summary>
    private static object Blocks(Guid block, DocumentValue[] values) => new
    {
        contentData = new[] { new { contentTypeKey = PageHeaderType, key = block, values } },
        settingsData = Array.Empty<object>(),
        expose = new[] { new BlockExpose(block) },
        layout = new Dictionary<string, object>
        {
            ["Umbraco.BlockList"] = new[] { new { contentKey = block } },
        },
    };
}

/// <summary>One image in a media picker's value, as the back office saves it: no crops and no focal point.</summary>
internal sealed record MediaPick(Guid Key, Guid MediaKey, string MediaTypeAlias, IReadOnlyList<object> Crops, object? FocalPoint = null);

/// <summary>A block exposed for the invariant culture and segment, which stay null.</summary>
internal sealed record BlockExpose(Guid ContentKey, string? Culture = null, string? Segment = null);
