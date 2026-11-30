using System.Globalization;
using Examine;
using Examine.Search;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;

namespace UmbracoSample.Components.Offices;

/// <summary>
/// Finds offices in Umbraco's external index. The tokens come from <see cref="Domain.Offices.OfficeFinderQuery"/> and
/// hold only lower-case ASCII letters and digits, so the prefix query built from them cannot carry query syntax; the
/// region is a key the site chose (ES-026).
/// </summary>
public sealed partial class ExamineOfficeSearch(IExamineManager examine, ILogger<ExamineOfficeSearch> logger) : IOfficeSearch
{
    public IReadOnlyList<int> Search(int ancestorId, Guid? region, IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        if (!examine.TryGetIndex(Constants.UmbracoIndexes.ExternalIndexName, out var index))
        {
            return [];
        }

        var query = index.Searcher.CreateQuery(Umbraco.Cms.Infrastructure.Examine.IndexTypes.Content)
            .Field(ExamineFieldNames.ItemTypeFieldName, OfficeFields.OfficeAlias)
            .And().Field(Articles.ArticleFields.AncestorField, ancestorId.ToString(CultureInfo.InvariantCulture));

        if (region is { } key)
        {
            query = query.And().Field(OfficeFields.RegionField, key.ToString("N"));
        }

        foreach (var token in tokens.Where(IsSafe))
        {
            query = query.And().Field(OfficeFields.PlaceField, token.MultipleCharacterWildcard());
        }

        var results = query.Execute(QueryOptions.SkipTake(0, OfficeFields.MaxOffices));
        if (results.TotalItemCount > OfficeFields.MaxOffices)
        {
            // The finder has no paging (docs/components/office-finder.md): past the cap, offices silently go missing.
            LogTooManyOffices(logger, results.TotalItemCount, OfficeFields.MaxOffices);
        }

        return [.. results
            .Select(result => int.TryParse(result.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0)];
    }

    /// <summary>A second guard: only lower-case ASCII letters and digits ever reach a query, whoever calls this.</summary>
    public static bool IsSafe(string token) =>
        token.Length is > 0 and <= Domain.Offices.OfficeFinderQuery.MaxTokenLength && token.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The office finder matched {Total} offices and shows only the first {Cap}: the finder needs paging.")]
    private static partial void LogTooManyOffices(ILogger logger, long total, int cap);
}
