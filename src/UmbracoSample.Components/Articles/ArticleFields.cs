namespace UmbracoSample.Components.Articles;

/// <summary>
/// Schema aliases and the extra Examine fields for articles (docs/components/articles.md, "Index fields").
/// Aliases name the schema in uSync, as the block aliases do; no site content or values live here.
/// </summary>
public static class ArticleFields
{
    public const string ArticleAlias = "article";
    public const string ListingAlias = "articleListing";
    public const string TaxonomyAlias = "taxonomy";
    public const string TopicAlias = "topic";

    /// <summary>The article type as its slug (<see cref="ArticleTypes"/>): an exact, unanalysed field.</summary>
    public const string TypeField = "sampleArticleType";

    /// <summary>Each topic's key, as 32 hex digits: one exact value per topic.</summary>
    public const string TopicField = "sampleArticleTopic";

    /// <summary>The publish date as ticks: a numeric field that the listing sorts on.</summary>
    public const string DateField = "sampleArticleDate";

    /// <summary>The publish year, four digits: an exact field for the year filter.</summary>
    public const string YearField = "sampleArticleYear";

    /// <summary>
    /// The key of each service and industry page the article picks, as 32 hex digits: one exact value per page, so a
    /// service or industry page finds the articles about it.
    /// </summary>
    public const string PageField = "sampleArticlePage";

    /// <summary>The id of every ancestor, from the content path: one exact value per ancestor, so a listing finds its descendants.</summary>
    public const string AncestorField = "sampleAncestor";
}

/// <summary>The fixed list of article types: the label editors pick and readers see, and the slug used in addresses and the index.</summary>
public static class ArticleTypes
{
    public static IReadOnlyList<(string Label, string Slug)> All { get; } =
    [
        ("Insight", "insight"),
        ("News release", "news-release"),
        ("Newsletter", "newsletter"),
        ("Podcast", "podcast"),
        ("Webinar", "webinar"),
        ("Case study", "case-study"),
        ("Video", "video"),
    ];

    /// <summary>The slug for a label from the back office, or null when the label is not in the list.</summary>
    public static string? SlugOf(string? label) =>
        All.FirstOrDefault(type => string.Equals(type.Label, label?.Trim(), StringComparison.OrdinalIgnoreCase)).Slug;

    /// <summary>The label for a slug, or null when the slug is not in the list.</summary>
    public static string? LabelOf(string? slug) =>
        All.FirstOrDefault(type => string.Equals(type.Slug, slug, StringComparison.Ordinal)).Label;
}
