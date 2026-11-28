using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using UmbracoSample.Web.Hosting;

namespace UmbracoSample.Web.Tests.Hosting;

public sealed class ForwardedHttpsTests
{
    private static readonly IPAddress Ingress = IPAddress.Parse("100.100.0.5");

    private static async Task<HttpContext> Forward(params (string Name, string Value)[] headers)
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHttps.Configure(options);
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Connection.RemoteIpAddress = Ingress;
        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        await new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options)).Invoke(context);
        return context;
    }

    [Fact]
    public async Task A_request_the_ingress_received_over_https_is_seen_as_https()
    {
        var context = await Forward(("X-Forwarded-Proto", "https"));

        context.Request.IsHttps.ShouldBeTrue("back-office sign-in (OpenIddict) refuses anything else with ID2083");
    }

    [Fact]
    public async Task The_client_address_is_never_taken_from_x_forwarded_for()
    {
        var context = await Forward(("X-Forwarded-Proto", "https"), ("X-Forwarded-For", "203.0.113.9"));

        context.Connection.RemoteIpAddress.ShouldBe(Ingress, "the rate limit decides the client itself (threat model 0001)");
    }

    [Fact]
    public async Task Without_the_header_the_scheme_is_unchanged()
    {
        var context = await Forward();

        context.Request.IsHttps.ShouldBeFalse();
    }
}
