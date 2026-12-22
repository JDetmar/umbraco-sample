using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Components.Articles;
using UmbracoSample.Domain.Articles;
using UmbracoSample.Domain.Search;

namespace UmbracoSample.Components.Search;

/// <summary>One result as the results page shows it.</summary>
public sealed record SearchResultItem(string Title, string Url, string TypeLabel, string? Text, DateOnly? Date);

/// <summary>
/// One page of results for a query, with what the page needs to describe it: the total, the numbers of the first and
/// last result shown, and the page numbers to link to.
/// </summary>
public sealed record SearchResultsModel(SearchQuery Query, int Total, IReadOnlyList<SearchResultItem> Items)
{
    public int LastPage => SearchQuery.LastPage(Total);

    public int First => Total == 0 ? 0 : ((Query.Page - 1) * SearchQuery.PageSize) + 1;

    public int Last => Math.Min(Total, Query.Page * SearchQuery.PageSize);

    public IReadOnlyList<int?> PageNumbers => ListingQuery.PageNumbers(Query.Page, LastPage);
}

/// <summary>
/// Builds the search results page (docs/components/search.md): parses the query, searches this page's site, clamps
/// the page to the results, and builds each result from published content. A result the published cache no longer
/// holds, or that is no longer searchable, is left out.
/// </summary>
public sealed class SiteSearch(ISiteSearch search, SearchDocuments documents, IUmbracoContextAccessor contexts, ILogger<SiteSearch> logger)
{
    /// <summary>The page in the search page's site that holds the site search, or null when the site has none.</summary>
    public static IPublishedContent? SearchPageFor(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Root().Children().FirstOrDefault(child => child.ContentType.Alias == SearchFields.SearchResultsAlias && child.TemplateId is > 0);
    }

    /// <summary>
    /// The query string as the search page reads it: the first value of each key, keys case-insensitive. The page and the
    /// search rate limit both read it this way, so they agree on which requests search.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Parameters(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.ToDictionary(pair => pair.Key, pair => pair.Value.FirstOrDefault(), StringComparer.OrdinalIgnoreCase);
    }

    public SearchResultsModel Results(IPublishedContent searchPage, IReadOnlyDictionary<string, string?> parameters)
    {
        ArgumentNullException.ThrowIfNull(searchPage);
        ArgumentNullException.ThrowIfNull(parameters);

        var query = SearchQuery.Parse(parameters);
        if (!query.CanSearch)
        {
            return new SearchResultsModel(query with { Page = 1 }, 0, []);
        }

        var ids = search.Search(searchPage.Root().Id, query.Words).Ids;
        var clamped = query.ClampTo(ids.Count);
        var items = ids
            .Skip((clamped.Page - 1) * SearchQuery.PageSize)
            .Take(SearchQuery.PageSize)
            .Select(id => contexts.TryGetUmbracoContext(out var context) ? context.Content?.GetById(id) : null)
            .OfType<IPublishedContent>()
            .Select(Item)
            .OfType<SearchResultItem>()
            .ToList();

        return new SearchResultsModel(clamped, ids.Count, items);
    }

    private SearchResultItem? Item(IPublishedContent page)
    {
        if (documents.For(page) is not { } document)
        {
            return null;
        }

        var source = new PublishedBlockSource(page, logger);
        var (label, date) = page.ContentType.Alias switch
        {
            ArticleFields.ArticleAlias => (ArticleTypes.SlugOf(source.Text("articleType")) is { } slug ? ArticleTypes.LabelOf(slug) ?? "Article" : "Article", source.Moment("publishDate") is { } moment ? DateOnly.FromDateTime(moment.UtcDateTime) : (DateOnly?)null),
            Offerings.OfferingFields.ServiceAlias => ("Service", null),
            Offerings.OfferingFields.IndustryAlias => ("Industry", null),
            Offices.OfficeFields.OfficeAlias => ("Office", null),
            People.PeopleFields.PersonAlias => ("Person", null),
            _ => ("Page", null),
        };

        return new SearchResultItem(document.Title, page.Url(), label, document.Summary ?? PageText.Excerpt(document.Body, SearchFields.ExcerptLength), date);
    }
}
