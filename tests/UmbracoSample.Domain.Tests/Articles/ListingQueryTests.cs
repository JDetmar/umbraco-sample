using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Articles;

namespace UmbracoSample.Domain.Tests.Articles;

/// <summary>The article listing's query string: example and property tests (ES-001, ES-026).</summary>
public sealed class ListingQueryTests
{
    private static readonly HashSet<string> Types = ["insight", "news-release", "case-study"];
    private static readonly HashSet<string> Topics = ["accessibility", "performance"];
    private static readonly HashSet<int> Years = [2025, 2026];

    private static readonly Gen<string> Hostile =
        Gen.String[Gen.Char["aZ09 -_.%&=?#<>\"'\\/+\r\n\t\u0000​٣é"], 0, 30];

    [Fact]
    public void No_parameters_is_the_unfiltered_first_page()
    {
        var query = Parse();

        query.ShouldBe(ListingQuery.FirstPage);
        query.IsFilteredOrPaged.ShouldBeFalse();
    }

    [Fact]
    public void Offered_values_are_read_and_trimmed()
    {
        var query = Parse(("type", " news-release "), ("topic", "performance"), ("year", "2025"), ("page", "3"));

        query.ShouldBe(new ListingQuery("news-release", "performance", 2025, 3));
        query.IsFilteredOrPaged.ShouldBeTrue();
    }

    [Theory]
    [InlineData("type", "webinar")]
    [InlineData("type", "News-Release")]
    [InlineData("type", "")]
    [InlineData("topic", "unknown")]
    [InlineData("topic", "accessibility,performance")]
    [InlineData("year", "2024")]
    [InlineData("year", "25")]
    [InlineData("year", "02025")]
    [InlineData("year", "２０２５")]
    [InlineData("year", "+2025")]
    public void Values_the_listing_does_not_offer_are_ignored(string key, string value) =>
        Parse((key, value)).ShouldBe(ListingQuery.FirstPage);

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("1.5")]
    [InlineData("2e3")]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("9999999999")]
    [InlineData("٣")]
    public void A_page_that_is_not_a_positive_number_is_the_first(string page) => Parse(("page", page)).Page.ShouldBe(1);

    [Fact]
    public void A_value_longer_than_the_limit_is_ignored() =>
        Parse(("page", new string('1', ListingQuery.MaxValueLength + 1))).Page.ShouldBe(1);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(12, 1)]
    [InlineData(13, 2)]
    [InlineData(24, 2)]
    [InlineData(25, 3)]
    public void The_last_page_holds_the_remainder_and_an_empty_listing_has_one_page(long total, int last) =>
        ListingQuery.LastPage(total).ShouldBe(last);

    [Theory]
    [InlineData(5, 15, 2)]
    [InlineData(2, 15, 2)]
    [InlineData(1, 0, 1)]
    public void The_page_is_clamped_to_the_results(int page, long total, int clamped) =>
        (ListingQuery.FirstPage with { Page = page }).ClampTo(total).Page.ShouldBe(clamped);

    [Fact]
    public void The_query_string_holds_only_what_is_set_and_leaves_out_page_one()
    {
        ListingQuery.FirstPage.ToQueryString(1).ShouldBe(string.Empty);
        ListingQuery.FirstPage.ToQueryString(2).ShouldBe("?page=2");
        new ListingQuery("news-release", "a b&c", 2025, 1).ToQueryString(3).ShouldBe("?type=news-release&topic=a%20b%26c&year=2025&page=3");
    }

    [Theory]
    [InlineData(1, 1, new[] { 1 })]
    [InlineData(3, 7, new[] { 1, 2, 3, 4, 5, 6, 7 })]
    [InlineData(1, 10, new[] { 1, 2, 0, 10 })]
    [InlineData(5, 10, new[] { 1, 0, 4, 5, 6, 0, 10 })]
    [InlineData(10, 10, new[] { 1, 0, 9, 10 })]
    [InlineData(3, 10, new[] { 1, 2, 3, 4, 0, 10 })]
    [InlineData(99, 10, new[] { 1, 0, 9, 10 })]
    public void Page_numbers_keep_the_ends_and_the_neighbours_with_gaps_marked(int current, int last, int[] expected) =>
        ListingQuery.PageNumbers(current, last).Select(page => page ?? 0).ShouldBe(expected);

    [Fact]
    public void Parsing_never_throws_and_only_returns_offered_values() =>
        Gen.Select(Hostile, Hostile, Hostile, Hostile).Sample((type, topic, year, page) =>
        {
            var query = Parse(("type", type), ("topic", topic), ("year", year), ("page", page));

            (query.Type is null || Types.Contains(query.Type)).ShouldBeTrue();
            (query.Topic is null || Topics.Contains(query.Topic)).ShouldBeTrue();
            (query.Year is null || Years.Contains(query.Year.Value)).ShouldBeTrue();
            query.Page.ShouldBeGreaterThanOrEqualTo(1);
        });

    [Fact]
    public void A_query_string_reads_back_as_the_same_query() =>
        Gen.Select(Pick<string?>([null, .. Types]), Pick<string?>([null, .. Topics]), Pick<int?>([null, 2025, 2026]), Gen.Int[1, 500])
            .Sample((type, topic, year, page) =>
            {
                var query = new ListingQuery(type, topic, year, page);
                var pairs = query.ToQueryString(page).TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                    .Select(pair => pair.Split('='))
                    .Select<string[], (string Key, string? Value)>(pair => (pair[0], Uri.UnescapeDataString(pair[1])))
                    .ToArray();

                Parse(pairs).ShouldBe(query);
            });

    [Fact]
    public void Clamping_always_lands_on_a_page_that_exists() =>
        Gen.Select(Gen.Int[int.MinValue, int.MaxValue], Gen.Long[0, 1_000_000]).Sample((page, total) =>
        {
            var clamped = (ListingQuery.FirstPage with { Page = page }).ClampTo(total).Page;

            clamped.ShouldBeInRange(1, ListingQuery.LastPage(total));
        });

    private static Gen<T> Pick<T>(T[] values) => Gen.Int[0, values.Length - 1].Select(index => values[index]);

    private static ListingQuery Parse(params (string Key, string? Value)[] pairs) =>
        ListingQuery.Parse(pairs.ToDictionary(pair => pair.Key, pair => pair.Value), Types, Topics, Years);
}
