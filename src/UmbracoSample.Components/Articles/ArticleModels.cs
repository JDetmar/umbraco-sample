using UmbracoSample.Domain.Articles;

namespace UmbracoSample.Components.Articles;

/// <summary>A topic from a site's taxonomy: its key, its name, and the slug the listing filter uses.</summary>
public sealed record TopicModel(Guid Key, string Name, string Slug);

/// <summary>An article as cards and lists show it, built only from its published fields.</summary>
public sealed record ArticleSummary(
    int Id,
    Guid Key,
    string Title,
    string Url,
    string TypeLabel,
    DateOnly PublishDate,
    string Summary,
    ImageModel? Image,
    IReadOnlyList<TopicModel> Topics);

/// <summary>An article page: its summary fields and what only the page itself shows.</summary>
public sealed record ArticleModel(
    ArticleSummary Summary,
    People.PersonModel? Author,
    string? AuthorLine,
    LinkModel? MediaLink,
    string? Disclaimer,
    string? ListingUrl);

/// <summary>One choice in a listing filter.</summary>
public sealed record FilterOption(string Value, string Label, bool Selected);

/// <summary>A page of an article listing with its filters (docs/components/article-listing.md).</summary>
public sealed record ListingModel(
    ListingQuery Query,
    IReadOnlyList<FilterOption> Types,
    IReadOnlyList<FilterOption> Topics,
    IReadOnlyList<FilterOption> Years,
    IReadOnlyList<ArticleSummary> Items,
    long Total)
{
    public int LastPage => ListingQuery.LastPage(Total);

    public IReadOnlyList<int?> PageNumbers => ListingQuery.PageNumbers(Query.Page, LastPage);
}

/// <summary>What to search for: articles below an ancestor, optionally filtered, newest first.</summary>
/// <param name="AncestorId">Only articles below this node: a listing, or a site root.</param>
/// <param name="TypeSlug">Only this article type.</param>
/// <param name="AnyTopics">Only articles with at least one of these topics; null for no topic filter.</param>
/// <param name="Year">Only articles published in this year.</param>
/// <param name="ExcludeId">Leave this article out, such as the page the results are shown on.</param>
/// <remarks>
/// <see cref="PickedBy"/> is a service or industry page's key: an article matches when it picks that page. With
/// <see cref="AnyTopics"/> as well, an article matches when it shares a topic <em>or</em> picks the page.
/// </remarks>
public sealed record ArticleSearchRequest(int AncestorId, string? TypeSlug, IReadOnlyCollection<Guid>? AnyTopics, int? Year, int? ExcludeId, int Skip, int Take, Guid? PickedBy = null);

/// <summary>One page of matching article ids, newest first, and how many match in all.</summary>
public sealed record ArticleSearchResult(IReadOnlyList<int> Ids, long Total)
{
    public static ArticleSearchResult None { get; } = new([], 0);
}

/// <summary>
/// Finds articles. Implemented over Umbraco's external Examine index (<see cref="ExamineArticleSearch"/>) and by fakes
/// in tests; the field mapping is in <see cref="ArticleFields"/>.
/// </summary>
public interface IArticleSearch
{
    ArticleSearchResult Search(ArticleSearchRequest request);

    /// <summary>The years that articles below this node were published in, newest first.</summary>
    IReadOnlyList<int> Years(int ancestorId);
}
