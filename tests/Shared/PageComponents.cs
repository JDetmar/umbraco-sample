namespace UmbracoSample.Tests.Support;

/// <summary>
/// A block editors can add to a page: its element type alias, its partial view, the class on the view's root element,
/// and the fixture pages that must show it. <see cref="Reason"/> says why a component is not exactly on the two default
/// fixtures: left off one, or on pages of its own besides.
/// </summary>
public sealed record PageComponent(string Alias, string View, string Root, string[] FixturePages, string? Reason = null);

/// <summary>
/// Every block in the <c>Page blocks</c> data type. Shared by the fast test that fails when a block is allowed but not
/// listed here or not on its fixture pages (<c>ComponentFixtureCoverageTests</c>), and the integration test that
/// renders the minimal and maximal fixtures (<c>ComponentFixtureTests</c>), so a new component cannot go untested without a failing build.
/// When the views and schema move to a shared home (ADR 0024), this list moves with them, so that every host is held
/// to the same coverage rather than keeping its own copy.
/// </summary>
public static class PageComponents
{
    /// <summary>The fixture with required fields only.</summary>
    public const string Minimal = "fixture-minimal";

    /// <summary>The fixture with every field.</summary>
    public const string Maximal = "fixture-maximal";

    private static readonly string[] Both = [Minimal, Maximal];

    /// <summary>The page header on an image, centred, with every field and the white photograph.</summary>
    public const string PageHeaderOnImage = "fixture-page-header-on-image";

    /// <summary>The page header on an image, at the start, with the title alone on the white photograph.</summary>
    public const string PageHeaderTitleOnly = "fixture-page-header-title-only";

    /// <summary>The page header on an image, at the start, with its title hidden and no other text.</summary>
    public const string PageHeaderHiddenTitle = "fixture-page-header-hidden-title";

    /// <summary>The page header with a background video over an image, centred, with every field.</summary>
    public const string PageHeaderVideo = "fixture-page-header-video";

    /// <summary>The page header with every field over the white photograph and the white video.</summary>
    public const string PageHeaderVideoWhite = "fixture-page-header-video-white";

    /// <summary>The page header with the title alone over the white photograph and the white video.</summary>
    public const string PageHeaderVideoTitleOnly = "fixture-page-header-video-title-only";

    /// <summary>An image block on the one JPEG seed photograph, which the site offers as WebP too.</summary>
    public const string ImageJpeg = "fixture-image-jpeg";

    public static IReadOnlyList<PageComponent> All { get; } =
    [
        new(
            "pageHeaderBlock",
            "PageHeader",
            "c-page-header",
            [Minimal, Maximal, PageHeaderOnImage, PageHeaderTitleOnly, PageHeaderHiddenTitle, PageHeaderVideo, PageHeaderVideoWhite, PageHeaderVideoTitleOnly],
            "Only one page header renders per page, the first block, so each title-on-image layout and each video has a page of its own (docs/components/page-header.md)."),
        new("heroBlock", "Hero", "c-hero", Both),
        new("richTextBlock", "RichText", "c-rich-text", Both),
        new("cardGridBlock", "CardGrid", "c-card-grid", Both),
        new("ctaBlock", "CallToAction", "c-cta", Both),
        new("mediaTextBlock", "MediaText", "c-media-text", Both),
        new(
            "imageBlock",
            "Image",
            "c-image",
            [Minimal, Maximal, ImageJpeg],
            "The WebP picture needs a JPEG file and the default fixtures' images are PNG, so /fixture-image-jpeg/ holds an image block on the JPEG seed photograph (docs/components/image.md)."),
        new("quoteBlock", "Quote", "c-quote", Both),
        new("keyFiguresBlock", "KeyFigures", "c-key-figures", Both),
        new("calloutBlock", "Callout", "c-callout", Both),
        new("linkListBlock", "LinkList", "c-link-list", Both),
        new("featureListBlock", "FeatureList", "c-feature-list", Both),
        new("stepsBlock", "Steps", "c-steps", Both),
        new("downloadsBlock", "Downloads", "c-downloads", Both),
        new("dataTableBlock", "DataTable", "c-table", Both),
        new("contactPanelBlock", "ContactPanel", "c-contact-panel", Both),
        new("contactDirectoryBlock", "ContactDirectory", "c-contact-directory", Both),
        new("logoStripBlock", "LogoStrip", "c-logo-strip", Both),
        new("accordionBlock", "Accordion", "c-accordion", Both),
        new("tabsBlock", "Tabs", "c-tabs", Both),
        new("contentListBlock", "ContentList", "c-content-list", Both),
        new(
            "inPageNavBlock",
            "InPageNav",
            "c-in-page-nav",
            [Maximal],
            "Its only field is optional and the maximal fixture already shows it empty; on the minimal fixture it would add an id to every heading."),
        new(
            "formBlock",
            "Form",
            "c-form",
            ["fixture-form"],
            "A form carries its own anti-forgery token and posts a lead, so it has a page of its own (docs/components/form.md)."),
    ];

    /// <summary>The components that must render on the given fixture page.</summary>
    public static IEnumerable<PageComponent> On(string fixturePage) =>
        All.Where(component => component.FixturePages.Contains(fixturePage, StringComparer.Ordinal));
}
