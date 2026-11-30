using System.Text;

namespace UmbracoSample.Components.Search;

/// <summary>
/// The plain text of a page for site search: its title, its summary, and its body built from its own text fields and
/// its blocks (docs/components/search.md, "Indexed text"). Only fields that hold words a reader sees are read: link
/// addresses, contact details, file names, data tables and settings never are. Pure over <see cref="IBlockSource"/>,
/// so its rules are unit-tested (<c>SearchContractTests</c>).
/// </summary>
public static class PageText
{
    /// <summary>Block fields read as text, plain or rich: headings, titles, labels, intros, body text, quotes, captions.</summary>
    public static IReadOnlyList<string> BlockTextAliases { get; } = ["eyebrow", "heading", "title", "label", "summary", "intro", "text", "quote", "caption"];

    /// <summary>Block fields that hold nested items whose text is read the same way: accordion items, cards, tabs, key figures, steps, features.</summary>
    public static IReadOnlyList<string> NestedAliases { get; } = ["items", "cards", "tabs", "figures", "steps"];

    /// <summary>Page fields read into the body before its blocks.</summary>
    public static IReadOnlyList<string> PageTextAliases { get; } = ["intro", "fullBio"];

    /// <summary>Page fields tried in order for the summary.</summary>
    public static IReadOnlyList<string> SummaryAliases { get; } = ["summary", "shortBio", "metaDescription"];

    public static string? Summary(IBlockSource page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return SummaryAliases.Select(alias => Text(page, alias)).FirstOrDefault(text => text is not null);
    }

    /// <summary>The page's body text, at most <paramref name="maxLength"/> characters, its parts separated by spaces.</summary>
    public static string Body(IBlockSource page, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(page);

        var builder = new StringBuilder();
        foreach (var alias in PageTextAliases)
        {
            Append(builder, Text(page, alias), maxLength);
        }

        foreach (var block in page.Blocks(PageComponents.BlocksAlias))
        {
            Collect(block, builder, maxLength, depth: 0);
        }

        return builder.ToString();
    }

    /// <summary>The start of the body, cut at a word boundary, for a result that has no summary; null when there is no body.</summary>
    public static string? Excerpt(string body, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(body);

        var text = body.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        if (text.Length <= maxLength)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', maxLength);
        return string.Concat(text.AsSpan(0, cut > 0 ? cut : maxLength).TrimEnd(), "…");
    }

    private static void Collect(IBlockSource block, StringBuilder builder, int maxLength, int depth)
    {
        foreach (var alias in BlockTextAliases)
        {
            Append(builder, Text(block, alias), maxLength);
        }

        // Nesting is bounded by the schema; the cap guards against a cycle in hand-edited data.
        if (depth >= 3)
        {
            return;
        }

        foreach (var alias in NestedAliases)
        {
            foreach (var item in block.Blocks(alias))
            {
                Collect(item, builder, maxLength, depth + 1);
            }
        }
    }

    private static string? Text(IBlockSource source, string alias)
    {
        var text = source.Text(alias) ?? (source.Html(alias) is { } html ? ComponentMapper.PlainText(html) : null);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static void Append(StringBuilder builder, string? text, int maxLength)
    {
        if (text is null || builder.Length >= maxLength)
        {
            return;
        }

        if (builder.Length > 0)
        {
            builder.Append(' ');
        }

        builder.Append(text.Length > maxLength - builder.Length ? text[..(maxLength - builder.Length)] : text);
    }
}
