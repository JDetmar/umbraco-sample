using Microsoft.AspNetCore.Html;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;

namespace UmbracoSample.Components;

/// <summary>Reads block values from published Umbraco content. Covered by the integration tests against the fixtures.</summary>
public sealed partial class PublishedBlockSource(IPublishedElement element, ILogger logger) : IBlockSource
{
    public Guid Key => element.Key;

    public string ContentTypeAlias => element.ContentType.Alias;

    public string? Text(string propertyAlias) => Value(propertyAlias) as string;

    public IHtmlContent? Html(string propertyAlias) =>
        Value(propertyAlias) is IHtmlEncodedString html ? new HtmlString(html.ToHtmlString()) : null;

    public LinkModel? Link(string propertyAlias)
    {
        var link = Value(propertyAlias) switch
        {
            Link single => single,
            IEnumerable<Link> many => many.FirstOrDefault(),
            _ => null,
        };

        return link is null ? null : Safe(link, propertyAlias);
    }

    public IReadOnlyList<LinkModel> Links(string propertyAlias)
    {
        IEnumerable<Link> links = Value(propertyAlias) switch
        {
            Link single => [single],
            IEnumerable<Link> many => many,
            _ => [],
        };

        return [.. links.Select(link => Safe(link, propertyAlias)).OfType<LinkModel>()];
    }

    public bool Flag(string propertyAlias) => Value(propertyAlias) is true;

    public IReadOnlyList<Guid> Contents(string propertyAlias) => Value(propertyAlias) switch
    {
        IPublishedContent single => [single.Key],
        IEnumerable<IPublishedContent> many => [.. many.Select(content => content.Key)],
        _ => [],
    };

    public int? Number(string propertyAlias) => Value(propertyAlias) switch
    {
        int number => number,
        long number when number is >= int.MinValue and <= int.MaxValue => (int)number,
        decimal number when number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue => (int)number,
        _ => null,
    };

    public IReadOnlyList<FileModel> Files(string propertyAlias)
    {
        IEnumerable<MediaWithCrops> media = Value(propertyAlias) switch
        {
            MediaWithCrops single => [single],
            IEnumerable<MediaWithCrops> many => many,
            _ => [],
        };

        var files = new List<FileModel>();
        foreach (var item in media)
        {
            var link = LinkModel.TryCreate(item.Name, item.Url(), target: null);
            if (link is null)
            {
                LogRejectedFile(logger, element.Key, item.Content.Key);
                continue;
            }

            files.Add(new FileModel(link, Extension(item), Bytes(item)));
        }

        return files;
    }

    // Umbraco records an uploaded file's extension and size in these label properties; seeded media carry them in uSync.
    private static string? Extension(MediaWithCrops media) => media.Content.GetProperty("umbracoExtension")?.GetValue() as string;

