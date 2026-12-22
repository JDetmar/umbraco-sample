using Microsoft.AspNetCore.HttpOverrides;

namespace UmbracoSample.Hosting.Web;

/// <summary>
/// Azure Container Apps ends the visitor's TLS at its ingress, and the site container listens on plain HTTP (port
/// 8080); peer-to-peer encryption (ADR 0010) protects the network hop, not the scheme the site sees. The ingress says
/// in <c>X-Forwarded-Proto</c> that the visitor used HTTPS. Without trusting that header the site believes every request
/// is insecure: Umbraco's back-office sign-in (OpenIddict) refuses it with ID2083, and redirect and cookie decisions use
/// the wrong scheme. Only the scheme is taken from the proxy here. The connection address is left alone: the per-client
/// rate limits, the lead form's and site search's, decide the client themselves (<c>ClientIdentity</c>; on a stack with
/// no Front Door, from the last <c>X-Forwarded-For</c> entry, ADR 0022, threat model 0002 T11).
/// </summary>
public static class ForwardedHttps
{
    public static void Configure(ForwardedHeadersOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;

        // The ingress addresses are not fixed, so no proxy list can be written down. Why trusting the header from any
        // sender is safe, and what would change that, is threat model 0002, T11.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.ForwardLimit = 1;
    }

    public static IServiceCollection AddForwardedHttps(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(Configure);
}
