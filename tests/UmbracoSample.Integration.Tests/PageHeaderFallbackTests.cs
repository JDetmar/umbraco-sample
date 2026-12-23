using AngleSharp.Dom;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The page header's fallbacks (docs/components/page-header.md, "Fallbacks and warnings"): an editor's choice the header
/// cannot use renders something sensible, and the site logs a warning that names the block, the page and the property.
/// The last test shows that a header with nothing to set aside previews as it would be published.
/// Each case is a page made in the back office as an editor would, because only the first block renders a page header.
/// The pages are published and count in the governance summary while they exist, so these tests run in the governance
/// collection, one at a time with the tests that read its counts, and each moves its page to the recycle bin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class PageHeaderFallbackTests(SiteFixture site)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Seeded media (src/UmbracoSample.Flagship/uSync/v17/Media): one image with alt text and one without, and a video.
    private static readonly Guid ImageWithAltText = Guid.Parse("24d064ce-7638-41a1-afc4-b4d1e35a5210");
    private static readonly Guid ImageWithoutAltText = Guid.Parse("5a54a657-d85b-46dd-a040-143115c2a412");
    private static readonly Guid Video = Guid.Parse("df7d7692-6e95-5837-beac-0af9aaeffee5");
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

    private const string VideoReason = "it needs a title-on-image layout, an image with alt text and a stored MP4 within the size limit.";

    [Fact]
    public async Task The_panel_shows_no_background_video()
    {
        var header = await RenderAsync(
            Guid.NewGuid(),
            [Value("layout", Panel), Value("intro", "Intro."), Value("backgroundVideo", Media(Video, "umbracoMediaVideo"))],
            [("backgroundVideo", VideoReason)]);

        header.ClassList.ShouldBe(["c-page-header"]);
        ShouldHaveNoVideo(header);
    }

    [Fact]
    public async Task A_background_video_without_an_image_with_alt_text_is_set_aside_with_the_layout()
    {
        var header = await RenderAsync(
            Guid.NewGuid(),
            [Value("layout", CentredOnImage), Value("image", Media(ImageWithoutAltText)), Value("backgroundVideo", Media(Video, "umbracoMediaVideo"))],
            [("layout", "it has no image with alt text."), ("backgroundVideo", VideoReason)]);

        header.ClassList.ShouldBe(["c-page-header"]);
        ShouldHaveNoVideo(header);
    }

    [Fact]
    public async Task A_background_video_in_the_recycle_bin_leaves_the_title_on_the_image()
    {
        var video = Guid.NewGuid();
        var header = await RenderAsync(
            Guid.NewGuid(),
            [Value("layout", CentredOnImage), Value("image", Media(ImageWithAltText)), Value("backgroundVideo", Media(video, "umbracoMediaVideo"))],
            [("backgroundVideo", VideoReason)],
            prepare: session => UploadVideoAsync(session, video),
            published: session => session.BackOffice.CallAsync(HttpMethod.Put, $"/media/{video}/move-to-recycle-bin", null, Cancel),
            cleanUp: session => session.BackOffice.CallAsync(HttpMethod.Delete, $"/recycle-bin/media/{video}", null, Cancel));

        ShouldBeTheTitleOnTheImageAlone(header);
    }

    /// <summary>
    /// A file over the limit cannot be uploaded, so this one grows on disk after its upload, as one stored before the
    /// limits existed would be. Saving the item again records the file's size, without the upload check: no new file came.
    /// </summary>
    [Fact]
    public async Task A_background_video_stored_over_the_size_limit_leaves_the_title_on_the_image()
    {
        var video = Guid.NewGuid();
        var header = await RenderAsync(
            Guid.NewGuid(),
            [Value("layout", CentredOnImage), Value("image", Media(ImageWithAltText)), Value("backgroundVideo", Media(video, "umbracoMediaVideo"))],
            [("backgroundVideo", VideoReason)],
            prepare: async session =>
            {
                await UploadVideoAsync(session, video);
                var item = (await session.BackOffice.CallAsync(HttpMethod.Get, $"/media/{video}", null, Cancel))!;
                var values = item["values"]!.AsArray();
                var file = values.Single(value => (string?)value!["alias"] == "umbracoFile")!["value"]!;
                var root = Path.Join(VideoUploadTests.RepositoryRoot(), "src", "UmbracoSample.Flagship", "wwwroot");
                await using (var stored = File.OpenWrite(Path.Join(root, (string)file["src"]!)))
                {
                    stored.SetLength((4 * 1024 * 1024) + 1);
                }

                await session.BackOffice.CallAsync(HttpMethod.Put, $"/media/{video}", new
                {
                    values = new[] { new DocumentValue("umbracoFile", file.DeepClone()) },
                    variants = new[] { new DocumentVariant((string)item["variants"]![0]!["name"]!) },
                }, Cancel);
            },
            cleanUp: session => session.BackOffice.CallAsync(HttpMethod.Delete, $"/media/{video}", null, Cancel));

        ShouldBeTheTitleOnTheImageAlone(header);
    }

    [Fact]
    public async Task A_hidden_title_on_an_image_keeps_the_background_video_and_its_control()
    {
        var header = await RenderAsync(
            Guid.NewGuid(),
            [Value("layout", CentredOnImage), Value("image", Media(ImageWithAltText)), Value("hideTitle", true), Value("backgroundVideo", Media(Video, "umbracoMediaVideo"))],
            []);

        header.ClassList.ShouldBe(["c-page-header", "c-page-header--on-image", "c-page-header--centred", "c-page-header--video"]);
        header.One("h1").ClassList.ShouldBe(["visually-hidden"]);
        header.All("video").ShouldHaveSingleItem();
        header.All("button.c-page-header__control").ShouldHaveSingleItem();
    }

    /// <summary>
    /// The back office's preview of a page that was never published shows the video as a visitor would see it. Preview is
    /// entered as the back office enters it, and the page is asked for by its key with the cookie that answer sets.
    /// </summary>
    [Fact]
    public async Task A_draft_with_a_background_video_shows_it_in_the_preview()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var page = Guid.NewGuid();
        var name = Unique("Page header preview");
        var blocks = Blocks(Guid.NewGuid(), [Value("layout", CentredOnImage), Value("image", Media(ImageWithAltText)), Value("backgroundVideo", Media(Video, "umbracoMediaVideo"))]);
        await session.BackOffice.CallAsync(HttpMethod.Post, "/document", new
        {
            id = page,
            parent = new { id = Seeded.Home },
            documentType = new { id = Seeded.ContentPageType },
            template = new { id = Seeded.ContentPageTemplate },
            values = new[] { Value("title", name), Value("blocks", blocks) },
            variants = new[] { new DocumentVariant(name) },
        }, Cancel);
        try
        {
            using (var visitor = await site.Web.GetAsync($"/{page}", Cancel))
            {
                visitor.StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound, "the page is a draft");
            }

            using var entered = await session.BackOffice.SendAsync(HttpMethod.Post, "/preview", null, Cancel);
            entered.EnsureSuccessStatusCode();
            var cookie = entered.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("UMB_PREVIEW=", StringComparison.Ordinal)).Split(';')[0];
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/{page}");
            request.Headers.Add("Cookie", cookie);
            using var response = await site.Web.SendAsync(request, Cancel);
            response.EnsureSuccessStatusCode();

            var header = RenderedPage.MainOf(await response.Content.ReadAsStringAsync(Cancel)).Only("c-page-header");
            header.One("h1").Text().ShouldBe(name);
            header.One("video").GetAttribute("src").ShouldBe("/media/fixtures/page-header-video.mp4");
            header.All("button.c-page-header__control").ShouldHaveSingleItem();
        }
        finally
        {
            await session.TrashAsync(page, Cancel);
        }
    }

    private static void ShouldHaveNoVideo(IElement header)
    {
        header.All("video, button").ShouldBeEmpty();
        header.One("h1").ClassList.ShouldBe(["c-page-header__title"]);
    }

    private static void ShouldBeTheTitleOnTheImageAlone(IElement header)
    {
        header.ClassList.ShouldBe(["c-page-header", "c-page-header--on-image", "c-page-header--centred"]);
        header.All("img.c-page-header__image").ShouldHaveSingleItem();
        ShouldHaveNoVideo(header);
    }

    private static async Task UploadVideoAsync(GovernanceSession session, Guid key)
    {
        var content = await File.ReadAllBytesAsync(
            Path.Join(VideoUploadTests.RepositoryRoot(), "tests", "UmbracoSample.Domain.Tests", "Media", "corpus", "valid-longest.mp4"), Cancel);
        var (upload, response) = await session.BackOffice.UploadAsync($"fallback-{key:N}.mp4", content, Cancel);
        using (response)
        {
            response.EnsureSuccessStatusCode();
        }

        using var created = await VideoUploadTests.CreateMediaAsync(session.BackOffice, key, VideoUploadTests.VideoType, $"Fallback {key:N}", upload);
        created.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Publishes a page whose first block is a page header with these values, renders it, and waits for each warning,
    /// found by its reason, which must name the block, the page and the property. The property is matched on its own,
    /// because the log formatter may quote it. Each warning is logged once and holds no content (ES-025).
    /// <paramref name="prepare"/> runs before the page is made, <paramref name="published"/> before it is first rendered
    /// and <paramref name="cleanUp"/> after it is gone. Returns the rendered page header.
    /// </summary>
    private async Task<IElement> RenderAsync(
        Guid block,
        DocumentValue[] values,
        (string Alias, string Reason)[] warnings,
        Func<GovernanceSession, Task>? prepare = null,
        Func<GovernanceSession, Task>? published = null,
        Func<GovernanceSession, Task>? cleanUp = null)
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        await using var logs = new SiteLogs(site);
        var name = Unique("Page header fallback");
        await (prepare?.Invoke(session) ?? Task.CompletedTask);
        var page = await session.CreatePageAsync(Seeded.Home, name, new Dictionary<string, object?> { ["blocks"] = Blocks(block, values) }, Cancel);
        try
        {
            await (published?.Invoke(session) ?? Task.CompletedTask);
            var main = await MainOnceItAnswersAsync($"/{name.ToLowerInvariant().Replace(' ', '-')}/");
            var header = main.Only("c-page-header");
            main.FirstElementChild.ShouldBe(header);

            foreach (var (alias, reason) in warnings)
            {
                var named = $"page header {block} on page {page}";
                var line = await logs.UntilLineAsync(
                    text => text.Contains(named, StringComparison.Ordinal) && text.Contains(reason, StringComparison.Ordinal),
                    $"the warning \"{reason}\" naming {named}");
                line.ShouldContain(alias, customMessage: "the warning names the property");
                line.ShouldNotContain(name);
                line.ShouldNotContain(".mp4");
                logs.Text.Split('\n').Count(text => text.Contains(named, StringComparison.Ordinal) && text.Contains(reason, StringComparison.Ordinal))
                    .ShouldBe(1, $"the page rendered once, so \"{reason}\" is logged once");
            }

            return header;
        }
        finally
        {
            await session.TrashAsync(page, Cancel);
            await (cleanUp?.Invoke(session) ?? Task.CompletedTask);
        }
    }

    /// <summary>
    /// A page published a moment ago, once the site serves it: a bounded wait on the cache, not a sleep (ES-043). Asked for
    /// with a client of its own, because the fixture's sends a slow request again, which would render the page, and log its
    /// warnings, twice.
    /// </summary>
    private async Task<IElement> MainOnceItAnswersAsync(string path)
    {
        using var client = new HttpClient { BaseAddress = site.Web.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            using var response = await client.GetAsync(path, Cancel);
            if (response.IsSuccessStatusCode || DateTimeOffset.UtcNow > deadline)
            {
                response.EnsureSuccessStatusCode();
                return RenderedPage.MainOf(await response.Content.ReadAsStringAsync(Cancel));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancel);
        }
    }

    private static DocumentValue Value(string alias, object? value) => new(alias, value);

    private static object[] Media(Guid media, string type = "Image") =>
        [new MediaPick(Guid.NewGuid(), media, type, [])];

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
