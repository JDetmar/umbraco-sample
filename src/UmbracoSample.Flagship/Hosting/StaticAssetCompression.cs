using Microsoft.AspNetCore.ResponseCompression;

namespace UmbracoSample.Flagship.Hosting;

/// <summary>
/// Compresses the site's stylesheet and script on the way out, with Brotli or gzip as the browser accepts. The Container
/// Apps ingress passes responses through unchanged and dev has no CDN in front (ADR 0013), so without this the stylesheet
/// travels at its full size and the Lighthouse stylesheet budget measures uncompressed bytes.
/// <para>
/// Only CSS and JavaScript are compressed, never HTML or JSON. Pages carry an antiforgery token beside text a visitor can
/// influence (search terms, form values), and compressing that over HTTPS opens the BREACH attack, which guesses a secret
/// from the compressed size. Static assets hold no secret, so compressing them is safe.
/// </para>
/// </summary>
public static class StaticAssetCompression
{
    /// <summary>The only content types that are compressed.</summary>
    public static readonly IReadOnlyList<string> MimeTypes = ["text/css", "text/javascript", "application/javascript"];

    public static void Configure(ResponseCompressionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // TLS ends at the ingress, so every visitor request is HTTPS once forwarded headers run; the list above is what
        // keeps BREACH out, not the scheme.
        options.EnableForHttps = true;
        options.MimeTypes = MimeTypes;
    }

    public static IServiceCollection AddStaticAssetCompression(this IServiceCollection services) =>
        services.AddResponseCompression(Configure);
}
