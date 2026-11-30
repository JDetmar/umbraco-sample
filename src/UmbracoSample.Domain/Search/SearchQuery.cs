using System.Globalization;
using UmbracoSample.Domain.Text;

namespace UmbracoSample.Domain.Search;

/// <summary>
/// A site search, read from its query string (docs/components/search.md): the visitor's text and the results page.
/// The text is untrusted. It is cut to a length limit and broken into search words of lower-case ASCII letters and
/// digits only (<see cref="SearchText"/>), so no character that means something to a search query language can ever
/// reach a query (ES-026). The page is a positive number, clamped to the last page once the result count is known.
/// Parsing never throws.
/// </summary>
public sealed record SearchQuery(string Text, IReadOnlyList<string> Words, int Page)
{
    public const string TextKey = "q";
    public const string PageKey = "page";

    /// <summary>Results per page.</summary>
    public const int PageSize = 10;

    /// <summary>Longest text kept, in characters; anything longer is cut, not rejected.</summary>
    public const int MaxTextLength = 100;

    /// <summary>Most words searched for; every word must match, so more would only narrow the results to nothing.</summary>
    public const int MaxWords = 8;

    /// <summary>Longest page value read; anything longer is the first page.</summary>
    private const int MaxPageDigits = 9;

    /// <summary>True when there is anything to search for. Without words, the page asks for some rather than listing every page.</summary>
    public bool CanSearch => Words.Count > 0;

    /// <summary>True when the visitor typed text that holds no letters or digits the search can use, such as <c>*</c>.</summary>
    public bool HasUnusableText => Text.Length > 0 && Words.Count == 0;

    /// <summary>Reads the query. <paramref name="query"/> holds the first value of each parameter as the request gave it.</summary>
    public static SearchQuery Parse(IReadOnlyDictionary<string, string?> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var text = query.TryGetValue(TextKey, out var raw) ? SearchText.Clean(raw, MaxTextLength) : string.Empty;
        return new SearchQuery(text, SearchText.Words(text, MaxTextLength, MaxWords), ParsePage(query.TryGetValue(PageKey, out var page) ? page : null));
    }

    /// <summary>The last page for this many results: at least 1, so an empty result still has its first page.</summary>
    public static int LastPage(long total) => total <= PageSize ? 1 : (int)Math.Min(int.MaxValue, ((total - 1) / PageSize) + 1);

    /// <summary>This query with its page brought within 1 and the last page for <paramref name="total"/> results.</summary>
    public SearchQuery ClampTo(long total) => this with { Page = Math.Clamp(Page, 1, LastPage(total)) };

    /// <summary>The query string for this search at <paramref name="page"/>: the text, and the page when past the first.</summary>
    public string ToQueryString(int page)
    {
        var parts = new List<string>(2);
        if (Text.Length > 0)
        {
            parts.Add($"{TextKey}={Uri.EscapeDataString(Text)}");
        }

        if (page > 1)
        {
            parts.Add($"{PageKey}={page.ToString(CultureInfo.InvariantCulture)}");
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    /// <summary>One to nine ASCII digits, at least 1; anything else is the first page.</summary>
    private static int ParsePage(string? value) =>
        value?.Trim() is { Length: > 0 and <= MaxPageDigits } digits && digits.All(char.IsAsciiDigit) && int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) is var page and > 0
            ? page
            : 1;
}

/// <summary>A page that matched a search, as the ranking sees it: its words in the title and in the summary.</summary>
public sealed record SearchCandidate(int Id, IReadOnlyList<string> TitleWords, IReadOnlyCollection<string> SummaryWords);

/// <summary>
/// Orders matched pages: the more search words begin a title word, the higher; then the same for the summary. Every
/// match already holds every word somewhere, so the rest are equals and keep a stable order: by title words, then id.
/// A search word matches when it begins a page's word, as the query does.
/// </summary>
public static class SearchRanking
{
    public static IReadOnlyList<SearchCandidate> Rank(IEnumerable<SearchCandidate> candidates, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(words);

        return [.. candidates
            .OrderByDescending(candidate => Matches(candidate.TitleWords, words))
            .ThenByDescending(candidate => Matches(candidate.SummaryWords, words))
            .ThenBy(candidate => string.Join(' ', candidate.TitleWords), StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Id)];
    }

    /// <summary>How many of the search words begin one of the page's words.</summary>
    public static int Matches(IReadOnlyCollection<string> pageWords, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(pageWords);
        ArgumentNullException.ThrowIfNull(words);

        return words.Count(word => pageWords.Any(pageWord => pageWord.StartsWith(word, StringComparison.Ordinal)));
    }
}
