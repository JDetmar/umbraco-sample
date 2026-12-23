using Microsoft.AspNetCore.Html;
using UmbracoSample.Domain.Media;

namespace UmbracoSample.Components;

/// <summary>A component ready to render. Views receive these, never Umbraco content (ADR 0001: no Models Builder).</summary>
public interface IComponentModel
{
    /// <summary>The partial view under Views/Partials/Components that renders this model.</summary>
    string ViewName { get; }
}

/// <summary>
/// A component whose visible <c>h2</c> heading can be a target of the in-page navigation (docs/components/in-page-navigation.md).
/// </summary>
public interface IHeadedComponent
{
    /// <summary>The heading text when the component renders one as a visible <c>h2</c>; otherwise null.</summary>
    string? NavHeading { get; }
}

/// <summary>Opening banner. Docs: docs/components/hero.md.</summary>
public sealed record HeroModel(string Heading, string? Intro, ImageModel? Image, LinkModel? Link) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "Hero";
}

/// <summary>Formatted editor text. Docs: docs/components/rich-text.md.</summary>
public sealed record RichTextModel(IHtmlContent Html) : IComponentModel
{
    public string ViewName => "RichText";
}

/// <summary>A grid of cards. Docs: docs/components/card-grid.md.</summary>
public sealed record CardGridModel(string? Heading, IReadOnlyList<CardModel> Cards) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "CardGrid";

    /// <summary>
    /// Card titles sit one level below the grid heading, or at level 2 when the grid has none,
    /// so the page outline never skips a level (CMP-04, ES-035).
    /// </summary>
    public int CardHeadingLevel => Heading is null ? 2 : 3;
}

/// <summary>One card in a <see cref="CardGridModel"/>.</summary>
public sealed record CardModel(string Title, string? Text, LinkModel? Link);

/// <summary>Short prompt with one link. Docs: docs/components/call-to-action.md.</summary>
public sealed record CtaModel(string Heading, string? Text, LinkModel Link) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "CallToAction";
}

/// <summary>
/// A lead form (threat model 0001). Holds only what the editor chose: the list and consent version are keys that the
/// site resolves through configuration, never values the page or the visitor supplies. Docs: docs/components/form.md.
/// </summary>
public sealed record FormModel(Guid BlockKey, string Heading, string? Intro, string ListKey, string ConsentVersion, string ThankYou) : IComponentModel
{
    public string ViewName => "Form";
}

/// <summary>How a page header is laid out: the panel, or the title on an image at the start or centred.</summary>
public enum PageHeaderLayout
{
    Panel,
    ImageStart,
    ImageCentred,
}

/// <summary>What a page header set aside of the editor's choices because it could not use them, for the caller to log.</summary>
[Flags]
public enum PageHeaderSetAside
{
    None = 0,

    /// <summary>A title-on-image layout without a usable image: rendered as the panel.</summary>
    Layout = 1,

    /// <summary>An image on the panel, which shows none.</summary>
    Image = 2,

    /// <summary>A hidden title without a title-on-image layout and a usable image: the title shows.</summary>
    HideTitle = 4,

    /// <summary>A background video that cannot be used, or that has no image to play over: the header shows without it.</summary>
    Video = 8,
}

/// <summary>
/// The media item picked in a video field, with the facts the back office stored when its file was uploaded. The URL is
/// null when the item is deleted, in the recycle bin or without a file. Rendering never opens the file (ADR 0039).
/// </summary>
public sealed record PickedVideo(string? Url, string? Extension, long? Bytes)
{
    /// <summary>
    /// The URL to play, or null when the site cannot use the video. The upload check already holds every file to the
    /// limits; this catches an item that was stored before the check, imported around it, or emptied since.
    /// </summary>
    public string? UsableUrl =>
        !string.IsNullOrWhiteSpace(Url)
        && string.Equals(Extension, "mp4", StringComparison.OrdinalIgnoreCase)
        && Bytes is > 0 and <= VideoLimits.MaxBytes
            ? Url
            : null;
}

