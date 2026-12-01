using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UmbracoSample.Flagship.Hosting;

namespace UmbracoSample.Flagship.Tests.Hosting;

public sealed class StaticAssetCompressionTests
{
    private static readonly IResponseCompressionProvider Provider = new ServiceCollection()
        .AddLogging()
        .AddStaticAssetCompression()
        .BuildServiceProvider()
        .GetRequiredService<IResponseCompressionProvider>();

    private static DefaultHttpContext Response(string contentType)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Headers.AcceptEncoding = "br, gzip";
        context.Response.ContentType = contentType;
        return context;
    }

    [Theory]
    [InlineData("text/css")]
    [InlineData("text/javascript")]
    [InlineData("application/javascript")]
    public void Stylesheets_and_scripts_are_compressed_over_https(string contentType)
    {
        Provider.ShouldCompressResponse(Response(contentType)).ShouldBeTrue("TLS ends at the ingress, so every visitor request is HTTPS");
    }

    [Theory]
    [InlineData("text/html; charset=utf-8")]
    [InlineData("application/json")]
    [InlineData("text/plain")]
    public void Pages_and_data_are_never_compressed(string contentType)
    {
        Provider.ShouldCompressResponse(Response(contentType)).ShouldBeFalse("pages carry an antiforgery token, and compressing them opens BREACH");
    }

    [Fact]
    public void Brotli_is_chosen_when_the_browser_accepts_it()
    {
        Provider.GetCompressionProvider(Response("text/css")).ShouldNotBeNull().EncodingName.ShouldBe("br");
    }
}
