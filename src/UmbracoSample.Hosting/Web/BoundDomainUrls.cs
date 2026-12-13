using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Security;

namespace UmbracoSample.Hosting.Web;

/// <summary>
/// Page addresses on a host that binds its sites' hostnames as Umbraco domains (docs/multi-site.md, Links). A bound
/// domain is a hostname without a port, and Umbraco renders a link relative only when the request's scheme, host and
/// port all match the domain's; otherwise it builds an absolute URL from the domain. Where a site answers on another
/// port, as under <c>make run</c>, every link then pointed at port 80. Two rules put that right:
/// <list type="number">
/// <item>A link to a page of the request's own site is a site-relative path, whatever port the request came in on.</item>
/// <item>In Development only, an absolute address on one of this host's hostnames takes the request's port: every
/// hostname is served by this one instance, on the same port. Outside Development the domain's default port stands, so
/// a request with a forged port in its Host header can never put that port into a canonical link or the sitemap.</item>
/// </list>
/// A link to another site stays absolute, as Umbraco renders it. Any other address is left as it is.
/// </summary>
public static class BoundDomainUrls
{
    /// <summary>The address to render for <paramref name="url"/>, as Umbraco built it for the request to <paramref name="current"/>.</summary>
    public static Uri Rewrite(Uri url, UrlMode mode, Uri current, SiteNames sites, bool takeRequestPort)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(sites);

        // Only an address built from a bound domain: http or https, on one of this host's hostnames, with no port of its own.
        if (!url.IsAbsoluteUri || url.Scheme is not ("http" or "https") || !url.IsDefaultPort || sites.For(url.Host) is null
            || !current.IsAbsoluteUri)
        {
            return url;
        }

        if (mode == UrlMode.Auto && string.Equals(url.Host, current.Host, StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(url.PathAndQuery + url.Fragment, UriKind.Relative);
        }

        return takeRequestPort && !current.IsDefaultPort ? new UriBuilder(url) { Port = current.Port }.Uri : url;
    }

    /// <summary>Replaces Umbraco's content URL provider with <see cref="BoundDomainUrlProvider"/>; for a host that binds domains.</summary>
    public static IUmbracoBuilder AddBoundDomainUrls(this IUmbracoBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UrlProviders().Replace<NewDefaultUrlProvider, BoundDomainUrlProvider>();
        return builder;
    }
}

/// <summary>Umbraco's content URL provider, with its addresses passed through <see cref="BoundDomainUrls.Rewrite"/>.</summary>
public sealed class BoundDomainUrlProvider(
    IOptionsMonitor<RequestHandlerSettings> requestSettings,
    ILogger<NewDefaultUrlProvider> logger,
    ISiteDomainMapper siteDomainMapper,
    IUmbracoContextAccessor umbracoContextAccessor,
    UriUtility uriUtility,
    IPublishedContentCache publishedContentCache,
    IDomainCache domainCache,
    IIdKeyMap idKeyMap,
    IDocumentUrlService documentUrlService,
    IDocumentNavigationQueryService navigationQueryService,
    IPublishedContentStatusFilteringService publishedContentStatusFilteringService,
    ILanguageService languageService,
    SiteNames sites,
    IHostEnvironment environment)
    : NewDefaultUrlProvider(
        requestSettings,
        logger,
        siteDomainMapper,
        umbracoContextAccessor,
        uriUtility,
        publishedContentCache,
        domainCache,
        idKeyMap,
        documentUrlService,
        navigationQueryService,
        publishedContentStatusFilteringService,
        languageService)
{
    private readonly bool _takeRequestPort = environment.IsDevelopment();

    public override UrlInfo? GetUrl(IPublishedContent content, UrlMode mode, string? culture, Uri current) =>
        Rewrite(base.GetUrl(content, mode, culture, current), mode, current);

    /// <summary>The page's addresses on each of its domains, as the back office lists them; always absolute.</summary>
    public override IEnumerable<UrlInfo> GetOtherUrls(int id, Uri current) =>
        base.GetOtherUrls(id, current).Select(info => Rewrite(info, UrlMode.Absolute, current)!);

    private UrlInfo? Rewrite(UrlInfo? info, UrlMode mode, Uri current) =>
        info?.Url is { } url
            ? UrlInfo.FromUri(BoundDomainUrls.Rewrite(url, mode, current, sites, _takeRequestPort), info.Provider, info.Culture, info.IsExternal)
            : info;
}