/// <summary>
/// A banner around the page title: an optional label above it, an introduction and a link, as the panel or with the
/// title on an image. It renders the page's one <c>h1</c>, and only as the page's first block (<see cref="PageBody"/>).
/// The constructor gives the panel; <see cref="Create"/> resolves the editor's layout, image and hidden title, so a
/// title-on-image layout always has its image and a hidden title is always on one. Docs: docs/components/page-header.md.
/// </summary>
public sealed record PageHeaderModel(string? Eyebrow, string? Intro, LinkModel? Link) : IComponentModel
{
    /// <summary>The widths the image is offered at; the largest is <see cref="ImageModel.DefaultWidth"/>.</summary>
    public static readonly IReadOnlyList<int> ImageWidths = [400, 800, 1200, ImageModel.DefaultWidth];

    /// <summary>
    /// The image's rendered width, for its <c>sizes</c>: the page column (<c>measure.page</c>, 76rem, less its 1rem
    /// padding each side, frontend/src/base.css). Tokens cannot reach an attribute, so a change there changes this.
    /// </summary>
    public const string ImageSizes = "(min-width: 76rem) 74rem, calc(100vw - 2rem)";

    public PageHeaderLayout Layout { get; private init; }

    /// <summary>The image the text sits on; set exactly when <see cref="Layout"/> is a title-on-image layout.</summary>
    public ImageModel? Image { get; private init; }

    /// <summary>The URL of the video that plays over the image; only ever on a title-on-image layout, so it always has an image.</summary>
    public string? Video { get; private init; }

    /// <summary>Whether the title is visually hidden; only ever on a title-on-image layout.</summary>
    public bool HideTitle { get; private init; }

    /// <summary>The editor's choices this header could not use (docs/components/page-header.md, "Fallbacks and warnings").</summary>
    public PageHeaderSetAside SetAside { get; private init; }

    public string ViewName => "PageHeader";

    /// <summary>
    /// The header the editor asked for, as far as it can be drawn: a title-on-image layout without a usable image is the
    /// panel, the panel shows no image, and a hidden title or a background video needs a title-on-image layout. Each
    /// choice set aside is in <see cref="SetAside"/>.
    /// </summary>
    public static PageHeaderModel Create(string? eyebrow, string? intro, LinkModel? link, PageHeaderLayout layout, ImageModel? image, PickedVideo? video, bool hideTitle)
    {
        var setAside = PageHeaderSetAside.None;
        if (layout != PageHeaderLayout.Panel && image is null)
        {
            layout = PageHeaderLayout.Panel;
            setAside |= PageHeaderSetAside.Layout;
        }
        else if (layout == PageHeaderLayout.Panel && image is not null)
        {
            image = null;
            setAside |= PageHeaderSetAside.Image;
        }

        if (hideTitle && layout == PageHeaderLayout.Panel)
        {
            hideTitle = false;
            setAside |= PageHeaderSetAside.HideTitle;
        }

        var videoUrl = layout == PageHeaderLayout.Panel ? null : video?.UsableUrl;
        if (video is not null && videoUrl is null)
        {
            setAside |= PageHeaderSetAside.Video;
        }

        return new PageHeaderModel(eyebrow, intro, link) { Layout = layout, Image = image, Video = videoUrl, HideTitle = hideTitle, SetAside = setAside };
    }
}

/// <summary>An image beside a heading and formatted text. Docs: docs/components/media-and-text.md.</summary>
public sealed record MediaTextModel(ImageModel? Image, bool ImageOnRight, string Heading, IHtmlContent Html, LinkModel? Link) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "MediaText";
}

/// <summary>One image as a figure, with an optional caption and credit. Docs: docs/components/image.md.</summary>
public sealed record FigureModel(ImageModel Image, string? Caption, string? Credit) : IComponentModel
{
    public string ViewName => "Image";
}

/// <summary>A quotation and who said it. Docs: docs/components/quote.md.</summary>
public sealed record QuoteModel(string Quote, string Name, string? Role) : IComponentModel
{
    public string ViewName => "Quote";

    /// <summary>Each line the editor wrote is a paragraph of the quotation; empty lines only separate them.</summary>
    public IReadOnlyList<string> Paragraphs =>
        [.. Quote.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}

/// <summary>A few figures, each with a label. Docs: docs/components/key-figures.md.</summary>
public sealed record KeyFiguresModel(string? Heading, IReadOnlyList<KeyFigureModel> Figures) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "KeyFigures";
}

/// <summary>One figure in a <see cref="KeyFiguresModel"/>.</summary>
public sealed record KeyFigureModel(string Value, string Label);

/// <summary>How a callout is labelled and styled. The label is written out, so the tone never rests on colour alone.</summary>
public enum CalloutTone
{
    Info,
    Note,
    Warning,
}

