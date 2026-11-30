using System.Globalization;
using System.Text;

namespace UmbracoSample.Domain.Offices;

/// <summary>
/// The filters of an office finder, read from its query string (docs/components/office-finder.md): a region the finder
/// offers, and free text for a city or postal code. The free text is untrusted. It is cut to a length limit and broken
/// into search tokens of lower-case ASCII letters and digits only, so no character that means something to a search
/// query language (quotes, wildcards, brackets, operators, backslashes) can ever reach a query (ES-026). Parsing never
/// throws.
/// </summary>
public sealed record OfficeFinderQuery(string? Region, string Text, IReadOnlyList<string> Tokens)
{
    public const string RegionKey = "region";
    public const string TextKey = "q";

    /// <summary>Longest text kept, in characters; anything longer is cut, not rejected.</summary>
    public const int MaxTextLength = 100;

    /// <summary>Most tokens searched for; more words than this add nothing to a city or postal code.</summary>
    public const int MaxTokens = 5;

    /// <summary>Longest token, in characters.</summary>
    public const int MaxTokenLength = 40;

    public static OfficeFinderQuery Unfiltered { get; } = new(null, string.Empty, []);

    /// <summary>True when a region or any text is set: such an address is not the canonical one.</summary>
    public bool IsFiltered => Region is not null || Text.Length > 0;

    /// <summary>
    /// True when the visitor typed text that holds no letters or digits the search can use, such as <c>*</c> or a
    /// script the tokens do not cover: nothing can match it, so the finder says so rather than listing every office.
    /// </summary>
    public bool HasUnusableText => Text.Length > 0 && Tokens.Count == 0;

    /// <summary>
    /// Reads the query. <paramref name="query"/> holds the first value of each parameter; <paramref name="regions"/> are
    /// the region values the finder offers. An unknown region is ignored.
    /// </summary>
    public static OfficeFinderQuery Parse(IReadOnlyDictionary<string, string?> query, IReadOnlySet<string> regions)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(regions);

        var region = query.TryGetValue(RegionKey, out var regionValue) && regionValue?.Trim() is { Length: > 0 and <= MaxTextLength } trimmed && regions.Contains(trimmed)
            ? trimmed
            : null;
        var text = query.TryGetValue(TextKey, out var textValue) ? Clean(textValue) : string.Empty;

        return new OfficeFinderQuery(region, text, Tokenise(text));
    }

    /// <summary>
    /// The text as the form shows it again: control characters and unpaired surrogates removed, white space collapsed, trimmed and cut to
    /// <see cref="MaxTextLength"/> characters without splitting a surrogate pair.
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, MaxTextLength));
        var space = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            // A surrogate without its other half is not text; it would also break escaping and normalisation.
            if (char.IsHighSurrogate(c) && (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])))
            {
                continue;
            }

            if (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(text[i - 1])))
            {
                continue;
            }

            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c);
        }

        var clean = builder.ToString();
        if (clean.Length <= MaxTextLength)
        {
            return clean;
        }

        var cut = char.IsHighSurrogate(clean[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
        return clean[..cut].TrimEnd();
    }

    /// <summary>
    /// The search tokens in <paramref name="text"/>: accents removed, then runs of ASCII letters and digits, lower case,
    /// at most <see cref="MaxTokens"/> of them, each at most <see cref="MaxTokenLength"/> characters, without repeats.
    /// Everything else, punctuation and query syntax included, only separates tokens.
    /// </summary>
    public static IReadOnlyList<string> Tokenise(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var tokens = new List<string>();
        var token = new StringBuilder();
        foreach (var c in Fold(Clean(text)).Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                token.Append(char.ToLowerInvariant(c));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                Add(tokens, token);
            }
        }

        Add(tokens, token);
        return tokens;
    }

    /// <summary>
    /// Letters that do not decompose into an ASCII letter and a mark, written as people type them without accents, so
    /// "Łódź" and "Lodz" are the same token.
    /// </summary>
    private static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            builder.Append(c switch
            {
                'ł' => "l",
                'Ł' => "L",
                'ø' => "o",
                'Ø' => "O",
                'ß' => "ss",
                'æ' => "ae",
                'Æ' => "AE",
                'œ' => "oe",
                'Œ' => "OE",
                'đ' or 'ð' => "d",
                'Đ' or 'Ð' => "D",
                'þ' => "th",
                'Þ' => "TH",
                'ı' => "i",
                _ => c.ToString(),
            });
        }

        return builder.ToString();
    }

    /// <summary>The query string for this query: only the parameters that are set.</summary>
    public string ToQueryString()
    {
        var parts = new List<string>(2);
        if (Region is not null)
        {
            parts.Add($"{RegionKey}={Uri.EscapeDataString(Region)}");
        }

        if (Text.Length > 0)
        {
            parts.Add($"{TextKey}={Uri.EscapeDataString(Text)}");
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    private static void Add(List<string> tokens, StringBuilder token)
    {
        if (token.Length > 0 && tokens.Count < MaxTokens)
        {
            var value = token.Length > MaxTokenLength ? token.ToString(0, MaxTokenLength) : token.ToString();
            if (!tokens.Contains(value, StringComparer.Ordinal))
            {
                tokens.Add(value);
            }
        }

        token.Clear();
    }
}
