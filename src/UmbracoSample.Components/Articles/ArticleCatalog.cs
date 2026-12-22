using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Domain.Articles;

namespace UmbracoSample.Components.Articles;

/// <summary>
/// Builds article cards, article pages, listing pages and content lists from published content and the article index
/// (docs/components/articles.md). Cards are built only from an article's published fields, so a card never shows more
/// than the article does; an article missing a required field is left out of every list.
/// </summary>
public sealed partial class ArticleCatalog(IArticleSearch search, IUmbracoContextAccessor contexts, ILogger<ArticleCatalog> logger, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor, People.PeopleCatalog people)
{
    /// <summary>Card images are requested at this width: twice the widest card.</summary>
    public const int CardImageWidth = 800;

    /// <summary>The topics in the site's taxonomy, in the editor's order, each with a unique slug.</summary>
    public static IReadOnlyList<TopicModel> TopicsFor(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var taxonomy = page.Root().Children().FirstOrDefault(child => child.ContentType.Alias == ArticleFields.TaxonomyAlias);
        if (taxonomy is null)
        {
            return [];
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        return [.. taxonomy.Children()
            .Where(child => child.ContentType.Alias == ArticleFields.TopicAlias)
            .Select(topic => new TopicModel(topic.Key, topic.Name, Anchor.Unique(Anchor.Words(topic.Name), used)))];
    }

    /// <summary>An article as cards show it, or null when a required field is missing or the type is not in the list.</summary>
    public ArticleSummary? Summary(IPublishedContent article, IReadOnlyList<TopicModel> siteTopics)
    {
        ArgumentNullException.ThrowIfNull(article);
        ArgumentNullException.ThrowIfNull(siteTopics);

        if (article.ContentType.Alias != ArticleFields.ArticleAlias)
        {
            return null;
        }

        var source = new PublishedBlockSource(article, logger);
        var type = ArticleTypes.SlugOf(source.Text("articleType")) is { } slug ? ArticleTypes.LabelOf(slug) : null;
        var summary = source.Text("summary")?.Trim();
        var date = source.Moment("publishDate");
        if (type is null || string.IsNullOrEmpty(summary) || date is null)
        {
            LogIncompleteArticle(logger, article.Key);
            return null;
        }

        // Only topics from this site's taxonomy count, whatever the picker holds.
        var picked = source.Contents("topics").ToHashSet();
        var topics = siteTopics.Where(topic => picked.Contains(topic.Key)).ToList();

        return new ArticleSummary(
            article.Id,
            article.Key,
            article.Value<string>("title") is { Length: > 0 } title ? title.Trim() : article.Name,
            article.Url(),
            type,
            DateOnly.FromDateTime(date.Value.UtcDateTime),
            summary,
            source.Image("listingImage", CardImageWidth, ImageModel.CandidateWidths),
            topics);
    }

    /// <summary>
    /// The article page's model, with the site's default disclaimer when the article has none. The page and its
    /// structured data both need it, so it is built once per request.
    /// </summary>
    public ArticleModel? Article(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return RequestCache.GetOrAdd(httpContextAccessor, $"{nameof(ArticleCatalog)}:{page.Key:N}", () => BuildArticle(page));
    }

    private ArticleModel? BuildArticle(IPublishedContent page)
    {
        if (Summary(page, TopicsFor(page)) is not { } summary)
        {
            return null;
        }

        var source = new PublishedBlockSource(page, logger);
        var settings = page.Root().Children().FirstOrDefault(child => child.ContentType.Alias == SiteChromeMapper.SettingsAlias);
        var disclaimer = Text(source.Text("disclaimer")) ?? Text(settings?.Value<string>("defaultDisclaimer"));
        var listing = page.Ancestors().FirstOrDefault(ancestor => ancestor.ContentType.Alias == ArticleFields.ListingAlias);

        // A picked author links to their page; the plain author line is the fallback.
        var author = people.People(source.Contents("author"), page) is { Count: > 0 } authors ? authors[0] : null;

        return new ArticleModel(summary, author, Text(source.Text("authorLine")), source.Link("mediaLink"), disclaimer, listing?.Url());
    }

    /// <summary>
    /// One page of a listing: its descendant articles, newest first, filtered by the query. The query is checked against
    /// what the listing offers and its page clamped to the results (<see cref="ListingQuery"/>).
    /// </summary>
    public ListingModel Listing(IPublishedContent listing, IReadOnlyDictionary<string, string?> parameters)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(parameters);

        var topics = TopicsFor(listing);
        var years = search.Years(listing.Id);
        var query = ListingQuery.Parse(
            parameters,
            ArticleTypes.All.Select(type => type.Slug).ToHashSet(StringComparer.Ordinal),
            topics.Select(topic => topic.Slug).ToHashSet(StringComparer.Ordinal),
            years.ToHashSet());

        IReadOnlyCollection<Guid>? topicKeys = query.Topic is { } slug ? [.. topics.Where(topic => topic.Slug == slug).Select(topic => topic.Key)] : null;
        var request = new ArticleSearchRequest(listing.Id, query.Type, topicKeys, query.Year, null, 0, ListingQuery.PageSize);
        var first = search.Search(request with { Skip = (query.Page - 1) * ListingQuery.PageSize });

        // A page past the end is clamped to the last page, and that page is fetched instead.
        var clamped = query.ClampTo(first.Total);
        var result = clamped.Page == query.Page ? first : search.Search(request with { Skip = (clamped.Page - 1) * ListingQuery.PageSize });

        return new ListingModel(
            clamped,
            [.. ArticleTypes.All.Select(type => new FilterOption(type.Slug, type.Label, type.Slug == clamped.Type))],
            [.. topics.Select(topic => new FilterOption(topic.Slug, topic.Name, topic.Slug == clamped.Topic))],
            [.. years.Select(year => new FilterOption(year.ToString(System.Globalization.CultureInfo.InvariantCulture), year.ToString(System.Globalization.CultureInfo.InvariantCulture), year == clamped.Year))],
            Summaries(result.Ids, topics),
            result.Total);
    }

