using System.Globalization;

namespace UmbracoSample.Domain.Articles;

/// <summary>
/// The filters and page of an article listing, read from its query string (docs/components/article-listing.md).
/// Every value is checked against what the listing actually offers: an unknown type, topic or year is ignored, and the
/// page is a positive number, clamped to the last page once the result count is known. Parsing never throws, so a
/// crafted address can only ever produce the unfiltered first page (ES-026).
/// </summary>
public sealed record ListingQuery(string? Type, string? Topic, int? Year, int Page)
{
    public const string TypeKey = "type";
    public const string TopicKey = "topic";
    public const string YearKey = "year";
    public const string PageKey = "page";

    /// <summary>Articles per page.</summary>
    public const int PageSize = 12;

    /// <summary>Longest value read for any parameter; anything longer is not a value the listing offers.</summary>
    public const int MaxValueLength = 100;

    public static ListingQuery FirstPage { get; } = new(null, null, null, 1);

    /// <summary>True when any filter is set or the page is past the first: such an address is not the canonical one.</summary>
    public bool IsFilteredOrPaged => Type is not null || Topic is not null || Year is not null || Page > 1;

    /// <summary>
    /// Reads the query. <paramref name="query"/> holds the first value of each parameter as the request gave it;
    /// <paramref name="types"/>, <paramref name="topics"/> and <paramref name="years"/> are the values the listing offers.
    /// Type and topic values compare exactly, after trimming; so do years, which must be four digits.
    /// </summary>
    public static ListingQuery Parse(
        IReadOnlyDictionary<string, string?> query,
        IReadOnlySet<string> types,
        IReadOnlySet<string> topics,
        IReadOnlySet<int> years)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(years);

        return new ListingQuery(
            OneOf(Value(query, TypeKey), types),
            OneOf(Value(query, TopicKey), topics),
            ParseYear(Value(query, YearKey), years),
            ParsePage(Value(query, PageKey)));
    }

    /// <summary>The last page for this many results: at least 1, so an empty listing still has its first page.</summary>
    public static int LastPage(long total) => total <= PageSize ? 1 : (int)Math.Min(int.MaxValue, ((total - 1) / PageSize) + 1);

    /// <summary>This query with its page brought within 1 and the last page for <paramref name="total"/> results.</summary>
    public ListingQuery ClampTo(long total) => this with { Page = Math.Clamp(Page, 1, LastPage(total)) };

    /// <summary>The query string for this query at <paramref name="page"/>: only the parameters that are set, page 1 left out.</summary>
    public string ToQueryString(int page)
    {
        var parts = new List<string>(4);
        Add(parts, TypeKey, Type);
        Add(parts, TopicKey, Topic);
        Add(parts, YearKey, Year?.ToString(CultureInfo.InvariantCulture));
        Add(parts, PageKey, page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null);
        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    /// <summary>
    /// The page numbers to link to: all of them up to seven pages; beyond that the first, the last, and the current page
    /// with its neighbours, with null where pages are left out.
    /// </summary>
    public static IReadOnlyList<int?> PageNumbers(int current, int last)
    {
        if (last <= 7)
        {
            return [.. Enumerable.Range(1, Math.Max(1, last)).Select(page => (int?)page)];
        }

        current = Math.Clamp(current, 1, last);
        var shown = new SortedSet<int> { 1, last, current };
        for (var page = Math.Max(1, current - 1); page <= Math.Min(last, current + 1); page++)
        {
            shown.Add(page);
        }

        var numbers = new List<int?>();
        int? previous = null;
        foreach (var page in shown)
        {
            if (previous is { } before && page - before > 1)
            {
                numbers.Add(null);
            }

            numbers.Add(page);
            previous = page;
        }

        return numbers;
    }

    private static string? Value(IReadOnlyDictionary<string, string?> query, string key) =>
        query.TryGetValue(key, out var value) && value is not null && value.Length <= MaxValueLength ? value.Trim() : null;

    private static string? OneOf(string? value, IReadOnlySet<string> allowed) =>
        value is { Length: > 0 } && allowed.Contains(value) ? value : null;

    private static int? ParseYear(string? value, IReadOnlySet<int> years) =>
        value is { Length: 4 } && value.All(char.IsAsciiDigit) && years.Contains(int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture))
            ? int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)
            : null;

    /// <summary>One to nine ASCII digits, at least 1; anything else is the first page.</summary>
    private static int ParsePage(string? value) =>
        value is { Length: > 0 and <= 9 } && value.All(char.IsAsciiDigit) && int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture) is var page and > 0
            ? page
            : 1;

    private static void Add(List<string> parts, string key, string? value)
    {
        if (value is not null)
        {
            parts.Add($"{key}={Uri.EscapeDataString(value)}");
        }
    }
}
