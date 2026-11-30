using System.Globalization;
using Examine;
using Examine.Search;
using Umbraco.Cms.Core;

namespace UmbracoSample.Components.Articles;

/// <summary>
/// Finds articles in Umbraco's external index, which holds published content only, using the fields that
/// <see cref="ContentIndexFields"/> adds. Every value in a query is one the site chose (an id, a known slug, a topic
/// key or a year), never raw request text, so a query cannot be shaped by a visitor (ES-026).
/// </summary>
public sealed class ExamineArticleSearch(IExamineManager examine) : IArticleSearch
{
    /// <summary>The most articles read to list the years on offer: far more than a listing holds.</summary>
    public const int MaxYearScan = 10_000;

    public ArticleSearchResult Search(ArticleSearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Query(request.AncestorId) is not { } query)
        {
            return ArticleSearchResult.None;
        }

        if (request.TypeSlug is { } type)
        {
            query = query.And().Field(ArticleFields.TypeField, type);
        }

        var topicValues = request.AnyTopics?.Select(topic => topic.ToString("N")).ToArray();
        var pageValue = request.PickedBy?.ToString("N");
        if (topicValues is { Length: > 0 } && pageValue is not null)
        {
            // Related to the page: either it shares a topic, or it picks the page.
            query = query.And(inner => inner.GroupedOr([ArticleFields.TopicField], topicValues).Or().Field(ArticleFields.PageField, pageValue));
        }
        else if (pageValue is not null)
        {
            query = query.And().Field(ArticleFields.PageField, pageValue);
        }
        else if (topicValues is not null)
        {
            if (topicValues.Length == 0)
            {
                return ArticleSearchResult.None;
            }

            query = query.And().GroupedOr([ArticleFields.TopicField], topicValues);
        }

        if (request.Year is { } year)
        {
            query = query.And().Field(ArticleFields.YearField, year.ToString(CultureInfo.InvariantCulture));
        }

        if (request.ExcludeId is { } exclude)
        {
            query = query.Not().Id(exclude.ToString(CultureInfo.InvariantCulture));
        }

        var results = query
            .OrderByDescending(new SortableField(ArticleFields.DateField, SortType.Long))
            .Execute(QueryOptions.SkipTake(Math.Max(0, request.Skip), Math.Max(0, request.Take)));

        return new ArticleSearchResult(
            [.. results.Select(result => int.TryParse(result.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0).Where(id => id > 0)],
            results.TotalItemCount);
    }

    public IReadOnlyList<int> Years(int ancestorId)
    {
        if (Query(ancestorId) is not { } query)
        {
            return [];
        }

        // Only the year is read back, not every stored field of every article.
        return [.. query.SelectField(ArticleFields.YearField).Execute(QueryOptions.SkipTake(0, MaxYearScan))
            .Select(result => result.Values.TryGetValue(ArticleFields.YearField, out var year) && int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0)
            .Where(year => year > 0)
            .Distinct()
            .OrderDescending()];
    }

    private IBooleanOperation? Query(int ancestorId)
    {
        if (!examine.TryGetIndex(Constants.UmbracoIndexes.ExternalIndexName, out var index))
        {
            return null;
        }

        // Only articles with a type from the fixed list can render as cards, so only they are counted: a type added to the
        // dropdown in the back office but not to ArticleTypes never makes the total disagree with the cards shown.
        // The publish date is mandatory in the schema, so an article that renders always has one.
        return index.Searcher.CreateQuery(Umbraco.Cms.Infrastructure.Examine.IndexTypes.Content)
            .Field(ExamineFieldNames.ItemTypeFieldName, ArticleFields.ArticleAlias)
            .And().Field(ArticleFields.AncestorField, ancestorId.ToString(CultureInfo.InvariantCulture))
            .And().GroupedOr([ArticleFields.TypeField], [.. ArticleTypes.All.Select(type => type.Slug)]);
    }
}
