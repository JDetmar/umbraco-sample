using System.Net;
using System.Text.Json.Nodes;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// What an editor may upload as a video, on the real back office of both hosts (ADR 0039, contracts/page-header-video.md
/// "Upload"): a video within the limits becomes a media item, and anything else is refused with the limit it breaks and
/// leaves no file in the media store. The files are the reader's corpus (tests/UmbracoSample.Domain.Tests/Media/corpus).
/// Signs in as the admin, so it runs in the governance collection.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class VideoUploadTests(SiteFixture site)
{
    // Umbraco's built-in media types, the same on every install.
    internal static readonly Guid VideoType = Guid.Parse("f6c515bb-653c-4bdc-821c-987729ebe327");
    private static readonly Guid FileType = Guid.Parse("4c52d8ab-54e6-40cd-999c-7a5f24903e4d");

    private const string NotUsable = "The file is not a video the site can use.";
    private const string NotH264 = "The video must be MP4 with H.264 video and nothing else.";
    private const string Location = "The video contains location metadata. Remove it and upload the file again.";
    private const string TooLarge = "The video is larger than 1920 × 1080 pixels.";

    private static readonly (string File, string Message)[] Refusals =
    [
        ("invalid-toolong-every-header.mp4", "The video is longer than 20 seconds."),
        ("invalid-toowideortall-wide.mp4", TooLarge),
        ("invalid-toowideortall-turned-portrait.mp4", TooLarge),
        ("invalid-hasaudio.mp4", "The video has a sound track. Remove it and upload the file again."),
        ("invalid-haslocationmetadata-xyz.mp4", Location),
        ("invalid-haslocationmetadata-quicktime-meta.mp4", Location),
        ("invalid-morethanonetrack.mp4", NotH264),
        ("invalid-noth264-hevc.mp4", NotH264),
        ("invalid-notmp4-html.mp4", NotUsable),
        ("invalid-notmp4-html-before-ftyp.mp4", NotUsable),
        ("invalid-notmp4-quicktime.mp4", NotUsable),
        ("invalid-notmp4-empty.mp4", NotUsable),
        ("invalid-unreadable-truncated.mp4", NotUsable),
    ];

    public static TheoryData<string> Hosts => ["UmbracoSample.Flagship", "UmbracoSample.MultiSite"];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task A_video_within_the_limits_becomes_a_media_item_served_as_video(string host)
    {
        using var admin = await SignInAsync(host);
        var name = Unique();

        // Markup inside a valid video is served as video and never sniffed (threat model 0003, V1).
        var content = Corpus("valid-html-in-free-box.mp4");
        var (upload, response) = await admin.UploadAsync($"{name}.mp4", content, Cancel);
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Cancel));
        }

        var media = Guid.NewGuid();
        using (var created = await CreateMediaAsync(admin, media, VideoType, name, upload))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Cancel));
        }

        try
        {
            var item = await admin.CallAsync(HttpMethod.Get, $"/media/{media}", null, Cancel);
            Value(item, "umbracoExtension")!.ToString().ShouldBe("mp4");
            var src = (string)Value(item, "umbracoFile")!["src"]!;
            Stored(host, name).ShouldHaveSingleItem();

            using var served = await VideoServingTests.GetAsync(Client(host), src, range: null);
            served.StatusCode.ShouldBe(HttpStatusCode.OK);
            VideoServingTests.ShouldHaveVideoHeaders(served);
            (await served.Content.ReadAsByteArrayAsync(Cancel)).ShouldBe(content);

            using var part = await VideoServingTests.GetAsync(Client(host), src, "bytes=0-1023");
            part.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
            VideoServingTests.ShouldHaveVideoHeaders(part);
            (await part.Content.ReadAsByteArrayAsync(Cancel)).Length.ShouldBe(1024);
        }
        finally
        {
            await admin.CallAsync(HttpMethod.Delete, $"/media/{media}", null, Cancel);
        }
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task A_video_that_breaks_a_limit_is_refused_with_that_limit_and_leaves_no_file(string host)
    {
        using var admin = await SignInAsync(host);
        var name = Unique();
        var overSize = new byte[(4 * 1024 * 1024) + 1];
        Corpus("valid-longest.mp4").CopyTo(overSize, 0);

        await ShouldBeRefusedAsync(admin, $"{name}.mp4", overSize, "The video is larger than 4 MB.");
        foreach (var (file, message) in Refusals)
        {
            await ShouldBeRefusedAsync(admin, $"{name}.mp4", Corpus(file), message);
        }

        // Names that Umbraco's extension list takes for mp4 and the media store would write as .mp4.
        await ShouldBeRefusedAsync(admin, $"{name}.MP4", Corpus("invalid-hasaudio.mp4"), "The video has a sound track. Remove it and upload the file again.");
        await ShouldBeRefusedAsync(admin, $"{name}.mp4\u200b", Corpus("invalid-notmp4-html.mp4"), NotUsable);

        Stored(host, name).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task No_media_type_can_use_a_refused_upload(string host)
    {
        // The File type takes any allowed extension, so a check on the Video type alone would miss it.
        using var admin = await SignInAsync(host);
        foreach (var type in new[] { VideoType, FileType })
        {
            var name = Unique();
            var (upload, response) = await admin.UploadAsync($"{name}.mp4", Corpus("invalid-hasaudio.mp4"), Cancel);
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            }

            using (var kept = await admin.SendAsync(HttpMethod.Get, $"/temporary-file/{upload}", null, Cancel))
            {
                kept.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            }

            var media = Guid.NewGuid();
            using (var created = await CreateMediaAsync(admin, media, type, name, upload))
            {
                if (created.IsSuccessStatusCode)
                {
                    // An item may exist, but it has no file.
                    var item = await admin.CallAsync(HttpMethod.Get, $"/media/{media}", null, Cancel);
                    await admin.CallAsync(HttpMethod.Delete, $"/media/{media}", null, Cancel);
                    Value(item, "umbracoFile").ShouldBeNull();
                }
            }

            Stored(host, name).ShouldBeEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public async Task Every_extension_refused_before_video_was_allowed_is_still_refused(string host)
    {
        using var admin = await SignInAsync(host);
        foreach (var extension in new[] { "js", "html", "svg", "xml", "css", "cshtml", "exe", "txt", "webm", "mov", "m4v", "ogv" })
        {
            var (_, response) = await admin.UploadAsync($"{Unique()}.{extension}", Corpus("valid-longest.mp4"), Cancel);
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, extension);
                (await TitleAsync(response)).ShouldBe("File extension not allowed", extension);
            }
        }
    }

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find UmbracoSample.slnx above the test output.");
    }

    private HttpClient Client(string host) => host == "UmbracoSample.MultiSite" ? site.MultiSite : site.Web;

    private Task<BackOffice> SignInAsync(string host) => BackOffice.SignInAsync(Client(host), SiteFixture.AdminEmail, site.AdminPassword, Cancel);

    private static async Task ShouldBeRefusedAsync(BackOffice admin, string name, byte[] content, string message)
    {
        var (_, response) = await admin.UploadAsync(name, content, Cancel);
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, message);
            (await TitleAsync(response)).ShouldBe(message);
        }
    }

    /// <summary>The problem's title, which the back office shows the editor.</summary>
    private static async Task<string?> TitleAsync(HttpResponseMessage response) =>
        (string?)JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancel))!["title"];

    internal static Task<HttpResponseMessage> CreateMediaAsync(BackOffice admin, Guid key, Guid type, string name, Guid upload) =>
        admin.SendAsync(HttpMethod.Post, "/media", new
        {
            id = key,
            mediaType = new { id = type },
            values = new[] { new { alias = "umbracoFile", value = new { temporaryFileId = upload } } },
            variants = new[] { new { name } },
        }, Cancel);

    private static JsonNode? Value(JsonNode? item, string alias) =>
        item!["values"]!.AsArray().SingleOrDefault(value => (string?)value!["alias"] == alias)?["value"];

    /// <summary>The files a host's media store holds under an upload's name.</summary>
    private static string[] Stored(string host, string name)
    {
        var root = Path.Join(RepositoryRoot(), "src", host, "wwwroot", "media");
        return Directory.Exists(root) ? Directory.GetFiles(root, $"{name}*", SearchOption.AllDirectories) : [];
    }

    private static string Unique() => $"upload-{Guid.NewGuid():N}";

    private static byte[] Corpus(string file) =>
        File.ReadAllBytes(Path.Join(RepositoryRoot(), "tests", "UmbracoSample.Domain.Tests", "Media", "corpus", file));
}
