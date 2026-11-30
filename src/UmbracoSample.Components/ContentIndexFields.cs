using System.Globalization;
using System.Text.RegularExpressions;
using Examine;
using Examine.Lucene;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using UmbracoSample.Components.Articles;

namespace UmbracoSample.Components;

/// <summary>
/// Adds the site's own fields to Umbraco's external index. For articles: the type slug, each topic key, each picked service
/// and industry key, the publish date as sortable ticks, the year, and every ancestor id (docs/components/articles.md, "Index fields"). For offices: the
/// region key, the place tokens and the ancestors (docs/components/office-finder.md). For every searchable page: the
/// site search fields (docs/components/search.md). They are written while each item
/// is indexed, from the values Umbraco indexes, so a re-index always rebuilds them.
/// </summary>
public sealed partial class ContentIndexFields(
    IExamineManager examine,
    Umbraco.Cms.Core.Web.IUmbracoContextFactory contexts,
    Search.SearchDocuments documents,
    Microsoft.Extensions.Logging.ILogger<ContentIndexFields> logger) : INotificationHandler<UmbracoApplicationStartingNotification>
{
    public void Handle(UmbracoApplicationStartingNotification notification)
    {
        if (examine.TryGetIndex(Constants.UmbracoIndexes.ExternalIndexName, out var index) && index is BaseIndexProvider provider)
        {
            provider.TransformingIndexValues += (_, e) =>
            {
                if (e.ValueSet.Category != Umbraco.Cms.Infrastructure.Examine.IndexTypes.Content)
                {
                    return;
                }

                var values = e.ValueSet.ItemType switch
                {
                    ArticleFields.ArticleAlias => Transform(e.ValueSet.Values),
                    Offices.OfficeFields.OfficeAlias => TransformOffice(e.ValueSet.Values),
                    _ => e.ValueSet.Values.ToDictionary(pair => pair.Key, pair => (IEnumerable<object>)pair.Value),
                };

                AddSearch(values, e.ValueSet.Values, Document(e.ValueSet.Id));
                e.SetValues(values);
            };
        }
    }

    /// <summary>
    /// Adds the site search fields to a page's indexed values when it is searchable (docs/components/search.md): the
    /// searchable flag, its ancestors, and the words of its title, summary and body. Pure, so its rules are unit-tested.
    /// </summary>
    public static void AddSearch(IDictionary<string, IEnumerable<object>> result, IReadOnlyDictionary<string, IReadOnlyList<object>> values, Search.SearchDocument? document)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(values);

        if (document is null)
        {
            return;
        }

        result[Search.SearchFields.SearchableField] = ["1"];
        if (!result.ContainsKey(ArticleFields.AncestorField))
        {
            AddAncestors(values, result);
        }

        Add(result, Search.SearchFields.TitleField, Domain.Text.SearchText.Words(document.Title, Search.SearchFields.MaxShortLength, Search.SearchFields.MaxShortWords));
        Add(result, Search.SearchFields.SummaryField, Domain.Text.SearchText.Words(document.Summary, Search.SearchFields.MaxShortLength, Search.SearchFields.MaxShortWords));
        Add(result, Search.SearchFields.TextField, Domain.Text.SearchText.Words(document.Body, Search.SearchFields.MaxBodyLength, Search.SearchFields.MaxBodyWords));
    }

    /// <summary>The page's search text from the published cache, which is current by the time Umbraco indexes it; null when it is not searchable.</summary>
    private Search.SearchDocument? Document(string id)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var nodeId))
        {
            return null;
        }

        // A page whose text cannot be read is still indexed for the listings and the finder, just not for search: one
        // broken block must never take the page, or a rebuild's batch, out of the index.
        try
        {
            using var reference = contexts.EnsureUmbracoContext();
            return reference.UmbracoContext.Content?.GetById(nodeId) is { } page ? documents.For(page) : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogUnreadableText(logger, exception, nodeId);
            return null;
        }
    }

    // The node id only, never content (ES-025).
    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "Left node {NodeId} out of site search: its text could not be read for the index.")]
    private static partial void LogUnreadableText(Microsoft.Extensions.Logging.ILogger logger, Exception exception, int nodeId);

    private static void Add(IDictionary<string, IEnumerable<object>> result, string field, IReadOnlyList<string> words)
    {
        if (words.Count > 0)
        {
            result[field] = [.. words.Cast<object>()];
        }
    }

    /// <summary>The indexed values with the article fields added. Pure, so every rule is unit-tested.</summary>
    public static IDictionary<string, IEnumerable<object>> Transform(IReadOnlyDictionary<string, IReadOnlyList<object>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var result = values.ToDictionary(pair => pair.Key, pair => (IEnumerable<object>)pair.Value);

        if (ArticleTypes.SlugOf(First(values, "articleType") is { } type ? DropdownValue(type) : null) is { } slug)
        {
            result[ArticleFields.TypeField] = [slug];
        }

        var topics = Keys(First(values, "topics")).Select(key => (object)key.ToString("N")).ToList();
        if (topics.Count > 0)
        {
            result[ArticleFields.TopicField] = topics;
        }

        var pages = Keys(First(values, "services")).Concat(Keys(First(values, "industries"))).Distinct().Select(key => (object)key.ToString("N")).ToList();
        if (pages.Count > 0)
        {
            result[ArticleFields.PageField] = pages;
        }

        if (Date(values.TryGetValue("publishDate", out var dates) && dates.Count > 0 ? dates[0] : null) is { } date)
        {
            result[ArticleFields.DateField] = [date.Ticks];
            result[ArticleFields.YearField] = [date.Year.ToString(CultureInfo.InvariantCulture)];
        }

        AddAncestors(values, result);
        return result;
    }

    private static void AddAncestors(IReadOnlyDictionary<string, IReadOnlyList<object>> values, IDictionary<string, IEnumerable<object>> result)
    {
        var ancestors = (First(values, "path") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(id => id.All(char.IsAsciiDigit))
            .Select(id => (object)id)
            .ToList();
        if (ancestors.Count > 0)
        {
            result[ArticleFields.AncestorField] = ancestors;
        }
    }

    /// <summary>
    /// The indexed values of an office with its region key, its place tokens (city and postal code, and the postal code
    /// without spaces) and its ancestors added. Pure, so every rule is unit-tested.
    /// </summary>
    public static IDictionary<string, IEnumerable<object>> TransformOffice(IReadOnlyDictionary<string, IReadOnlyList<object>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var result = values.ToDictionary(pair => pair.Key, pair => (IEnumerable<object>)pair.Value);

        if (Keys(First(values, "region")).FirstOrDefault() is var region && region != Guid.Empty)
        {
            result[Offices.OfficeFields.RegionField] = [region.ToString("N")];
        }

        var city = First(values, "city") ?? string.Empty;
        var postalCode = First(values, "postalCode") ?? string.Empty;
        var place = Domain.Offices.OfficeFinderQuery.Tokenise(city)
            .Concat(Domain.Offices.OfficeFinderQuery.Tokenise(postalCode))
            .Concat(Domain.Offices.OfficeFinderQuery.Tokenise(postalCode.Replace(" ", string.Empty, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .Select(token => (object)token)
            .ToList();
        if (place.Count > 0)
        {
            result[Offices.OfficeFields.PlaceField] = place;
        }

        AddAncestors(values, result);
        return result;
    }

    /// <summary>A dropdown is indexed as its stored JSON, such as <c>["News release"]</c>, or as the plain label.</summary>
    public static string DropdownValue(string raw)
    {
        var match = JsonString().Match(raw);
        return match.Success ? match.Groups["value"].Value : raw.Trim();
    }

    /// <summary>The document keys in a picker value: <c>umb://document/…</c> UDIs or bare GUIDs, comma or JSON separated.</summary>
    public static IEnumerable<Guid> Keys(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : KeyText().Matches(raw).Select(match => Guid.TryParse(match.Value, out var key) ? key : Guid.Empty).Where(key => key != Guid.Empty).Distinct();

    public static DateTime? Date(object? value) => value switch
    {
        DateTime date => date,
        DateTimeOffset date => date.UtcDateTime,
        long ticks when ticks > 0 && ticks < DateTime.MaxValue.Ticks => new DateTime(ticks),
        string text when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) => date,
        _ => null,
    };

    private static string? First(IReadOnlyDictionary<string, IReadOnlyList<object>> values, string key) =>
        values.TryGetValue(key, out var list) && list.Count > 0 ? list[0]?.ToString() : null;

    [GeneratedRegex("\"(?<value>[^\"]*)\"")]
    private static partial Regex JsonString();

    [GeneratedRegex("[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}")]
    private static partial Regex KeyText();
}

/// <summary>Declares the site's index fields' types on the external index: exact values, and the date as a sortable number.</summary>
public sealed class ContentIndexOptions : IConfigureNamedOptions<LuceneDirectoryIndexOptions>
{
    public void Configure(string? name, LuceneDirectoryIndexOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (name != Constants.UmbracoIndexes.ExternalIndexName)
        {
            return;
        }

        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.TypeField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.TopicField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.PageField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.YearField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.AncestorField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(ArticleFields.DateField, FieldDefinitionTypes.Long));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Offices.OfficeFields.RegionField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Offices.OfficeFields.PlaceField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Search.SearchFields.SearchableField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Search.SearchFields.TitleField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Search.SearchFields.SummaryField, FieldDefinitionTypes.Raw));
        options.FieldDefinitions.AddOrUpdate(new FieldDefinition(Search.SearchFields.TextField, FieldDefinitionTypes.Raw));
    }

    public void Configure(LuceneDirectoryIndexOptions options) => Configure(Options.DefaultName, options);
}
