using Microsoft.AspNetCore.Html;

namespace UmbracoSample.Components;

/// <summary>A component ready to render. Views receive these, never Umbraco content (ADR 0001: no Models Builder).</summary>
public interface IComponentModel
{
    /// <summary>The partial view under Views/Partials/Components that renders this model.</summary>
    string ViewName { get; }
}

/// <summary>Opening banner. Docs: docs/components/hero.md.</summary>
public sealed record HeroModel(string Heading, string? Intro, ImageModel? Image, LinkModel? Link) : IComponentModel
{
    public string ViewName => "Hero";
}

/// <summary>Formatted editor text. Docs: docs/components/rich-text.md.</summary>
public sealed record RichTextModel(IHtmlContent Html) : IComponentModel
{
    public string ViewName => "RichText";
}

/// <summary>A grid of cards. Docs: docs/components/card-grid.md.</summary>
public sealed record CardGridModel(string? Heading, IReadOnlyList<CardModel> Cards) : IComponentModel
{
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
public sealed record CtaModel(string Heading, string? Text, LinkModel Link) : IComponentModel
{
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

/// <summary>
/// A banner around the page title: an optional label above it, an introduction and a link. It renders the page's one
/// <c>h1</c>, and only as the page's first block (<see cref="PageBody"/>). Docs: docs/components/page-header.md.
/// </summary>
public sealed record PageHeaderModel(string? Eyebrow, string Intro, LinkModel? Link) : IComponentModel
{
    public string ViewName => "PageHeader";
}

/// <summary>An image beside a heading and formatted text. Docs: docs/components/media-and-text.md.</summary>
public sealed record MediaTextModel(ImageModel? Image, bool ImageOnRight, string Heading, IHtmlContent Html, LinkModel? Link) : IComponentModel
{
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
public sealed record KeyFiguresModel(string? Heading, IReadOnlyList<KeyFigureModel> Figures) : IComponentModel
{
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
public sealed record CalloutModel(CalloutTone Tone, string? Heading, IHtmlContent Html) : IComponentModel
{
    public string ViewName => "Callout";
}

/// <summary>A heading over a list of links. Docs: docs/components/link-list.md.</summary>
public sealed record LinkListModel(string Heading, string? Intro, IReadOnlyList<LinkModel> Links) : IComponentModel
{
    public string ViewName => "LinkList";
}

/// <summary>Items with a heading, short text and a link, stacked or in a grid. Docs: docs/components/feature-list.md.</summary>
public sealed record FeatureListModel(string? Heading, string? Intro, bool Grid, IReadOnlyList<FeatureModel> Items) : IComponentModel
{
    public string ViewName => "FeatureList";

    /// <summary>Item headings sit one level below the list heading, or at level 2 when the list has none.</summary>
    public int ItemHeadingLevel => Heading is null ? 2 : 3;
}

/// <summary>One item in a <see cref="FeatureListModel"/>.</summary>
public sealed record FeatureModel(string Heading, string? Text, LinkModel? Link);

/// <summary>Numbered steps. Docs: docs/components/steps.md.</summary>
public sealed record StepsModel(string Heading, IReadOnlyList<StepModel> Steps) : IComponentModel
{
    public string ViewName => "Steps";
}

/// <summary>One step in a <see cref="StepsModel"/>.</summary>
public sealed record StepModel(string Title, string? Text);

/// <summary>Files to download. Docs: docs/components/downloads.md.</summary>
public sealed record DownloadsModel(string Heading, IReadOnlyList<FileModel> Files) : IComponentModel
{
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
public sealed record ContactPanelModel(string Heading, string? Text, ContactModel? Contact, LinkModel? Link) : IComponentModel
{
    public string ViewName => "ContactPanel";
}

/// <summary>Groups of contacts. Docs: docs/components/contact-directory.md.</summary>
public sealed record ContactDirectoryModel(string Heading, IReadOnlyList<ContactGroupModel> Groups) : IComponentModel
{
    public string ViewName => "ContactDirectory";
}

/// <summary>One named group in a <see cref="ContactDirectoryModel"/>.</summary>
public sealed record ContactGroupModel(string Heading, IReadOnlyList<ContactModel> Contacts);

/// <summary>A person to contact. Email and phone are links (mailto:, tel:) only when they are usable.</summary>
public sealed partial record ContactModel(string Name, string? Role, LinkModel? Email, LinkModel? Phone)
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
    /// and brackets never break it. Needs at least three digits and nothing else.
    /// </summary>
    public static LinkModel? PhoneLink(string? phone)
    {
        var written = phone?.Trim();
        if (string.IsNullOrEmpty(written))
        {
            return null;
        }

        var dialled = new string([.. written.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '(' or ')'))]);
        var digits = dialled.StartsWith('+') ? dialled[1..] : dialled;
        return digits.Length >= 3 && digits.All(char.IsAsciiDigit)
            ? LinkModel.TryCreate(written, $"tel:{dialled}", target: null)
            : null;
    }
}

/// <summary>Logos under a heading, which may be hidden on screen. Docs: docs/components/logo-strip.md.</summary>
public sealed record LogoStripModel(string Heading, bool HideHeading, IReadOnlyList<LogoModel> Logos) : IComponentModel
{
    public string ViewName => "LogoStrip";
}

/// <summary>One logo; its alt text names it, and is the link's text when it links.</summary>
public sealed record LogoModel(ImageModel Image, LinkModel? Link)
{
    /// <summary>Logos show at most 10rem wide; twice that covers high-density screens without fetching a full-size image.</summary>
    public const int ImageWidth = 320;
}

/// <summary>The page header with the page title it holds, for its view.</summary>
public sealed record PageHeaderView(string Title, PageHeaderModel Header);

/// <summary>
/// A page's components arranged for rendering: the page header, when the editor's first block is one, and the rest of
/// the body.
/// </summary>
public sealed record PageBody(PageHeaderModel? Header, IReadOnlyList<IComponentModel> Components)
{
    /// <summary>
    /// Arranges the blocks in the editor's order, as mapped: null for a block that does not render. A page header is
    /// taken out only when it is the very first block, so a header never moves up because a block before it did not
    /// render. A page header anywhere else is left out, because the title it carries must come first and only once;
    /// <paramref name="misplaced"/> counts them so the caller can log it.
    /// </summary>
    public static PageBody Arrange(IReadOnlyList<IComponentModel?> blocks, out int misplaced)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var header = blocks.Count > 0 ? blocks[0] as PageHeaderModel : null;
        var rest = blocks.Skip(header is null ? 0 : 1).OfType<IComponentModel>().ToList();
        misplaced = rest.Count(component => component is PageHeaderModel);
        return new PageBody(header, [.. rest.Where(component => component is not PageHeaderModel)]);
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

/// <summary>An image with the alt text that makes it accessible.</summary>
public sealed record ImageModel(string Url, string Alt)
{
    /// <summary>Content images are requested at this width; ImageSharp resizes and caches them.</summary>
    public const int DefaultWidth = 1600;

    /// <summary>
    /// Returns null when the image has no alt text: an image without a text alternative is not rendered (CMP-01, ES-035).
    /// Decorative images belong in CSS, not in content.
    /// </summary>
    public static ImageModel? TryCreate(string? url, string? alt) =>
        string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(alt) ? null : new ImageModel(url, alt.Trim());
}