/// <summary>A short, highlighted note. Docs: docs/components/callout.md.</summary>
public sealed record CalloutModel(CalloutTone Tone, string? Heading, IHtmlContent Html) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "Callout";
}

/// <summary>A heading over a list of links. Docs: docs/components/link-list.md.</summary>
public sealed record LinkListModel(string Heading, string? Intro, IReadOnlyList<LinkModel> Links) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "LinkList";
}

/// <summary>Items with a heading, short text and a link, stacked or in a grid. Docs: docs/components/feature-list.md.</summary>
public sealed record FeatureListModel(string? Heading, string? Intro, bool Grid, IReadOnlyList<FeatureModel> Items) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "FeatureList";

    /// <summary>Item headings sit one level below the list heading, or at level 2 when the list has none.</summary>
    public int ItemHeadingLevel => Heading is null ? 2 : 3;
}

/// <summary>One item in a <see cref="FeatureListModel"/>.</summary>
public sealed record FeatureModel(string Heading, string? Text, LinkModel? Link);

/// <summary>Numbered steps. Docs: docs/components/steps.md.</summary>
public sealed record StepsModel(string Heading, IReadOnlyList<StepModel> Steps) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "Steps";
}

/// <summary>One step in a <see cref="StepsModel"/>.</summary>
public sealed record StepModel(string Title, string? Text);

/// <summary>Files to download. Docs: docs/components/downloads.md.</summary>
public sealed record DownloadsModel(string Heading, IReadOnlyList<FileModel> Files) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "Downloads";
}

/// <summary>A file media item: a safe link to it, named after the media item, with its type and size when known.</summary>
public sealed record FileModel(LinkModel Link, string? Extension, long? Bytes)
{
    /// <summary>The file type as people name it, such as PDF; null when unknown.</summary>
    public string? Type => string.IsNullOrWhiteSpace(Extension) ? null : Extension.Trim().TrimStart('.').ToUpperInvariant();

    /// <summary>The size as people read it, such as 1.5 MB; null when unknown.</summary>
    public string? Size => Bytes is { } bytes and >= 0 ? FileSize.Format(bytes) : null;
}

/// <summary>A plain-text table. Docs: docs/components/data-table.md.</summary>
public sealed record DataTableModel(Guid BlockKey, string Caption, TableText Table) : IComponentModel
{
    public string ViewName => "DataTable";
}

/// <summary>A heading, short text, an optional named contact and an optional link. Docs: docs/components/contact-panel.md.</summary>
public sealed record ContactPanelModel(string Heading, string? Text, ContactModel? Contact, LinkModel? Link, Guid? OfficeKey = null, Offices.OfficeModel? Office = null) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "ContactPanel";
}

/// <summary>Groups of contacts. Docs: docs/components/contact-directory.md.</summary>
public sealed record ContactDirectoryModel(string Heading, IReadOnlyList<ContactGroupModel> Groups) : IComponentModel, IHeadedComponent
{
    string? IHeadedComponent.NavHeading => Heading;

    public string ViewName => "ContactDirectory";
}

/// <summary>One named group in a <see cref="ContactDirectoryModel"/>.</summary>
public sealed record ContactGroupModel(string Heading, IReadOnlyList<ContactModel> Contacts);

/// <summary>
/// A person to contact. Email and phone are links (mailto:, tel:) only when they are usable. <see cref="Url"/> is the
/// person's own page, when they have one, and the name links to it.
/// </summary>
public sealed partial record ContactModel(string Name, string? Role, LinkModel? Email, LinkModel? Phone, string? Url = null)
{
    /// <summary>Returns null without a name. An email or phone number that cannot be a working link is left out.</summary>
    public static ContactModel? TryCreate(string? name, string? role, string? email, string? phone) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : new ContactModel(name.Trim(), string.IsNullOrWhiteSpace(role) ? null : role.Trim(), EmailLink(email), PhoneLink(phone));

