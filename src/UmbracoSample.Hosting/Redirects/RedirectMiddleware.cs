using UmbracoSample.Domain.Redirects;
using UmbracoSample.Security;

namespace UmbracoSample.Hosting.Redirects;

/// <summary>
/// Serves the redirect map (TST-08). The maps are parsed once at startup; an invalid map stops the site from starting,
/// so a bad deploy fails its readiness check instead of serving broken redirects.
/// </summary>
public static class RedirectMiddleware
{
    /// <summary>The map for every site without its own.</summary>
    public const string FileName = "redirects.csv";

    /// <summary>Paths a redirect may never capture.</summary>
    public static IReadOnlyList<string> ReservedPrefixes { get; } = ["/umbraco", "/health", "/dist", "/media", "/App_Plugins"];

    /// <summary>
    /// Loads <see cref="FileName"/> and any site map named <c>redirects.&lt;site&gt;.csv</c>, such as
    /// <c>redirects.site-a.csv</c>, where the site is the first label of its hostname (ADR 0020, ADR 0026). Throws with
    /// every error of every file if any is invalid.
    /// </summary>
    public static SiteRedirects Load(string contentRootPath)
    {
        var path = Path.Join(contentRootPath, FileName);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"The redirect map {path} is missing.");
        }

        var errors = new List<string>();
        var fallback = Parse(path, errors);
        var bySite = new Dictionary<string, RedirectMap>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(contentRootPath, "redirects.*.csv").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            var site = name["redirects.".Length..^".csv".Length];
            if (!SiteName.IsValid(site))
            {
                errors.Add($"{name}: '{site}' is not a site name; name a site map redirects.<site>.csv after the first label of the site's hostname, lower-case, such as redirects.site-a.csv (ADR 0026).");
                continue;
            }

            if (Parse(file, errors) is { } map)
            {
                bySite[site] = map;
            }
        }

        return errors.Count == 0 && fallback is not null
            ? new SiteRedirects(fallback, bySite)
            : throw new InvalidOperationException($"The redirect map is invalid:\n{string.Join('\n', errors)}");
    }

    /// <summary>Register before Umbraco so a redirected path never reaches content routing.</summary>
    public static IApplicationBuilder UseRedirectMap(this IApplicationBuilder app, SiteRedirects redirects, SiteNames sites)
    {
        ArgumentNullException.ThrowIfNull(redirects);
        ArgumentNullException.ThrowIfNull(sites);
        sites.RequireKnown(redirects.BySite.Keys, "A redirects.<site>.csv file");

        return app.Use((context, next) =>
        {
            var request = context.Request;
            if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            {
                return next(context);
            }

            var rule = redirects.For(sites.For(request.Host.Host)).Find(request.Path.Value);
            if (rule is null)
            {
                return next(context);
            }

            // Keep campaign and tracking parameters unless the target sets its own query.
            var location = rule.Target.LocationFor(request.QueryString.Value);

            context.Response.StatusCode = (int)rule.Kind;
            context.Response.Headers.Location = location;
            return Task.CompletedTask;
        });
    }

    private static RedirectMap? Parse(string file, List<string> errors)
    {
        var (map, fileErrors) = RedirectMap.Parse(File.ReadAllText(file), ReservedPrefixes);
        errors.AddRange(fileErrors.Select(error => $"{Path.GetFileName(file)} {error}"));
        return map;
    }
}

/// <summary>
/// The redirect map for each site (ADR 0020, ADR 0026). A site with its own map uses only that map, so one site's rules
/// never apply to another site in a shared instance; every other site uses the default map.
/// </summary>
public sealed class SiteRedirects(RedirectMap fallback, IReadOnlyDictionary<string, RedirectMap> bySite)
{
    /// <summary>The map for sites without their own.</summary>
    public RedirectMap Default { get; } = fallback;

    /// <summary>The sites with their own map, and those maps.</summary>
    public IReadOnlyDictionary<string, RedirectMap> BySite { get; } = bySite;

    /// <summary>One map for every site.</summary>
    public static SiteRedirects ForEverySite(RedirectMap map) => new(map, new Dictionary<string, RedirectMap>());

    /// <summary>The map that serves requests for <paramref name="site"/> (null for a host that names no site).</summary>
    public RedirectMap For(string? site) => site is not null && BySite.TryGetValue(site, out var map) ? map : Default;
}
