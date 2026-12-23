using System.Net;
using System.Net.Http.Headers;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// How the site answers a request for a video (ADR 0039, threat model 0003): as video and nothing else, in the parts a
/// browser asks for, and not for other sites to embed. This is the local media store; the post-deployment smoke test
/// (scripts/smoke.sh) asks the same of Blob storage.
/// </summary>
[Trait("Category", "Integration")]
public sealed class VideoServingTests(SiteFixture site)
{
    private const string Seeded = "/media/fixtures/page-header-video.mp4";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_whole_video_is_served_as_video_with_its_headers()
    {
        using var response = await GetAsync(site.Web, Seeded, range: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ShouldHaveVideoHeaders(response);
        (await response.Content.ReadAsByteArrayAsync(Cancel)).ShouldBe(SeededFile());
    }

    [Fact]
    public async Task A_range_of_a_video_is_served_on_its_own()
    {
        using var response = await GetAsync(site.Web, Seeded, "bytes=1024-2047");

        response.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
        ShouldHaveVideoHeaders(response);
        response.Content.Headers.ContentRange!.ToString().ShouldBe($"bytes 1024-2047/{SeededFile().Length}");
        (await response.Content.ReadAsByteArrayAsync(Cancel)).ShouldBe(SeededFile()[1024..2048]);
    }

    [Theory]
    [InlineData("bytes=0-63, 64-127")]
    [InlineData("bytes=0-,0-,0-,0-,0-,0-,0-,0-")]
    public async Task Several_ranges_in_one_request_never_cost_more_than_the_file(string ranges)
    {
        // Threat model 0003, V4: overlapping ranges must not multiply what one request sends. ASP.NET Core ignores them.
        using var response = await GetAsync(site.Web, Seeded, ranges);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ShouldHaveVideoHeaders(response);
        (await response.Content.ReadAsByteArrayAsync(Cancel)).Length.ShouldBe(SeededFile().Length);
    }

    [Theory]
    [InlineData("/media/fixtures/logo-1.png")]
    [InlineData("/")]
    public async Task Only_videos_are_kept_from_other_sites(string path)
    {
        using var response = await GetAsync(site.Web, path, range: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Cross-Origin-Resource-Policy").ShouldBeFalse();
    }

    /// <summary>Video, never sniffed as anything else, embeddable by this site only, and open to range requests.</summary>
    internal static void ShouldHaveVideoHeaders(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.ToString().ShouldBe("video/mp4");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("Cross-Origin-Resource-Policy").ShouldBe(["same-site"]);
        response.Headers.AcceptRanges.ShouldBe(["bytes"]);
    }

    internal static async Task<HttpResponseMessage> GetAsync(HttpClient host, string path, string? range)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Range = range is null ? null : RangeHeaderValue.Parse(range);
        return await host.SendAsync(request, Cancel);
    }

    private static byte[] SeededFile() =>
        File.ReadAllBytes(Path.Join(VideoUploadTests.RepositoryRoot(), "src", "UmbracoSample.Flagship", "SeedMedia", "fixtures", "page-header-video.mp4"));
}
