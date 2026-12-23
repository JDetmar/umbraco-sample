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

    /// <summary>The keys of the content items picked in a content picker, in order.</summary>
    IReadOnlyList<Guid> Contents(string propertyAlias);

    /// <summary>A whole number, or null when empty.</summary>
    int? Number(string propertyAlias);

    /// <summary>A true/false value; false when empty.</summary>
    bool Flag(string propertyAlias);

    /// <summary>The file media items picked in a media property, in order, as safe links with type and size.</summary>
    IReadOnlyList<FileModel> Files(string propertyAlias);

    /// <summary>A date and time as an absolute moment, or null when empty.</summary>
    DateTimeOffset? Moment(string propertyAlias);

    /// <summary>
    /// An image with alt text, requested at <paramref name="width"/> pixels wide; null without alt text. With
    /// <paramref name="srcSetWidths"/>, it also offers the browser those smaller widths (<see cref="ImageModel.SrcSetWidths"/>).
    /// </summary>
    ImageModel? Image(string propertyAlias, int width = ImageModel.DefaultWidth, IReadOnlyList<int>? srcSetWidths = null);

    /// <summary>The video picked in a media property, whether or not it can be used; null when nothing is picked.</summary>
    PickedVideo? Video(string propertyAlias);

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
    public const string FeatureListAlias = "featureListBlock";
    public const string FeatureAlias = "featureItem";
    public const string StepsAlias = "stepsBlock";
    public const string StepAlias = "stepItem";
    public const string DownloadsAlias = "downloadsBlock";
    public const string DataTableAlias = "dataTableBlock";
    public const string ContactPanelAlias = "contactPanelBlock";
    public const string ContactDirectoryAlias = "contactDirectoryBlock";
    public const string ContactGroupAlias = "contactGroup";
    public const string ContactCardAlias = "contactCard";
    public const string LogoStripAlias = "logoStripBlock";
    public const string LogoAlias = "logoItem";
    public const string AccordionAlias = "accordionBlock";
    public const string AccordionItemAlias = "accordionItem";
    public const string TabsAlias = "tabsBlock";
    public const string TabAlias = "tabItem";
    public const string InPageNavAlias = "inPageNavBlock";
    public const string ContentListAlias = "contentListBlock";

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
            FeatureListAlias => FeatureList(block),
            StepsAlias => Steps(block),
            DownloadsAlias => Downloads(block),
            DataTableAlias => DataTable(block),
            ContactPanelAlias => ContactPanel(block),
            ContactDirectoryAlias => ContactDirectory(block),
            LogoStripAlias => LogoStrip(block),
            AccordionAlias => Accordion(block),
            TabsAlias => Tabs(block),
            InPageNavAlias => new InPageNavModel(block.Key, Optional(block.Text("title")), []),
            ContentListAlias => ContentList(block),
            _ => null,
        };
    }

    private static HeroModel? Hero(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading
            ? new HeroModel(heading, Optional(block.Text("intro")), block.Image("image", ImageModel.DefaultWidth, ImageModel.CandidateWidths), block.Link("link"))
            : null;

    private static RichTextModel? RichText(IBlockSource block) =>
        VisibleHtml(block, "text") is { } html ? new RichTextModel(html) : null;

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

    /// <summary>Every field is optional, so a page header always renders; what it cannot use is in its SetAside.</summary>
    private static PageHeaderModel PageHeader(IBlockSource block) =>
        PageHeaderModel.Create(
            Optional(block.Text("eyebrow")),
            Optional(block.Text("intro")),
            block.Link("link"),
            LayoutOf(block.Text("layout")),
            block.Image("image", ImageModel.DefaultWidth, PageHeaderModel.ImageWidths),
            block.Video("backgroundVideo"),
            block.Flag("hideTitle"));

    /// <summary>The layout comes from a fixed list in the back office; anything else, or nothing, is the panel.</summary>
    public static PageHeaderLayout LayoutOf(string? layout) => layout?.Trim() switch
    {
        { } value when value.Equals("Title on image, start", StringComparison.OrdinalIgnoreCase) => PageHeaderLayout.ImageStart,
        { } value when value.Equals("Title on image, centred", StringComparison.OrdinalIgnoreCase) => PageHeaderLayout.ImageCentred,
        _ => PageHeaderLayout.Panel,
    };

    /// <summary>An image without alt text is left out and the heading and text still render, as in the hero.</summary>
    private static MediaTextModel? MediaText(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading && VisibleHtml(block, "text") is { } html
            ? new MediaTextModel(block.Image("image", ImageModel.DefaultWidth, ImageModel.CandidateWidths), IsRight(block.Text("imagePosition")), heading, html, block.Link("link"))
            : null;

    private static bool IsRight(string? position) => string.Equals(position?.Trim(), "Right", StringComparison.OrdinalIgnoreCase);

    /// <summary>The image spans the page's column, so it offers that column's smaller widths.</summary>
    private static FigureModel? Figure(IBlockSource block) =>
        block.Image("image", ImageModel.DefaultWidth, ImageModel.CandidateWidths) is { } image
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

    /// <summary>The back office asks for 2 to 12 items; here an item without a heading is skipped.</summary>
    private static FeatureListModel? FeatureList(IBlockSource block)
    {
        var items = Children(block, "items", FeatureAlias, item =>
            Required(item.Text("heading")) is { } heading ? new FeatureModel(heading, Optional(item.Text("text")), item.Link("link")) : null);

        return items.Count == 0
            ? null
            : new FeatureListModel(Optional(block.Text("heading")), Optional(block.Text("intro")), IsGrid(block.Text("layout")), items);
    }

    private static bool IsGrid(string? layout) => string.Equals(layout?.Trim(), "Grid", StringComparison.OrdinalIgnoreCase);

    private static StepsModel? Steps(IBlockSource block)
    {
        var steps = Children(block, "steps", StepAlias, step =>
            Required(step.Text("title")) is { } title ? new StepModel(title, Optional(step.Text("text"))) : null);

        return Required(block.Text("heading")) is { } heading && steps.Count > 0 ? new StepsModel(heading, steps) : null;
    }

    private static DownloadsModel? Downloads(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading && block.Files("files") is { Count: > 0 } files
            ? new DownloadsModel(heading, files)
            : null;

    private static DataTableModel? DataTable(IBlockSource block) =>
        Required(block.Text("caption")) is { } caption && TableText.Parse(block.Text("rows")) is { } table
            ? new DataTableModel(block.Key, caption, table)
            : null;

    private static ContactPanelModel? ContactPanel(IBlockSource block) =>
        Required(block.Text("heading")) is { } heading
            ? new ContactPanelModel(
                heading,
                Optional(block.Text("text")),
                ContactModel.TryCreate(block.Text("contactName"), block.Text("contactRole"), block.Text("contactEmail"), block.Text("contactPhone")),
                block.Link("link"),
                block.Contents("office") is { Count: > 0 } office ? office[0] : null)
            : null;

    private static ContactDirectoryModel? ContactDirectory(IBlockSource block)
    {
        var groups = Children(block, "groups", ContactGroupAlias, group =>
        {
            var contacts = Children(group, "contacts", ContactCardAlias, card =>
                ContactModel.TryCreate(card.Text("name"), card.Text("role"), card.Text("email"), card.Text("phone")));
            return Required(group.Text("heading")) is { } heading && contacts.Count > 0 ? new ContactGroupModel(heading, contacts) : null;
        });

        return Required(block.Text("heading")) is { } heading && groups.Count > 0 ? new ContactDirectoryModel(heading, groups) : null;
    }

    /// <summary>The back office asks for 3 to 12 logos; here a logo without alt text is skipped.</summary>
    private static LogoStripModel? LogoStrip(IBlockSource block)
    {
        var logos = Children(block, "logos", LogoAlias, logo => logo.Image("image", LogoModel.ImageWidth) is { } image ? new LogoModel(image, logo.Link("link")) : null);

        return Required(block.Text("heading")) is { } heading && logos.Count > 0 ? new LogoStripModel(heading, block.Flag("hideHeading"), logos) : null;
    }

    /// <summary>The back office asks for 1 to 20 items; here an item without a summary or visible text is skipped.</summary>
    private static AccordionModel? Accordion(IBlockSource block)
    {
        var items = Children(block, "items", AccordionItemAlias, item =>
            Required(item.Text("summary")) is { } summary && VisibleHtml(item, "text") is { } html ? new AccordionItemModel(summary, html) : null);

        return items.Count == 0
            ? null
            : new AccordionModel(block.Key, Optional(block.Text("heading")), block.Flag("faqMode"), block.Flag("singleOpen"), items);
    }

    /// <summary>The back office asks for 2 to 6 tabs; here a tab without a label or visible text is skipped.</summary>
    private static TabsModel? Tabs(IBlockSource block)
    {
        var tabs = Children(block, "tabs", TabAlias, tab =>
            Required(tab.Text("label")) is { } label && VisibleHtml(tab, "text") is { } html ? new TabModel(label, html) : null);

        return tabs.Count == 0 ? null : new TabsModel(block.Key, Optional(block.Text("heading")), tabs);
    }

    /// <summary>The editor's choices; the items come from the article index when the page renders.</summary>
    private static ContentListModel? ContentList(IBlockSource block)
    {
        if (Required(block.Text("heading")) is not { } heading)
        {
            return null;
        }

        var source = block.Text("source")?.Trim() switch
        {
            "Picked items" => ContentListSource.Picked,
            "Related to this page" => ContentListSource.Related,
            _ => ContentListSource.Latest,
        };
        // An empty number field reads as 0, so anything below 1 means "not set": picked items then show every pick (the
        // picker allows at most twelve), and the other sources show the default.
        var count = block.Number("count") is > 0 and var number
            ? Math.Min(number, ContentListModel.MaxCount)
            : source == ContentListSource.Picked ? ContentListModel.MaxCount : ContentListModel.DefaultCount;
        var topic = block.Contents("topic") is { Count: > 0 } topics ? topics[0] : (Guid?)null;

        return new ContentListModel(
            heading,
            source,
            block.Contents("items"),
            Articles.ArticleTypes.SlugOf(block.Text("articleType")),
            topic,
            !string.Equals(block.Text("layout")?.Trim(), "List", StringComparison.OrdinalIgnoreCase),
            count,
            []);
    }

    /// <summary>Formatted text as a reader sees it: tags removed, entities decoded and white space collapsed.</summary>
    public static string PlainText(IHtmlContent html)
    {
        ArgumentNullException.ThrowIfNull(html);

        // Block boundaries become spaces, so paragraphs and list items do not run together; inline tags such as
        // <strong> leave no space, so punctuation after them stays attached.
        var text = System.Net.WebUtility.HtmlDecode(Tags().Replace(BlockBoundaries().Replace(html.ToString() ?? string.Empty, " "), string.Empty));
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The nested blocks of one type, mapped, without the ones that map to null.</summary>
    private static List<T> Children<T>(IBlockSource block, string alias, string childAlias, Func<IBlockSource, T?> map)
        where T : class =>
        [.. block.Blocks(alias).Where(child => child.ContentTypeAlias == childAlias).Select(map).OfType<T>()];

    /// <summary>
    /// A rich text field's markup as the page renders it, without the empty paragraphs at either end, or null when it has
    /// no visible text. Every rich text field goes through here, so they all follow one rule.
    /// </summary>
    internal static IHtmlContent? VisibleHtml(IBlockSource block, string alias) =>
        block.Html(alias) is { } html && HasVisibleText(html.ToString() ?? string.Empty) ? WithoutEdgeParagraphs(html) : null;

    /// <summary>
    /// The editor keeps an empty paragraph after a list or quote that ends the text, so the editor can type below it, and
    /// saves it. Empty paragraphs at either end of the text are not content, so they are taken out; one between two
    /// paragraphs is the editor's and stays.
    /// </summary>
    private static IHtmlContent WithoutEdgeParagraphs(IHtmlContent html)
    {
        var markup = html.ToString() ?? string.Empty;
        var trimmed = EdgeParagraphs().Replace(markup, string.Empty);
        return trimmed.Length == markup.Length ? html : new HtmlString(trimmed);
    }

    /// <summary>
    /// Empty paragraphs (white space, <c>&amp;nbsp;</c> or line breaks only) at the start or the end of the markup.
    /// <see cref="RegexOptions.NonBacktracking"/> keeps the match linear in the length of the markup: with the
    /// backtracking engine a long run of white space makes the leading <c>\s*</c> retry from every position (ES-047).
    /// </summary>
    [GeneratedRegex(@"^(?:\s*<p>(?:\s|&nbsp;|<br\s*/?>)*</p>)+\s*|\s*(?:<p>(?:\s|&nbsp;|<br\s*/?>)*</p>\s*)+$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex EdgeParagraphs();

    private static string? Required(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"<\s*(/\s*)?(p|div|li|ul|ol|h[1-6]|blockquote|br|tr|td|th|table)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBoundaries();
}
