using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace UmbracoSample.Components;

/// <summary>
/// Reads one element's values: a block, or a settings node such as a site's <c>siteSettings</c>. Implemented over
/// Umbraco content at runtime and by fakes in contract tests.
/// </summary>
public interface IBlockSource
{
    /// <summary>The block's stable key. The Form block's render token names its block by this key.</summary>
    Guid Key { get; }

    string ContentTypeAlias { get; }

    string? Text(string propertyAlias);

    IHtmlContent? Html(string propertyAlias);

    LinkModel? Link(string propertyAlias);

    /// <summary>Every safe link in a link property, in the editor's order; unsafe ones are dropped.</summary>
    IReadOnlyList<LinkModel> Links(string propertyAlias);

    /// <summary>A date and time as an absolute moment, or null when empty.</summary>
    DateTimeOffset? Moment(string propertyAlias);

    ImageModel? Image(string propertyAlias);

    IReadOnlyList<IBlockSource> Blocks(string propertyAlias);
}

/// <summary>
/// Maps blocks to component models. A block whose required values are missing maps to null and is not rendered,
/// so a half-filled block never produces broken markup (TST-05 contract: empty, minimal and maximal content).
/// </summary>
public static partial class ComponentMapper
{
    public const string HeroAlias = "heroBlock";
    public const string RichTextAlias = "richTextBlock";
    public const string CardGridAlias = "cardGridBlock";
    public const string CardAlias = "cardBlock";
    public const string CtaAlias = "ctaBlock";
    public const string FormAlias = "formBlock";
    public const string PageHeaderAlias = "pageHeaderBlock";
    public const string MediaTextAlias = "mediaTextBlock";
    public const string ImageAlias = "imageBlock";
    public const string QuoteAlias = "quoteBlock";
    public const string KeyFiguresAlias = "keyFiguresBlock";
    public const string KeyFigureAlias = "keyFigureItem";
    public const string CalloutAlias = "calloutBlock";
    public const string LinkListAlias = "linkListBlock";

    public static IComponentModel? Map(IBlockSource block)
    {
        ArgumentNullException.ThrowIfNull(block);

        return block.ContentTypeAlias switch
        {
            HeroAlias => Hero(block),
            RichTextAlias => RichText(block),
            CardGridAlias => CardGrid(block),
            CtaAlias => Cta(block),
            FormAlias => Form(block),
            PageHeaderAlias => PageHeader(block),
            MediaTextAlias => MediaText(block),
            ImageAlias => Figure(block),
            QuoteAlias => Quote(block),
            KeyFiguresAlias => KeyFigures(block),
            CalloutAlias => Callout(block),
            LinkListAlias => LinkList(block),
            _ => null,
        };
    }

    private static HeroModel? Hero(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading
            ? new HeroModel(heading, Optional(block.Text("intro")), block.Image("image"), block.Link("link"))
            : null;

    private static RichTextModel? RichText(IBlockSource block) =>
        block.Html("text") is { } html && HasVisibleText(html.ToString() ?? string.Empty)
            ? new RichTextModel(html)
            : null;

    /// <summary>An emptied editor leaves markup such as <c>&lt;p&gt;&lt;/p&gt;</c>; that is not content.</summary>
    internal static bool HasVisibleText(string html) =>
        !string.IsNullOrWhiteSpace(Tags().Replace(html, string.Empty).Replace("&nbsp;", " ", StringComparison.OrdinalIgnoreCase));

    private static CardGridModel? CardGrid(IBlockSource block)
    {
        var cards = block.Blocks("cards")
            .Where(card => card.ContentTypeAlias == CardAlias)
            .Select(Card)
            .OfType<CardModel>()
            .ToList();

        return cards.Count == 0 ? null : new CardGridModel(Optional(block.Text("heading")), cards);
    }

    private static CardModel? Card(IBlockSource block) =>
        Required(block.Text("title")) is { } title
            ? new CardModel(title, Optional(block.Text("text")), block.Link("link"))
            : null;

    private static CtaModel? Cta(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading && block.Link("link") is { } link
            ? new CtaModel(heading, Optional(block.Text("text")), link)
            : null;

    private static FormModel? Form(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading
        && Required(block.Text("list")) is { } list
        && Required(block.Text("consentVersion")) is { } consentVersion
        && Required(block.Text("thankYou")) is { } thankYou
            ? new FormModel(block.Key, heading, Optional(block.Text("intro")), list, consentVersion, thankYou)
            : null;

    private static PageHeaderModel? PageHeader(IBlockSource block) =>
        Required(block.Text("intro")) is { } intro
            ? new PageHeaderModel(Optional(block.Text("eyebrow")), intro, block.Link("link"))
            : null;

    /// <summary>An image without alt text is left out and the heading and text still render, as in the hero.</summary>
    private static MediaTextModel? MediaText(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading && VisibleHtml(block, "text") is { } html
            ? new MediaTextModel(block.Image("image"), IsRight(block.Text("imagePosition")), heading, html, block.Link("link"))
            : null;

    private static bool IsRight(string? position) => string.Equals(position?.Trim(), "Right", StringComparison.OrdinalIgnoreCase);

    private static FigureModel? Figure(IBlockSource block) =>
        block.Image("image") is { } image
            ? new FigureModel(image, Optional(block.Text("caption")), Optional(block.Text("credit")))
            : null;

    private static QuoteModel? Quote(IBlockSource block) =>
        Required(block.Text("quote")) is { } quote && Required(block.Text("name")) is { } name
            ? new QuoteModel(quote, name, Optional(block.Text("role")))
            : null;

    /// <summary>The back office asks for two to six figures; here a figure missing its value or label is skipped.</summary>
    private static KeyFiguresModel? KeyFigures(IBlockSource block)
    {
        var figures = block.Blocks("figures")
            .Where(figure => figure.ContentTypeAlias == KeyFigureAlias)
            .Select(figure => Required(figure.Text("value")) is { } value && Required(figure.Text("label")) is { } label ? new KeyFigureModel(value, label) : null)
            .OfType<KeyFigureModel>()
            .ToList();

        return figures.Count == 0 ? null : new KeyFiguresModel(Optional(block.Text("heading")), figures);
    }

    private static CalloutModel? Callout(IBlockSource block) =>
        VisibleHtml(block, "text") is { } html
            ? new CalloutModel(ToneOf(block.Text("tone")), Optional(block.Text("heading")), html)
            : null;

    /// <summary>The tone comes from a fixed list in the back office; anything else, or nothing, is Info.</summary>
    public static CalloutTone ToneOf(string? tone) =>
        Enum.GetValues<CalloutTone>().FirstOrDefault(value => string.Equals(value.ToString(), tone?.Trim(), StringComparison.OrdinalIgnoreCase), CalloutTone.Info);

    private static LinkListModel? LinkList(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading && block.Links("links") is { Count: > 0 } links
            ? new LinkListModel(heading, Optional(block.Text("intro")), links)
            : null;

    private static IHtmlContent? VisibleHtml(IBlockSource block, string alias) =>
        block.Html(alias) is { } html && HasVisibleText(html.ToString() ?? string.Empty) ? html : null;

    private static string? Required(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();
}
