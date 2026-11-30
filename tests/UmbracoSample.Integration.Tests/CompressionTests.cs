using System.Net;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Response compression through the real stack: the stylesheet and script are sent compressed to a browser that accepts
/// it, and pages never are (BREACH; see <c>StaticAssetCompression</c>).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CompressionTests(SiteFixture site)
{
    private async Task<HttpResponseMessage> GetAcceptingCompression(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
        return await site.Web.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/dist/site.css")]
    [InlineData("/dist/site.js")]
    public async Task The_stylesheet_and_script_are_sent_compressed(string path)
    {
        using var response = await GetAcceptingCompression(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, "run make frontend before the integration tests");
        response.Content.Headers.ContentEncoding.ShouldBe(["br"], "the Lighthouse stylesheet budget measures transfer size");
        response.Headers.Vary.ShouldContain("Accept-Encoding");
    }

    [Fact]
    public async Task Pages_are_never_sent_compressed()
    {
        using var response = await GetAcceptingCompression("/");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.ShouldBeEmpty("pages carry an antiforgery token, and compressing them opens BREACH");
    }
}