    /// <summary>
    /// A plain address only: letters, digits and <c>. _ + -</c> before the @, and a dotted domain after it. Anything
    /// that could add to the mailto: link, such as <c>?subject=</c>, <c>&amp;</c>, <c>,</c> or <c>%40</c>, is not an
    /// address, so the field is left out. The link text is the address as written.
    /// </summary>
    public static LinkModel? EmailLink(string? email)
    {
        var address = email?.Trim();
        return address is not null && EmailAddress().IsMatch(address)
            ? LinkModel.TryCreate(address, $"mailto:{address}", target: null)
            : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z0-9._+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+$")]
    private static partial System.Text.RegularExpressions.Regex EmailAddress();

    /// <summary>
    /// The number as written is the link text; the link keeps only a leading + and the digits, so spaces, dots, dashes
    /// and brackets never break it. Needs at least three digits and nothing else, apart from one trailing extension:
    /// <c>ext.</c>, <c>ext</c>, <c>extension</c>, <c>x</c> or <c>#</c> in any case, then 1 to 7 digits, with spaces
    /// around the marker and at most one comma before it. The extension is linked as <c>tel:{number};ext={digits}</c>
    /// (RFC 3966), built only from those digits, so no character of the input can add another parameter.
    /// </summary>
    public static LinkModel? PhoneLink(string? phone)
    {
        var written = phone?.Trim();
        if (string.IsNullOrEmpty(written))
        {
            return null;
        }

        var url = Extension(written) is ({ } number, { } extension)
            ? Dialled(number) is { } dialled ? $"tel:{dialled};ext={extension}" : null
            : Dialled(written) is { } whole ? $"tel:{whole}" : null;
        return url is null ? null : LinkModel.TryCreate(written, url, target: null);
    }

    private const int MaxExtensionDigits = 7;

    /// <summary>Longest first, so <c>ext.</c> is read before <c>ext</c>.</summary>
    private static readonly string[] ExtensionMarkers = ["extension", "ext.", "ext", "x", "#"];

    /// <summary>
    /// Reads a trailing extension from the end: 1 to 7 ASCII digits, spaces, a marker, spaces and at most one comma.
    /// Returns what is before it and its digits, or nulls when the number does not end in one.
    /// </summary>
    private static (string? Number, string? Extension) Extension(string written)
    {
        var end = written.Length;
        var start = end;
        while (start > 0 && char.IsAsciiDigit(written[start - 1]))
        {
            start--;
        }

        if (end - start is < 1 or > MaxExtensionDigits)
        {
            return (null, null);
        }

        var at = SkipWhitespaceBack(written, start);
        var marker = Array.Find(ExtensionMarkers, m => m.Length <= at && System.Text.Ascii.EqualsIgnoreCase(written.AsSpan(at - m.Length, m.Length), m));
        if (marker is null)
        {
            return (null, null);
        }

        at = SkipWhitespaceBack(written, at - marker.Length);
        if (at > 0 && written[at - 1] == ',')
        {
            at--;
        }

        return (written[..at], written[start..end]);
    }

    private static int SkipWhitespaceBack(string text, int at)
    {
        while (at > 0 && char.IsWhiteSpace(text[at - 1]))
        {
            at--;
        }

        return at;
    }

    /// <summary>
    /// The number to dial: a leading + and the digits, with spaces, dots, dashes and brackets dropped. Needs at least
    /// three digits and nothing else, or returns null.
    /// </summary>
    private static string? Dialled(string written)
    {
        var dialled = new string([.. written.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '(' or ')'))]);
        var digits = dialled.StartsWith('+') ? dialled[1..] : dialled;
        return digits.Length >= 3 && digits.All(char.IsAsciiDigit) ? dialled : null;
    }
}

/// <summary>Logos under a heading, which may be hidden on screen. Docs: docs/components/logo-strip.md.</summary>
public sealed record LogoStripModel(string Heading, bool HideHeading, IReadOnlyList<LogoModel> Logos) : IComponentModel, IHeadedComponent
{
    /// <summary>A heading hidden on screen is no place to jump to.</summary>
    string? IHeadedComponent.NavHeading => HideHeading ? null : Heading;

    public string ViewName => "LogoStrip";
}

/// <summary>One logo; its alt text names it, and is the link's text when it links.</summary>
public sealed record LogoModel(ImageModel Image, LinkModel? Link)
{
    /// <summary>Logos show at most 10rem wide; twice that covers high-density screens without fetching a full-size image.</summary>
    public const int ImageWidth = 320;
}

/// <summary>
/// Items that open and close on native <c>details</c> and <c>summary</c>. Docs: docs/components/accordion.md.
/// </summary>
public sealed record AccordionModel(Guid BlockKey, string? Heading, bool Faq, bool SingleOpen, IReadOnlyList<AccordionItemModel> Items) : IComponentModel, IHeadedComponent
{
    public string ViewName => "Accordion";