    private static long? Bytes(MediaWithCrops media) => media.Content.GetProperty("umbracoBytes")?.GetValue() switch
    {
        long value => value,
        int value => value,
        string text when long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) => value,
        _ => null,
    };

    public PickedVideo? Video(string propertyAlias)
    {
        var media = Value(propertyAlias) switch
        {
            MediaWithCrops single => single,
            IEnumerable<MediaWithCrops> many => many.FirstOrDefault(),
            _ => null,
        };
        if (media is not null)
        {
            return new PickedVideo(media.Url(), Extension(media), Bytes(media));
        }

        // The picker's value holds only published media, so an item deleted or in the recycle bin shows in the stored value alone.
        return element.GetProperty(propertyAlias)?.HasValue() == true ? new PickedVideo(null, null, null) : null;
    }

    public DateTimeOffset? Moment(string propertyAlias) => Value(propertyAlias) switch
    {
        DateTimeOffset moment => moment,
        // Umbraco stores plain dates in UTC and may hand them back unmarked.
        DateTime { Kind: DateTimeKind.Unspecified } date => new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)),
        DateTime date => new DateTimeOffset(date.ToUniversalTime()),
        _ => null,
    };

    public ImageModel? Image(string propertyAlias, int width = ImageModel.DefaultWidth, IReadOnlyList<int>? srcSetWidths = null)
    {
        var media = Value(propertyAlias) switch
        {
            MediaWithCrops single => single,
            IEnumerable<MediaWithCrops> many => many.FirstOrDefault(),
            _ => null,
        };

        if (media is null)
        {
            return null;
        }

        // The src asks for no more pixels than the file has, so the image pipeline never enlarges it.
        var nativeWidth = Pixels(media, "umbracoWidth");
        var url = media.GetCropUrl(width: ImageModel.ServedWidth(width, nativeWidth)) ?? media.Url();
        var alt = media.Content.GetProperty("altText")?.GetValue() as string;
        var size = ImageModel.ServedSize(nativeWidth, Pixels(media, "umbracoHeight"), width);
        var candidates = ImageModel.SrcSetWidths(srcSetWidths, width, nativeWidth);
        var image = ImageModel.TryCreate(url, alt, size, SrcSet(media, candidates), WebpSrcSet(media, url, ImageModel.ServedWidth(width, nativeWidth), candidates));
        if (image is null)
        {
            LogImageWithoutAltText(logger, element.Key, media.Content.Key);
        }

        return image;
    }

    // Each candidate is its own crop URL, signed like the src. Null when there are no candidates or one has no crop URL
    // (a media item that is not an image), so the img keeps its src alone.
    private static string? SrcSet(MediaWithCrops media, IReadOnlyList<int> widths, string? furtherOptions = null)
    {
        var candidates = widths.Select(width => media.GetCropUrl(width: width, furtherOptions: furtherOptions) is { } url ? $"{url} {width}w" : null).ToList();
        return candidates.Count == 0 || candidates.Contains(null) ? null : string.Join(", ", candidates);
    }

    // The same image as WebP, the format options signed into each crop URL like the width: the srcset's widths, or the
    // src's width alone when the image has no srcset. Null for a file that is not a JPEG (ImageModel.OffersWebp), or
    // without a crop URL.
    private static string? WebpSrcSet(MediaWithCrops media, string url, int width, IReadOnlyList<int> widths)
    {
        if (!ImageModel.OffersWebp(url))
        {
            return null;
        }

        const string options = "&" + ImageModel.WebpOptions;
        return widths.Count == 0 ? media.GetCropUrl(width: width, furtherOptions: options) : SrcSet(media, widths, options);
    }

    // Umbraco records an uploaded image's pixel size in these integer label properties; seeded media carry them in uSync.
    private static int? Pixels(MediaWithCrops media, string alias) => media.Content.GetProperty(alias)?.GetValue() as int?;

    public IReadOnlyList<IBlockSource> Blocks(string propertyAlias) =>
        Value(propertyAlias) is BlockListModel blocks
            ? [.. blocks.Select(item => new PublishedBlockSource(item.Content, logger))]
            : [];

    private object? Value(string propertyAlias) => element.GetProperty(propertyAlias)?.GetValue();

    private LinkModel? Safe(Link link, string propertyAlias)
    {
        var model = LinkModel.TryCreate(link.Name, link.Url, link.Target);
        if (model is null)
        {
            LogRejectedLink(logger, element.Key, propertyAlias);
        }

        return model;
    }

    // Keys and aliases only, never URLs or content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Dropped the link in {PropertyAlias} on block {BlockKey}: its URL is not an allowed scheme or site-relative path.")]
    private static partial void LogRejectedLink(ILogger logger, Guid blockKey, string propertyAlias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Did not list file {MediaKey} on block {BlockKey}: it has no usable URL.")]
    private static partial void LogRejectedFile(ILogger logger, Guid blockKey, Guid mediaKey);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Did not render image {MediaKey} on block {BlockKey}: the media item has no alt text.")]
    private static partial void LogImageWithoutAltText(ILogger logger, Guid blockKey, Guid mediaKey);
}

/// <summary>
/// Builds the component models for a page's "blocks" property. The layout's structured data and the page body both
/// need them, so they are mapped once per request and page, and anything skipped is logged once.
/// </summary>
public sealed partial class PageComponents(ILogger<PageComponents> logger, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor, Articles.ArticleCatalog articles, Offices.OfficeCatalog offices)
{
    public const string BlocksAlias = "blocks";

    public IReadOnlyList<IComponentModel> For(IPublishedContent page) => [.. Blocks(page).OfType<IComponentModel>()];

    /// <summary>The questions and answers of every accordion in FAQ mode, from the fields as they render, for structured data.</summary>
    public IReadOnlyList<(string Question, string Answer)> FaqFor(IPublishedContent page) =>
        [.. Blocks(page).OfType<AccordionModel>().Where(accordion => accordion.Faq)
            .SelectMany(accordion => accordion.Items.Select(item => (item.Summary, item.PlainText)))];

    /// <summary>Every block in the editor's order, mapped: null for one that does not render. Mapped once per request.</summary>
    private IReadOnlyList<IComponentModel?> Blocks(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var items = httpContextAccessor.HttpContext?.Items;
        var cacheKey = $"{nameof(PageComponents)}:{page.Key:N}";
        if (items?.TryGetValue(cacheKey, out var cached) == true && cached is IReadOnlyList<IComponentModel?> mapped)
        {
            return mapped;
        }

        var models = Map(page);
        if (items is not null)
        {
            items[cacheKey] = models;
        }

        return models;
    }

