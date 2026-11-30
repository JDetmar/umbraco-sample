using System.Globalization;
using Examine;
using Examine.Search;
using Umbraco.Cms.Core;

namespace UmbracoSample.Components.Offices;

/// <summary>
/// Finds offices in Umbraco's external index. The tokens come from <see cref="Domain.Offices.OfficeFinderQuery"/> and
/// hold only lower-case ASCII letters and digits, so the prefix query built from them cannot carry query syntax; the
/// region is a key the site chose (ES-026).
/// </summary>
public sealed class ExamineOfficeSearch(IExamineManager examine) : IOfficeSearch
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

        return [.. query.Execute(QueryOptions.SkipTake(0, OfficeFields.MaxOffices))
            .Select(result => int.TryParse(result.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0)];
    }

    /// <summary>A second guard: only lower-case ASCII letters and digits ever reach a query, whoever calls this.</summary>
    public static bool IsSafe(string token) =>
        token.Length is > 0 and <= Domain.Offices.OfficeFinderQuery.MaxTokenLength && token.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));
}