    string? IHeadedComponent.NavHeading => Heading;

    /// <summary>Item summaries sit one level below the accordion heading, or at level 2 when it has none.</summary>
    public int ItemHeadingLevel => Heading is null ? 2 : 3;

    /// <summary>The shared <c>details name</c> that lets the browser keep one item open at a time; null when several may be open.</summary>
    public string? GroupName => SingleOpen ? $"a-{BlockKey:N}" : null;
}

/// <summary>One item in an <see cref="AccordionModel"/>.</summary>
public sealed record AccordionItemModel(string Summary, IHtmlContent Html)
{
    /// <summary>The text as a reader sees it, for structured data: tags removed, entities decoded, spaces collapsed.</summary>
    public string PlainText => ComponentMapper.PlainText(Html);
}

/// <summary>Panels of text, one shown at a time. Docs: docs/components/tabs.md.</summary>
public sealed record TabsModel(Guid BlockKey, string? Heading, IReadOnlyList<TabModel> Tabs) : IComponentModel, IHeadedComponent
{
    public string ViewName => "Tabs";

    string? IHeadedComponent.NavHeading => Heading;

    /// <summary>Panel headings sit one level below the tabs heading, or at level 2 when it has none.</summary>
    public int PanelHeadingLevel => Heading is null ? 2 : 3;

    /// <summary>One tab is not a choice: it renders as a plain headed section, with no tab list for the module to enhance.</summary>
    public bool HasTabList => Tabs.Count > 1;

    /// <summary>A panel's id, stable while the block exists, so a link to <c>#id</c> opens that tab.</summary>
    public string PanelId(int index) => $"tab-{BlockKey.ToString("N")[..8]}-{index + 1}";
}

/// <summary>One tab in a <see cref="TabsModel"/>.</summary>
public sealed record TabModel(string Label, IHtmlContent Html);

/// <summary>
/// Links to the headings of the other blocks on the page. The mapping only reads its title; the links are filled in by
/// <see cref="PageBody.Arrange"/>, which sees the whole page. Docs: docs/components/in-page-navigation.md.
/// </summary>
public sealed record InPageNavModel(Guid BlockKey, string? Title, IReadOnlyList<InPageLink> Links) : IComponentModel
{
    public string ViewName => "InPageNav";
}

/// <summary>One jump link: the heading's text and the id of the heading it goes to.</summary>
public sealed record InPageLink(string Text, string TargetId);

/// <summary>Where a content list's items come from.</summary>
public enum ContentListSource
{
    Latest,
    Picked,
    Related,
}

/// <summary>
/// Article cards or a list: picked items, the latest articles, or articles related to the page by topic. The mapping
/// reads the editor's choices; the items are filled in by <c>PageComponents</c> from the article index, and an empty
/// list is not rendered. Docs: docs/components/content-list.md.
/// </summary>
public sealed record ContentListModel(
    string Heading,
    ContentListSource Source,
    IReadOnlyList<Guid> PickedKeys,
    string? TypeSlug,
    Guid? Topic,
    bool Cards,
    int Count,
    IReadOnlyList<Articles.ArticleSummary> Items) : IComponentModel, IHeadedComponent
{
    public const int DefaultCount = 3;
    public const int MaxCount = 12;

    public string ViewName => "ContentList";

    string? IHeadedComponent.NavHeading => Heading;
}

/// <summary>The page header with the page title it holds, for its view.</summary>
public sealed record PageHeaderView(string Title, PageHeaderModel Header);

/// <summary>
/// A content photograph as the shared picture markup renders it (<c>Views/Partials/Picture.cshtml</c>): the image, the
/// <c>img</c>'s class, the <c>sizes</c> that match its stylesheet when it has a <c>srcset</c>, and whether it loads
/// lazily (not at the top of the page, where it is usually the largest paint). Logos are not photographs and keep a plain
/// <c>img</c>.
/// </summary>
public sealed record PictureView(ImageModel Image, string Class, string? Sizes = null, bool Lazy = true);

/// <summary>
/// A page's components arranged for rendering: the page header, when the editor's first block is one, the rest of the
/// body, and the ids of the headings an in-page navigation links to.
/// </summary>
public sealed record PageBody(PageHeaderModel? Header, IReadOnlyList<IComponentModel> Components, IReadOnlyDictionary<IComponentModel, string> Anchors)
{
    /// <summary>The fewest headings an in-page navigation needs; with fewer it is left out.</summary>
    public const int MinimumNavTargets = 2;