    /// <summary>
    /// The items for a content list on <paramref name="page"/>: the picked articles in the editor's order, the latest
    /// articles on the site, or the latest that share a topic with the page, leaving the page itself out.
    /// </summary>
    public IReadOnlyList<ArticleSummary> ContentList(ContentListModel list, IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(page);

        var topics = TopicsFor(page);
        var root = page.Root();
        switch (list.Source)
        {
            case ContentListSource.Picked:
                return [.. list.PickedKeys
                    .Select(key => Cache()?.GetById(key))
                    .OfType<IPublishedContent>()
                    .Where(content => content.Root().Key == root.Key)
                    .Select(content => Summary(content, topics))
                    .OfType<ArticleSummary>()
                    .Take(list.Count)];

            case ContentListSource.Related:
                // A service or industry page is related to the articles that pick it; an article to those that share a
                // topic with it (docs/components/content-list.md). Other pages have no related articles.
                if (Offerings.OfferingFields.IsOffering(page))
                {
                    return PickedBy(page, list.Count);
                }

                var own = page.ContentType.Alias == ArticleFields.ArticleAlias ? Summary(page, topics)?.Topics : null;
                if (own is not { Count: > 0 })
                {
                    return [];
                }

                return Summaries(search.Search(new ArticleSearchRequest(root.Id, null, [.. own.Select(topic => topic.Key)], null, page.Id, 0, list.Count)).Ids, topics);

            default:
                IReadOnlyCollection<Guid>? topic = list.Topic is { } key ? [key] : null;
                return Summaries(search.Search(new ArticleSearchRequest(root.Id, list.TypeSlug, topic, null, null, 0, list.Count)).Ids, topics);
        }
    }

    /// <summary>The newest articles in this page's site that pick it, for a service or industry page.</summary>
    public IReadOnlyList<ArticleSummary> PickedBy(IPublishedContent page, int count)
    {
        ArgumentNullException.ThrowIfNull(page);

        return Summaries(search.Search(new ArticleSearchRequest(page.Root().Id, null, null, null, page.Id, 0, count, page.Key)).Ids, TopicsFor(page));
    }

    private List<ArticleSummary> Summaries(IEnumerable<int> ids, IReadOnlyList<TopicModel> topics) =>
        [.. ids.Select(id => Cache()?.GetById(id)).OfType<IPublishedContent>().Select(content => Summary(content, topics)).OfType<ArticleSummary>()];

    private Umbraco.Cms.Core.PublishedCache.IPublishedContentCache? Cache() =>
        contexts.TryGetUmbracoContext(out var context) ? context.Content : null;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Keys only, never content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Left article {ArticleKey} out of lists: its type, summary or publish date is missing or not valid.")]
    private static partial void LogIncompleteArticle(ILogger logger, Guid articleKey);
}
