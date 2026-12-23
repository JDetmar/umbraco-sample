using Microsoft.AspNetCore.Html;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>A behavioural fake of a block or settings node: values keyed by property alias (ES-004).</summary>
internal sealed class FakeBlockSource(string contentTypeAlias) : IBlockSource
{
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);

    public Guid Key { get; init; } = Guid.NewGuid();

    public string ContentTypeAlias { get; } = contentTypeAlias;

    public FakeBlockSource With(string propertyAlias, object value)
    {
        _values[propertyAlias] = value;
        return this;
    }

    public string? Text(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as string;

    public IHtmlContent? Html(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) switch
    {
        string html => new HtmlString(html),
        IHtmlContent html => html,
        _ => null,
    };

    public LinkModel? Link(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as LinkModel;

    public IReadOnlyList<LinkModel> Links(string propertyAlias) =>
        _values.GetValueOrDefault(propertyAlias) as IReadOnlyList<LinkModel> ?? [];

    public IReadOnlyList<Guid> Contents(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as IReadOnlyList<Guid> ?? [];

    public int? Number(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as int?;

    public bool Flag(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) is true;

    public IReadOnlyList<FileModel> Files(string propertyAlias) =>
        _values.GetValueOrDefault(propertyAlias) as IReadOnlyList<FileModel> ?? [];

    public DateTimeOffset? Moment(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as DateTimeOffset?;

    /// <summary>The width each image was last requested at, by property alias.</summary>
    public Dictionary<string, int> RequestedWidths { get; } = new(StringComparer.Ordinal);

    /// <summary>The srcset widths each image was last requested with, by property alias; absent when none were.</summary>
    public Dictionary<string, IReadOnlyList<int>> RequestedSrcSetWidths { get; } = new(StringComparer.Ordinal);

    public ImageModel? Image(string propertyAlias, int width = ImageModel.DefaultWidth, IReadOnlyList<int>? srcSetWidths = null)
    {
        RequestedWidths[propertyAlias] = width;
        if (srcSetWidths is not null)
        {
            RequestedSrcSetWidths[propertyAlias] = srcSetWidths;
        }

        return _values.GetValueOrDefault(propertyAlias) as ImageModel;
    }

    public PickedVideo? Video(string propertyAlias) => _values.GetValueOrDefault(propertyAlias) as PickedVideo;

    public IReadOnlyList<IBlockSource> Blocks(string propertyAlias) =>
        _values.GetValueOrDefault(propertyAlias) as IReadOnlyList<IBlockSource> ?? [];
}
