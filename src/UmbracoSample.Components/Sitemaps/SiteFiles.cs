using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Components.Search;

namespace UmbracoSample.Components.Sitemaps;

/// <summary>
/// Builds the sitemap and robots.txt for the site a request is for (docs/components/sitemap.md). The site is the root
/// whose domain matches the request's host, or the first root when no domain is set, as on a single-site instance
/// (ADR 0020). A page is listed when site search may return it (<see cref="SearchDocuments"/>: published, with a
/// template, not the search or not-found page, not hidden from search, not an incomplete bio or office) and it is not
/// left out of the sitemap by its own switch, which every fixture page sets. Absolute addresses come from the site's
/// Umbraco domain when it has one; without one, Umbraco and robots.txt use the request's host (DEV-022).
/// </summary>
public sealed partial class SiteFiles(IUmbracoContextFactory contexts, Umbraco.Cms.Core.Services.Navigation.IDocumentNavigationQueryService navigation, SearchDocuments documents, ILogger<SiteFiles> logger)
{
    public const string HideFromSitemapAlias = "hideFromSitemap";

    /// <summary>The sitemap's entries for <paramref name="host"/>, in content-tree order, at most <see cref="SitemapXml.MaxEntries"/>.</summary>
    public IReadOnlyList<SitemapEntry> Entries(string host)
    {
        using var reference = contexts.EnsureUmbracoContext();
        var context = reference.UmbracoContext;
        if (SiteFor(context, host) is not { } site)
        {
            return [];
        }

        var entries = new List<SitemapEntry>();
        foreach (var page in site.Root.DescendantsOrSelf())
        {
            if (!IsListed(page))
            {
                continue;
            }

            var url = page.Url(mode: UrlMode.Absolute);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var location))
            {
                LogUnroutablePage(logger, page.Key);
                continue;
            }

            if (entries.Count == SitemapXml.MaxEntries)
            {
                LogTooManyPages(logger, SitemapXml.MaxEntries);
                break;
            }

            entries.Add(new SitemapEntry(location, DateOnly.FromDateTime(page.UpdateDate)));
        }

        return entries;
    }

    /// <summary>
    /// Where robots.txt says the sitemap is: on the site's own domain when it has one, so a request that reaches the
    /// site by another host name never changes it; otherwise on <paramref name="requestBase"/>, the address the request came in on.
    /// On a domain, the address is the root's absolute URL as Umbraco renders it, so it has the same scheme and port as
    /// the sitemap's entries.
    /// </summary>
    public Uri SitemapLocation(string host, Uri requestBase)
    {
        ArgumentNullException.ThrowIfNull(requestBase);

        using var reference = contexts.EnsureUmbracoContext();
        if (SiteFor(reference.UmbracoContext, host) is not { Domain: { } domain } site)
        {
            return new Uri(requestBase, SitemapPath);
        }

        return new Uri(Uri.TryCreate(site.Root.Url(mode: UrlMode.Absolute), UriKind.Absolute, out var root) ? root : domain, SitemapPath);
    }

    public const string SitemapPath = "/sitemap.xml";

    public bool IsListed(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return documents.IsSearchable(page) && page.Value<bool>(HideFromSitemapAlias) is false;
    }

    /// <summary>
    /// The site for <paramref name="host"/>: the node its Umbraco domain is assigned to, with that domain's address; or,
    /// with no matching domain, the first root and no address of its own. A multi-site instance should give every root
    /// a domain; the fallback is logged there.
    /// </summary>
    private (IPublishedContent Root, Uri? Domain)? SiteFor(IUmbracoContext context, string host)
    {
        var domain = context.Domains?.GetAll(includeWildcards: false)
            .FirstOrDefault(domain => string.Equals(BaseOf(domain.Name)?.Host, host, StringComparison.OrdinalIgnoreCase));
        if (domain is not null && context.Content?.GetById(domain.ContentId) is { } node)
        {
            return (node, BaseOf(domain.Name));
        }

        var roots = navigation.TryGetRootKeys(out var keys)
            ? keys.Select(key => context.Content?.GetById(key)).OfType<IPublishedContent>().ToList()
            : [];
        if (roots.Count > 1)
        {
            LogNoDomain(logger, roots.Count);
        }

        return roots.Count > 0 ? (roots[0], null) : null;
    }

    /// <summary>A domain is written as a host, with or without a scheme and a path; https is assumed without a scheme.</summary>
    private static Uri? BaseOf(string domain) =>
        Uri.TryCreate(domain.Contains("://", StringComparison.Ordinal) ? domain : "https://" + domain, UriKind.Absolute, out var uri)
            ? new Uri(uri.GetLeftPart(UriPartial.Authority))
            : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sitemap for a host without a domain used the first of {Count} roots; give every root a domain.")]
    private static partial void LogNoDomain(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sitemap holds the first {Cap} pages only, the protocol's limit; the site needs a sitemap index.")]
    private static partial void LogTooManyPages(ILogger logger, int cap);

    // Keys only, never content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Left page {PageKey} out of the sitemap: it has no absolute address.")]
    private static partial void LogUnroutablePage(ILogger logger, Guid pageKey);
}
