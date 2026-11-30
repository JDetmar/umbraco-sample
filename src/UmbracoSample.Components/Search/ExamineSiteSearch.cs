using System.Globalization;
using Examine;
using Examine.Search;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using UmbracoSample.Domain.Search;
using UmbracoSample.Domain.Text;

namespace UmbracoSample.Components.Search;

/// <summary>The ids of the pages that match, best first.</summary>
public sealed record SiteSearchResult(IReadOnlyList<int> Ids)
{
    public static SiteSearchResult None { get; } = new([]);
}

/// <summary>Finds searchable pages below a site root. Implemented over Umbraco's external Examine index and by fakes in tests.</summary>
public interface ISiteSearch
{
    /// <summary>Every searchable page below <paramref name="rootId"/> (the root included) whose text holds every word, ranked.</summary>
    SiteSearchResult Search(int rootId, IReadOnlyList<string> words);
}

/// <summary>
/// Finds pages in Umbraco's external index, which holds published content only, using the fields that
/// <see cref="ContentIndexFields"/> adds. Each word must begin a word of the page's title, summary or body. The words
/// come from <see cref="SearchQuery"/> and hold only lower-case ASCII letters and digits, and are checked again here,
/// so the prefix query built from them cannot carry query syntax (ES-026). Matches are ranked by
/// <see cref="SearchRanking"/>: title first, then summary.
/// </summary>
public sealed partial class ExamineSiteSearch(IExamineManager examine, ILogger<ExamineSiteSearch> logger) : ISiteSearch
{
    private static readonly string[] SearchedFields = [SearchFields.TitleField, SearchFields.SummaryField, SearchFields.TextField];

    public SiteSearchResult Search(int rootId, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        var safe = words.Where(SearchText.IsWord).ToList();
        if (safe.Count == 0 || !examine.TryGetIndex(Constants.UmbracoIndexes.ExternalIndexName, out var index))
        {
            return SiteSearchResult.None;
        }

        var query = index.Searcher.CreateQuery(Umbraco.Cms.Infrastructure.Examine.IndexTypes.Content)
            .Field(SearchFields.SearchableField, "1")
            .And().Field(Articles.ArticleFields.AncestorField, rootId.ToString(CultureInfo.InvariantCulture));

        foreach (var word in safe)
        {
            query = query.And().GroupedOr(SearchedFields, word.MultipleCharacterWildcard());
        }

        var results = query
            .SelectFields(new HashSet<string>(StringComparer.Ordinal) { ExamineFieldNames.ItemIdFieldName, SearchFields.TitleField, SearchFields.SummaryField })
            .Execute(QueryOptions.SkipTake(0, SearchFields.MaxCandidates));
        if (results.TotalItemCount > SearchFields.MaxCandidates)
        {
            LogTooManyMatches(logger, results.TotalItemCount, SearchFields.MaxCandidates);
        }

        var candidates = results
            .Select(result => int.TryParse(result.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? new SearchCandidate(id, Values(result, SearchFields.TitleField), Values(result, SearchFields.SummaryField))
                : null)
            .OfType<SearchCandidate>();

        return new SiteSearchResult([.. SearchRanking.Rank(candidates, safe).Select(candidate => candidate.Id)]);
    }

    private static IReadOnlyList<string> Values(ISearchResult result, string field) =>
        result.AllValues.TryGetValue(field, out var values) ? values : [];

    [LoggerMessage(Level = LogLevel.Warning, Message = "A site search matched {Total} pages and ranks only the first {Cap}.")]
    private static partial void LogTooManyMatches(ILogger logger, long total, int cap);
}