    public PageBody(PageHeaderModel? header, IReadOnlyList<IComponentModel> components)
        : this(header, components, new Dictionary<IComponentModel, string>(ReferenceEqualityComparer.Instance))
    {
    }

    /// <summary>The id of this component's heading when the page's in-page navigation links to it; otherwise null.</summary>
    public string? AnchorFor(IComponentModel component) => Anchors.GetValueOrDefault(component);

    /// <summary>
    /// Arranges the blocks in the editor's order, as mapped: null for a block that does not render. A page header is
    /// taken out only when it is the very first block, so a header never moves up because a block before it did not
    /// render. A page header anywhere else is left out, because the title it carries must come first and only once;
    /// <paramref name="misplaced"/> counts them so the caller can log it. When the page has an in-page navigation, every
    /// other component with a visible heading gets an id and the navigation links to them in page order; with fewer
    /// than <see cref="MinimumNavTargets"/> the navigation is left out.
    /// </summary>
    public static PageBody Arrange(IReadOnlyList<IComponentModel?> blocks, out int misplaced)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var header = blocks.Count > 0 ? blocks[0] as PageHeaderModel : null;
        var rest = blocks.Skip(header is null ? 0 : 1).OfType<IComponentModel>().ToList();
        misplaced = rest.Count(component => component is PageHeaderModel);
        var components = rest.Where(component => component is not PageHeaderModel).ToList();

        var anchors = new Dictionary<IComponentModel, string>(ReferenceEqualityComparer.Instance);
        if (!components.Any(component => component is InPageNavModel))
        {
            return new PageBody(header, components, anchors);
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        var links = new List<InPageLink>();
        var headed = components.SelectMany<IComponentModel, (IComponentModel Component, string Heading)>(
            component => component is IHeadedComponent { NavHeading: { } heading } ? [(component, heading)] : []);
        foreach (var (component, heading) in headed)
        {
            var id = Anchor.Unique(Anchor.Slug(heading), used);
            anchors[component] = id;
            links.Add(new InPageLink(heading, id));
        }

        components = links.Count < MinimumNavTargets
            ? [.. components.Where(component => component is not InPageNavModel)]
            : [.. components.Select(component => component is InPageNavModel nav ? nav with { Links = links } : component)];
        if (links.Count < MinimumNavTargets)
        {
            anchors.Clear();
        }

        return new PageBody(header, components, anchors);
    }
}

/// <summary>Heading ids for in-page links: readable, prefixed so they never clash with the layout's own ids.</summary>
public static class Anchor
{
    public const string Prefix = "section-";

    /// <summary>Lower-case ASCII letters and digits joined by single hyphens, after the prefix.</summary>
    public static string Slug(string heading) => Prefix + Words(heading);

    /// <summary>Lower-case ASCII letters and digits joined by single hyphens; "heading" when nothing is left.</summary>
    public static string Words(string heading)
    {
        ArgumentNullException.ThrowIfNull(heading);

        var slug = new System.Text.StringBuilder();
        foreach (var c in heading.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(char.ToLowerInvariant(c));
            }
            else if (char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var text = slug.ToString().Trim('-');
        return text.Length == 0 ? "heading" : text;
    }

    /// <summary>The id, or the id with -2, -3 and so on when an earlier heading on the page already has it.</summary>
    public static string Unique(string id, ISet<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);

        var candidate = id;
        for (var n = 2; !used.Add(candidate); n++)
        {
            candidate = $"{id}-{n}";
        }

        return candidate;
    }
}

/// <summary>A link that is safe to render.</summary>
public sealed record LinkModel(string Text, string Url, bool OpensInNewTab)
{
    private static readonly string[] AllowedSchemes = [Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeMailto, "tel"];

    // Relative URLs are resolved against this host; if the result leaves it, the URL was not really site-relative.
    private static readonly Uri SentinelBase = new("https://site.invalid/");

    /// <summary>
    /// Returns null when there is no usable URL. Only http, https, mailto and tel URLs and site-relative paths are allowed,
    /// so a pasted <c>javascript:</c> or <c>data:</c> URL never reaches a page (ES-026).
    /// </summary>
    public static LinkModel? TryCreate(string? text, string? url, string? target)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        url = url.Trim();

