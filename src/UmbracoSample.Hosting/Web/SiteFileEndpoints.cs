using Microsoft.AspNetCore.Mvc.ViewFeatures;
using UmbracoSample.Components.Sitemaps;
using UmbracoSample.Components.Themes;

namespace UmbracoSample.Hosting.Web;

/// <summary>
/// Serves /sitemap.xml and /robots.txt for the site the request's host names (docs/components/sitemap.md). Both are
/// built per request from the published cache and may be cached for five minutes, so a publish shows within that time.
/// /favicon.ico sends the request to its site's tab icon, for clients that ask for it without reading the page
/// (docs/themes.md, "The tab icon").
/// </summary>
public static class SiteFileEndpoints
{
    public const string SitemapPath = SiteFiles.SitemapPath;
    public const string RobotsPath = "/robots.txt";
    public const string FaviconPath = "/favicon.ico";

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

        // A redirect, not a copy: the icon keeps one address per theme, versioned as the layout links it, and the icon's
        // type stays SVG instead of passing for an .ico.
        app.MapGet(FaviconPath, (HttpContext context, SiteTheme theme, IFileVersionProvider versions) =>
        {
            var path = context.Request.PathBase.Add(new PathString(theme.IconPathFor(context.Request.Host.Host).TrimStart('~')));
            Cache(context);
            return Results.Redirect(versions.AddFileVersionToPath(context.Request.PathBase, path.Value!));
        });

        return app;
    }

    /// <summary>
    /// The files change only on publish or deploy; five minutes in a browser or crawler's cache is plenty, and spares the
    /// server repeat builds.
    /// </summary>
    private static void Cache(HttpContext context) => context.Response.Headers.CacheControl = "public, max-age=300";
}
