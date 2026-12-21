namespace UmbracoSample.Components.Search;

/// <summary>
/// Schema aliases and the Examine fields for site search (docs/components/search.md). Aliases name the schema in uSync,
/// as the block aliases do; no site content or values live here.
/// </summary>
public static class SearchFields
{
    public const string SearchResultsAlias = "searchResults";

    /// <summary>
    /// The search results template: the template a page is rendered with when it runs the site search, and the name of
    /// its view (<c>SearchResults.cshtml</c>). Umbraco may name it without the same case, so compare it without case.
    /// </summary>
    public const string SearchResultsTemplateAlias = "SearchResults";

    /// <summary>The page property that leaves a page out of site search.</summary>
    public const string HideFromSearchAlias = "hideFromSearch";

    /// <summary>"1" on every page that site search may return: one with a template that is not left out.</summary>
    public const string SearchableField = "sampleSearch";

    /// <summary>The words of the page's title, one exact value per word.</summary>
    public const string TitleField = "sampleSearchTitle";

    /// <summary>The words of the page's summary, one exact value per word.</summary>
    public const string SummaryField = "sampleSearchSummary";

    /// <summary>The words of the page's body text (<see cref="PageText"/>), one exact value per word.</summary>
    public const string TextField = "sampleSearchText";

    /// <summary>Longest body text read for the index, in characters.</summary>
    public const int MaxBodyLength = 20_000;

    /// <summary>Most distinct body words indexed per page.</summary>
    public const int MaxBodyWords = 3_000;

    /// <summary>Most distinct title or summary words indexed per page.</summary>
    public const int MaxShortWords = 100;

    /// <summary>Longest title or summary read for the index, in characters.</summary>
    public const int MaxShortLength = 1_000;

    /// <summary>
    /// Most matches ranked for one search: above the size of a large site (about 1,500 pages), so every match is ranked
    /// and counted. A search that matches more logs a warning, because past this the ranking and the total are partial.
    /// </summary>
    public const int MaxCandidates = 5_000;

    /// <summary>Longest excerpt shown under a result without a summary, in characters.</summary>
    public const int ExcerptLength = 200;
}