        // Browsers drop tabs and newlines and read "\" as "/", which turns "/\evil.example" into "//evil.example".
        // No legitimate link needs them, so any such URL is rejected outright.
        if (url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\'))
        {
            return null;
        }

        if (!IsSiteRelative(url) && !IsAllowedAbsolute(url))
        {
            return null;
        }

        var label = string.IsNullOrWhiteSpace(text) ? url : text.Trim();
        return new LinkModel(label, url, string.Equals(target, "_blank", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSiteRelative(string url) =>
        (url.StartsWith('/') || url.StartsWith('#') || url.StartsWith('?'))
        && Uri.TryCreate(SentinelBase, url, out var resolved)
        && resolved.Host == SentinelBase.Host;

    private static bool IsAllowedAbsolute(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var absolute)
        && AllowedSchemes.Contains(absolute.Scheme, StringComparer.OrdinalIgnoreCase)
        && (absolute.Scheme is "mailto" or "tel" || !string.IsNullOrEmpty(absolute.Host))
        && !url.StartsWith('/');
}

/// <summary>
/// An image with the alt text that makes it accessible, and its pixel size when the media item records one. The size
/// goes on the <c>img</c> element as <c>width</c> and <c>height</c>, so the browser reserves the image's space before it
/// loads and nothing below it moves (layout stability, Lighthouse CLS budget).
/// </summary>
/// <param name="SrcSet">A <c>srcset</c> of the same image at other widths, when the component offers one.</param>
/// <param name="WebpSrcSet">
/// The same image as WebP, when its file is a JPEG: the same widths as <paramref name="SrcSet"/>, or the <c>src</c> alone
/// when there is no <c>srcset</c>. The shared picture markup (<c>Views/Partials/Picture.cshtml</c>) puts it on a
/// <c>source</c> in front of the <c>img</c>, which stays the fallback.
/// </param>
public sealed record ImageModel(string Url, string Alt, int? Width = null, int? Height = null, string? SrcSet = null, string? WebpSrcSet = null)
{
    /// <summary>
    /// The crop URL options that ask the image pipeline for WebP; ImageSharp, which Umbraco ships, encodes it.
    /// <c>autoorient</c> turns the pixels as the file's EXIF orientation says: browsers apply that tag to a JPEG but not
    /// to a WebP, so without it a photograph from a phone could show on its side.
    /// </summary>
    public const string WebpOptions = "format=webp&autoorient=true";

    /// <summary>
    /// File types served as WebP as well: JPEG, the format of photographs. The image pipeline encodes WebP lossily, so a
    /// PNG, usually a drawing, logo or screenshot, keeps its own lossless format, as do SVG, GIF and anything else; a flat
    /// drawing is often smaller as PNG anyway (docs/components/image.md, "WebP").
    /// </summary>
    public static bool OffersWebp(string? url) =>
        Path.GetExtension((url ?? string.Empty).Split('?', '#')[0]).ToLowerInvariant() is ".jpg" or ".jpeg";

    /// <summary>Content images are requested at this width; ImageSharp resizes and caches them.</summary>
    public const int DefaultWidth = 1600;

    /// <summary>
    /// The smaller widths every content image offers below the one it is requested at: a phone needs 400 or 800, and a
    /// common desktop screen, whose column is at most 74rem (1184 px), needs 1200 rather than the full 1600, which is
    /// for screens of two pixels per CSS pixel. Cards (800) and portraits (480) keep the ones below their own request.
    /// Each view gives the <c>sizes</c> that matches its stylesheet, such as <see cref="ColumnSizes"/>.
    /// </summary>
    public static readonly IReadOnlyList<int> CandidateWidths = [400, 800, 1200];

    /// <summary>
    /// The <c>sizes</c> of an image drawn across the page's column (<c>image.css</c>): at most 74rem (76rem less its
    /// padding), otherwise the viewport's width, which errs a little wide so the browser never picks a file that is too
    /// small.
    /// </summary>
    public const string ColumnSizes = "(min-width: 76rem) 74rem, 100vw";

    /// <summary>
    /// The <c>sizes</c> of the hero's and media and text's image (<c>hero.css</c>, <c>media-text.css</c>): half the
    /// column from 48rem, at most 37rem, and the viewport's width below 48rem, where it stacks. Errs wide: a desktop
    /// column draws it at 544 or 576 px.
    /// </summary>
    public const string HalfColumnSizes = "(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw";

    /// <summary>
    /// The <c>sizes</c> of an article or page card's image (<c>articles.css</c>, <c>offerings.css</c>): one card in a
    /// grid of 18rem-minimum columns, three of them at most 24rem in the full column, two from 42rem (a 608 px grid
    /// with the page's padding and a classic scrollbar), one below. Errs wide: three columns draw it at 309 px.
    /// </summary>
    public const string CardSizes = "(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw";

    /// <summary>
    /// The <c>sizes</c> of a person card's photo (<c>people-offices.css</c>): one card in a grid of 14rem-minimum
    /// columns, four of them at most 18rem in the full column, two from 34rem (a 480 px grid with the page's padding
    /// and a classic scrollbar), one below. Errs wide: four columns draw it at 272 px.
    /// </summary>
    public const string PersonCardSizes = "(min-width: 76rem) 18rem, (min-width: 34rem) 50vw, 100vw";

    /// <summary>
    /// The <c>sizes</c> of an article page's image (<c>articles.css</c>): at most the text measure, 68ch, which the
    /// body text draws at 729 px; 50rem errs wide.
    /// </summary>
    public const string ArticleSizes = "(min-width: 50rem) 50rem, 100vw";

    /// <summary>The <c>sizes</c> of a person page's photo (<c>people-offices.css</c>, <c>.c-person__photo</c>).</summary>
    public const string PortraitSizes = "12rem";

    /// <summary>
    /// The width an image requested at <paramref name="requestedWidth"/> is served at when its file is
    /// <paramref name="nativeWidth"/> pixels wide: the smaller of the two, so the image pipeline never enlarges a file,
    /// or the requested width when the file's width is unknown or not positive.
    /// </summary>
    public static int ServedWidth(int requestedWidth, int? nativeWidth) =>
        nativeWidth is > 0 ? Math.Min(requestedWidth, nativeWidth.Value) : requestedWidth;

    /// <summary>
    /// The size an image of <paramref name="width"/> by <paramref name="height"/> pixels is served at when requested at
    /// <paramref name="requestedWidth"/>: the crop URL asks ImageSharp for <see cref="ServedWidth"/>, the requested
    /// width or the file's own when that is narrower, so it is that width and the height that keeps the aspect ratio. Only the ratio matters for layout, because stylesheets size images with
    /// <c>height: auto</c> or a set height. Null when the size is unknown or not positive.
    /// </summary>
    public static (int Width, int Height)? ServedSize(int? width, int? height, int requestedWidth)
    {
        if (width is not > 0 || height is not > 0 || requestedWidth <= 0)
        {
            return null;
        }

        var served = ServedWidth(requestedWidth, width);
        var scaled = (int)Math.Round(height.Value * (double)served / width.Value, MidpointRounding.AwayFromZero);
        return (served, Math.Max(1, scaled));
    }

    /// <summary>
    /// Returns null when the image has no alt text: an image without a text alternative is not rendered (CMP-01, ES-035).
    /// Decorative images belong in CSS, not in content.
    /// </summary>
    public static ImageModel? TryCreate(string? url, string? alt, (int Width, int Height)? size = null, string? srcSet = null, string? webpSrcSet = null) =>
        string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(alt)
            ? null
            : new ImageModel(url, alt.Trim(), size?.Width, size?.Height, string.IsNullOrWhiteSpace(srcSet) ? null : srcSet, webpSrcSet);

    /// <summary>
    /// The widths to offer in a <c>srcset</c> for an image requested at <paramref name="requestedWidth"/> whose file is
    /// <paramref name="nativeWidth"/> pixels wide (null when unknown): every one of <paramref name="widths"/> below both,
    /// in order, then the smaller of the two. The file's own width ends the list when it is the smaller, so no screen is
    /// sent a copy enlarged beyond it. Empty when that leaves one width, because a <c>srcset</c> of one candidate offers
    /// nothing the <c>src</c> does not.
    /// </summary>
    public static IReadOnlyList<int> SrcSetWidths(IReadOnlyList<int>? widths, int requestedWidth, int? nativeWidth)
    {
        if (widths is null || requestedWidth <= 0)
        {
            return [];
        }

        var limit = ServedWidth(requestedWidth, nativeWidth);
        List<int> candidates = [.. widths.Where(width => width > 0 && width < limit).Distinct().Order(), limit];
        return candidates.Count < 2 ? [] : candidates;
    }
}
