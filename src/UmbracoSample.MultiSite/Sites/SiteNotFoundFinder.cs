using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// Serves each site's own page-not-found page, with status 404, when no page matches (ADR 0024). Umbraco's configured
/// 404 page is one page for the whole instance, so it would show one site's page on another. A request whose host is
/// not bound to a site gets Umbraco's plain 404.
/// </summary>
public sealed class SiteNotFoundFinder(IOptions<SiteRootsOptions> roots, IUmbracoContextAccessor contexts) : IContentLastChanceFinder
{
    public Task<bool> TryFindContent(IPublishedRequestBuilder request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Domain is not { } domain || !contexts.TryGetUmbracoContext(out var context))
        {
            return Task.FromResult(false);
        }

        var rootKey = context.Content?.GetById(domain.ContentId)?.Key;
        var site = roots.Value.Sites.Values.FirstOrDefault(root => root.Content == rootKey);
        var notFound = site is null ? null : context.Content?.GetById(site.NotFound);
        if (notFound is null)
        {
            return Task.FromResult(false);
        }

        request.SetPublishedContent(notFound);
        request.SetIs404();
        return Task.FromResult(true);
    }
}
