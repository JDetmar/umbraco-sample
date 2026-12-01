using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace UmbracoSample.Security;

public static class SecurityHeadersMiddleware
{
    /// <summary>
    /// Adds the security headers to every response, including static files and error pages, with the content security
    /// policy built from the host's <paramref name="allowlist"/> for the request's site (<paramref name="sites"/>).
    /// Register it before Umbraco so that it wraps the whole pipeline. Every policy is built, and the allowlist validated,
    /// once at startup.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, IReadOnlyList<ThirdPartyOrigin> allowlist, SiteNames sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        var policies = SitePolicies.From(allowlist);
        sites.RequireKnown(allowlist.SelectMany(entry => entry.Sites ?? Enumerable.Empty<string>()), "The third-party allowlist");

        return app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                SecurityHeaders.Apply(context.Request, context.Response.Headers, policies.For(sites.For(context.Request.Host.Host)));
                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}

/// <summary>
/// The site content security policy for each site (ADR 0020, ADR 0026): one for every site an allowlist entry names, and
/// one for every other site. Built up front, so a request's Host header only selects a policy and never grows a cache.
/// </summary>
public sealed class SitePolicies
{
    private readonly Dictionary<string, string> _bySite;
    private readonly string _other;

    private SitePolicies(Dictionary<string, string> bySite, string other)
    {
        _bySite = bySite;
        _other = other;
    }

    public static SitePolicies From(IReadOnlyList<ThirdPartyOrigin> allowlist)
    {
        ArgumentNullException.ThrowIfNull(allowlist);
        SecurityHeaders.Validate(allowlist);

        var sites = allowlist.SelectMany(entry => entry.Sites ?? Enumerable.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase);
        var bySite = sites.ToDictionary(site => site, site => SecurityHeaders.ContentSecurityPolicy(allowlist, site), StringComparer.OrdinalIgnoreCase);
        return new SitePolicies(bySite, SecurityHeaders.ContentSecurityPolicy(allowlist));
    }

    /// <summary>The policy for pages of <paramref name="site"/> (null for a host that names no site).</summary>
    public string For(string? site) => site is not null && _bySite.TryGetValue(site, out var policy) ? policy : _other;
}
