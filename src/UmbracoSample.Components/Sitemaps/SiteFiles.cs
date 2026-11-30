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
/// left out of the sitemap by its own switch, which every fixture page sets.
/// </summary>
public sealed partial class SiteFiles(IUmbracoContextFactory contexts, Umbraco.Cms.Core.Services.Navigation.IDocumentNavigationQueryService navigation, SearchDocuments documents, ILogger<SiteFiles> logger)
{
    public const string HideFromSitemapAlias = "hideFromSitemap";

    /// <summary>The sitemap's entries for <paramref name="host"/>, in content-tree order.</summary>
    public IReadOnlyList<SitemapEntry> Entries(string host)
    {
        using var reference = contexts.EnsureUmbracoContext();
        var context = reference.UmbracoContext;
        if (RootFor(context, host) is not { } root)
        {
            return [];
        }

        var entries = new List<SitemapEntry>();
        foreach (var page in root.DescendantsOrSelf())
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

            entries.Add(new SitemapEntry(location, DateOnly.FromDateTime(page.UpdateDate)));
        }

        return entries;
    }

    public bool IsListed(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return documents.IsSearchable(page) && page.Value<bool>(HideFromSitemapAlias) is false;
    }

    private IPublishedContent? RootFor(IUmbracoContext context, string host)
    {
        var roots = navigation.TryGetRootKeys(out var keys)
            ? keys.Select(key => context.Content?.GetById(key)).OfType<IPublishedContent>().ToList()
            : [];
        var domain = context.Domains?.GetAll(includeWildcards: false)
            .FirstOrDefault(domain => string.Equals(HostOf(domain.Name), host, StringComparison.OrdinalIgnoreCase));
        return domain is not null
            ? roots.FirstOrDefault(root => root.Id == domain.ContentId)
            : roots.FirstOrDefault();
    }

    /// <summary>A domain is written as a host, with or without a scheme and a path.</summary>
    private static string HostOf(string domain) =>
        Uri.TryCreate(domain.Contains("://", StringComparison.Ordinal) ? domain : "https://" + domain, UriKind.Absolute, out var uri) ? uri.Host : domain;

    // Keys only, never content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Left page {PageKey} out of the sitemap: it has no absolute address.")]
    private static partial void LogUnroutablePage(ILogger logger, Guid pageKey);
}
