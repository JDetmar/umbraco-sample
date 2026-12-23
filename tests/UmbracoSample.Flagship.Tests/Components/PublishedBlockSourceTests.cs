using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// How <see cref="PublishedBlockSource"/> reads the values Umbraco's converters hand back. The types come from Umbraco 17:
/// the date-and-time-with-time-zone editor converts to <see cref="DateTimeOffset"/>, the multi URL picker to links.
/// </summary>
public sealed class PublishedBlockSourceTests
{
    [Fact]
    public void A_date_with_a_time_zone_is_the_same_moment()
    {
        var moment = new DateTimeOffset(2026, 11, 30, 13, 30, 0, TimeSpan.FromHours(2));

        Source(("expires", moment)).Moment("expires").ShouldBe(moment);
    }

    [Fact]
    public void A_plain_date_without_a_kind_is_read_as_utc() =>
        Source(("expires", new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Unspecified))).Moment("expires")
            .ShouldBe(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void An_empty_or_missing_date_is_no_moment()
    {
        Source(("expires", null)).Moment("expires").ShouldBeNull();
        Source().Moment("expires").ShouldBeNull();
    }

    [Fact]
    public void Every_safe_link_is_kept_in_order_and_unsafe_ones_are_dropped()
    {
        var links = new[]
        {
            new Link { Name = "One", Url = "/one/" },
            new Link { Name = "Bad", Url = "javascript:alert(1)" },
            new Link { Name = "Unroutable", Url = string.Empty },
            new Link { Name = "Two", Url = "https://example.com/two", Target = "_blank" },
        };

        Source(("links", links)).Links("links").ShouldBe([new("One", "/one/", false), new("Two", "https://example.com/two", true)]);
    }

    [Fact]
    public void A_single_link_value_is_a_list_of_one() =>
        Source(("links", new Link { Name = "One", Url = "/one/" })).Links("links").ShouldBe([new("One", "/one/", false)]);

    [Fact]
    public void No_links_is_an_empty_list() => Source().Links("links").ShouldBeEmpty();

    [Fact]
    public void A_picker_with_nothing_picked_is_no_video() => Source(("video", null)).Video("video").ShouldBeNull();

    [Fact]
    public void A_property_the_block_does_not_have_is_no_video() => Source().Video("video").ShouldBeNull();

    // The picker's converter leaves out an item that was deleted or is in the recycle bin; the stored value still names it.
    [Fact]
    public void A_picked_video_that_no_longer_exists_is_a_video_that_cannot_be_used()
    {
        var picked = Source(("video", new Unresolved(null))).Video("video").ShouldNotBeNull();

        picked.ShouldBe(new PickedVideo(null, null, null));
        picked.UsableUrl.ShouldBeNull();
        Source(("video", new Unresolved(Array.Empty<MediaWithCrops>()))).Video("video").ShouldBe(new PickedVideo(null, null, null));
    }

    private static PublishedBlockSource Source(params (string Alias, object? Value)[] values) =>
        new(new FakeElement(values.ToDictionary(v => v.Alias, v => v.Value)), NullLogger.Instance);

    private sealed class FakeElement(Dictionary<string, object?> values) : IPublishedElement
    {
        public IPublishedContentType ContentType => throw new NotSupportedException();

        public Guid Key { get; } = Guid.NewGuid();

        public IEnumerable<IPublishedProperty> Properties => values.Select(pair => new FakeProperty(pair.Key, pair.Value));

        public IPublishedProperty? GetProperty(string alias) => values.TryGetValue(alias, out var value) ? new FakeProperty(alias, value) : null;
    }

    /// <summary>A value that is stored but that Umbraco's converter turns into <paramref name="Converted"/>.</summary>
    private sealed record Unresolved(object? Converted);

    private sealed class FakeProperty(string alias, object? value) : IPublishedProperty
    {
        public IPublishedPropertyType PropertyType => throw new NotSupportedException();

        public string Alias { get; } = alias;

        public bool HasValue(string? culture = null, string? segment = null) => value is not null;

        public object? GetSourceValue(string? culture = null, string? segment = null) => value;

        public object? GetValue(string? culture = null, string? segment = null) => value is Unresolved unresolved ? unresolved.Converted : value;

        public object? GetDeliveryApiValue(bool expanding, string? culture = null, string? segment = null) => value;
    }
}