    private List<IComponentModel?> Map(IPublishedContent page)
    {
        if (page.GetProperty(BlocksAlias)?.GetValue() is not BlockListModel blocks)
        {
            return [];
        }

        var models = new List<IComponentModel?>(blocks.Count);
        foreach (var block in blocks)
        {
            var model = ComponentMapper.Map(new PublishedBlockSource(block.Content, logger));

            // A content list's items come from the article index; one with nothing to show is left out quietly,
            // because "nothing related yet" is not an editor mistake.
            if (model is ContentListModel list)
            {
                models.Add(articles.ContentList(list, page) is { Count: > 0 } items ? list with { Items = items } : null);
                continue;
            }

            // A contact panel's office is resolved here; an office that is gone or incomplete is simply not shown.
            if (model is ContactPanelModel { OfficeKey: { } officeKey } panel)
            {
                model = panel with { Office = offices.Offices([officeKey], page) is { Count: > 0 } found ? found[0] : null };
            }

            // Only the first block renders as the page header (PageBody.Arrange); a header anywhere else is logged as
            // misplaced instead, so what it set aside would only be noise.
            if (models.Count == 0 && model is PageHeaderModel { SetAside: not PageHeaderSetAside.None } header)
            {
                LogPageHeaderSetAside(block.Content.Key, page.Key, header.SetAside);
            }

            if (model is null)
            {
                // A skipped block is an editor problem, not a failure: log enough to find it, never content values (ES-025).
                LogSkippedBlock(logger, block.Content.Key, block.Content.ContentType.Alias, page.Key);
            }

            models.Add(model);
        }

        return models;
    }

    /// <summary>The page's components, with a leading page header taken out to render the title (docs/components/page-header.md).</summary>
    public PageBody BodyFor(IPublishedContent page)
    {
        var body = PageBody.Arrange(Blocks(page), out var misplaced);
        if (misplaced > 0)
        {
            LogMisplacedPageHeader(logger, misplaced, page.Key);
        }

        return body;
    }

    /// <summary>One warning per choice the page header could not use, each naming the property, never content (ES-025).</summary>
    private void LogPageHeaderSetAside(Guid blockKey, Guid pageKey, PageHeaderSetAside setAside)
    {
        if (setAside.HasFlag(PageHeaderSetAside.Layout))
        {
            LogPageHeaderLayoutWithoutImage(logger, blockKey, pageKey, "layout");
        }

        if (setAside.HasFlag(PageHeaderSetAside.Image))
        {
            LogPageHeaderImageOnPanel(logger, blockKey, pageKey, "image");
        }

        if (setAside.HasFlag(PageHeaderSetAside.HideTitle))
        {
            LogPageHeaderTitleNotHidden(logger, blockKey, pageKey, "hideTitle");
        }

        if (setAside.HasFlag(PageHeaderSetAside.Video))
        {
            LogPageHeaderWithoutVideo(logger, blockKey, pageKey, "backgroundVideo");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rendered page header {BlockKey} on page {PageKey} as the panel: its {PropertyAlias} puts the title on an image, and it has no image with alt text.")]
    private static partial void LogPageHeaderLayoutWithoutImage(ILogger logger, Guid blockKey, Guid pageKey, string propertyAlias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Did not render the {PropertyAlias} of page header {BlockKey} on page {PageKey}: the panel layout shows no image.")]
    private static partial void LogPageHeaderImageOnPanel(ILogger logger, Guid blockKey, Guid pageKey, string propertyAlias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Showed the title of page header {BlockKey} on page {PageKey} despite its {PropertyAlias}: a title is hidden only on an image.")]
    private static partial void LogPageHeaderTitleNotHidden(ILogger logger, Guid blockKey, Guid pageKey, string propertyAlias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Did not render the {PropertyAlias} of page header {BlockKey} on page {PageKey}: it needs a title-on-image layout, an image with alt text and a stored MP4 within the size limit.")]
    private static partial void LogPageHeaderWithoutVideo(ILogger logger, Guid blockKey, Guid pageKey, string propertyAlias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped {Count} page header block(s) on page {PageKey}: a page header renders only as the first block.")]
    private static partial void LogMisplacedPageHeader(ILogger logger, int count, Guid pageKey);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped block {BlockKey} of type {BlockType} on page {PageKey}: required values are missing or the type has no renderer.")]
    private static partial void LogSkippedBlock(ILogger logger, Guid blockKey, string blockType, Guid pageKey);
}
