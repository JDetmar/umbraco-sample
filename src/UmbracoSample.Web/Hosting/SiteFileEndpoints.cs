using UmbracoSample.Components.Sitemaps;

namespace UmbracoSample.Web.Hosting;

/// <summary>
/// Serves /sitemap.xml and /robots.txt for the site the request's host names (docs/components/sitemap.md). Both are
/// built per request from the published cache, so a publish shows up at once; a site of about 1,500 pages builds its
/// sitemap in milliseconds.
/// </summary>
public static class SiteFileEndpoints
{
    public const string SitemapPath = "/sitemap.xml";
    public const string RobotsPath = "/robots.txt";

    public static WebApplication MapSiteFiles(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(SitemapPath, (HttpContext context, SiteFiles files) =>
            Results.Text(SitemapXml.Write(files.Entries(context.Request.Host.Host)), "application/xml; charset=utf-8"));

        app.MapGet(RobotsPath, (HttpContext context) =>
            Uri.TryCreate($"{context.Request.Scheme}://{context.Request.Host}{SitemapPath}", UriKind.Absolute, out var sitemap)
                ? Results.Text(SitemapXml.Robots(sitemap), "text/plain; charset=utf-8")
                : Results.BadRequest());

        return app;
    }
}
