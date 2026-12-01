using UmbracoSample.Components.Sitemaps;

namespace UmbracoSample.Flagship.Hosting;

/// <summary>
/// Serves /sitemap.xml and /robots.txt for the site the request's host names (docs/components/sitemap.md). Both are
/// built per request from the published cache and may be cached for five minutes, so a publish shows within that time.
/// </summary>
public static class SiteFileEndpoints
{
    public const string SitemapPath = SiteFiles.SitemapPath;
    public const string RobotsPath = "/robots.txt";

    public static WebApplication MapSiteFiles(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(SitemapPath, (HttpContext context, SiteFiles files) =>
        {
            Cache(context);
            return Results.Text(SitemapXml.Write(files.Entries(context.Request.Host.Host)), "application/xml; charset=utf-8");
        });

        app.MapGet(RobotsPath, (HttpContext context, SiteFiles files) =>
        {
            if (!Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}/", UriKind.Absolute, out var requestBase))
            {
                return Results.BadRequest();
            }

            Cache(context);
            return Results.Text(SitemapXml.Robots(files.SitemapLocation(context.Request.Host.Host, requestBase)), "text/plain; charset=utf-8");
        });

        return app;
    }

    /// <summary>Both files change only on publish; five minutes in a browser or crawler's cache is plenty, and spares the server repeat builds.</summary>
    private static void Cache(HttpContext context) => context.Response.Headers.CacheControl = "public, max-age=300";
}
