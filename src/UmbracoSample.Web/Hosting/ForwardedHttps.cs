using Microsoft.AspNetCore.HttpOverrides;

namespace UmbracoSample.Web.Hosting;

/// <summary>
/// Azure Container Apps ends TLS at its ingress and forwards each request to the container over plain HTTP, saying in
/// <c>X-Forwarded-Proto</c> that the visitor used HTTPS. Without trusting that header the site believes every request
/// is insecure: Umbraco's back-office sign-in (OpenIddict) refuses it with ID2083, and redirect and cookie decisions use
/// the wrong scheme. Only the scheme is taken from the proxy. The client address is not (<c>X-Forwarded-For</c> is
/// ignored), because the lead form's rate limit decides the client itself (threat model 0001).
/// </summary>
public static class ForwardedHttps
{
    public static void Configure(ForwardedHeadersOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;

        // The ingress addresses are not fixed, so no proxy list can be written down. The container is reachable only
        // through the ingress (ADR 0010), and a forged scheme gains nothing: it cannot turn a plain-HTTP request from
        // the internet into HTTPS, because the ingress refuses plain HTTP (AllowInsecure = false) and sets the header.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.ForwardLimit = 1;
    }

    public static IServiceCollection AddForwardedHttps(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(Configure);
}
