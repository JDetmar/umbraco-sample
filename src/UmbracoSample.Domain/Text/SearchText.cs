using System.Globalization;
using System.Text;

namespace UmbracoSample.Domain.Text;

/// <summary>
/// Turns untrusted text into search words: the one rule that the office finder, site search and the index share, so
/// that what is indexed and what is searched for always fold the same way (docs/components/search.md). A word is a
/// run of lower-case ASCII letters and digits; accents are removed and letters that do not decompose are folded first;
/// every other character, query syntax included, only separates words (ES-026). Nothing here throws on any input.
/// </summary>
public static class SearchText
{
    /// <summary>Longest word, in characters; a longer run is cut.</summary>
    public const int MaxWordLength = 40;

    /// <summary>
    /// The text as a form shows it again: control characters and unpaired surrogates removed, white space collapsed,
    /// trimmed and cut to <paramref name="maxLength"/> characters without splitting a surrogate pair.
    /// </summary>
    public static string Clean(string? text, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, maxLength));
        var space = false;
        for (var i = 0; i < text.Length && builder.Length <= maxLength; i++)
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

        if (builder.Length <= maxLength)
        {
            return builder.ToString();
        }

        var cut = char.IsHighSurrogate(builder[maxLength - 1]) ? maxLength - 1 : maxLength;
        return builder.ToString(0, cut).TrimEnd();
    }

    /// <summary>
    /// The distinct words in <paramref name="text"/>, in the order they first appear, at most <paramref name="maxWords"/>
    /// of them, each at most <see cref="MaxWordLength"/> characters. <paramref name="text"/> is cut to
    /// <paramref name="maxLength"/> characters first.
    /// </summary>
    public static IReadOnlyList<string> Words(string? text, int maxLength, int maxWords)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWords, 0);

        var clean = Clean(text, maxLength);
        if (clean.Length == 0 || maxWords == 0)
        {
            return [];
        }

        var words = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var word = new StringBuilder();
        foreach (var c in Fold(clean).Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                word.Append(char.ToLowerInvariant(c));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                Add(words, seen, word, maxWords);
            }
        }

        Add(words, seen, word, maxWords);
        return words;
    }

    /// <summary>True when <paramref name="word"/> could only have come from <see cref="Words"/>: what may reach a query.</summary>
    public static bool IsWord(string? word) =>
        word is { Length: > 0 and <= MaxWordLength } && word.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c));

    /// <summary>
    /// Letters that do not decompose into an ASCII letter and a mark, written as people type them without accents, so
    /// "Łódź" and "Lodz" are the same word.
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

    private static void Add(List<string> words, HashSet<string> seen, StringBuilder word, int maxWords)
    {
        if (word.Length > 0 && words.Count < maxWords)
        {
            var value = word.Length > MaxWordLength ? word.ToString(0, MaxWordLength) : word.ToString();
            if (seen.Add(value))
            {
                words.Add(value);
            }
        }

        word.Clear();
    }
}
