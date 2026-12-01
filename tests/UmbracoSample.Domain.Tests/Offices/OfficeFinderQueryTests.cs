using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Offices;

namespace UmbracoSample.Domain.Tests.Offices;

/// <summary>The office finder's query string: example and property tests, hostile input included (ES-001, ES-026).</summary>
public sealed class OfficeFinderQueryTests
{
    private static readonly HashSet<string> Regions = ["north", "south-east"];

    private static readonly Gen<string> Hostile =
        Gen.String[Gen.Char["aZ09 éß-_.,'\"*?~^:()[]{}!&|+\\/<>%\r\n\t\u0000​٣😀"], 0, 160];

    [Fact]
    public void No_parameters_is_unfiltered()
    {
        var query = Parse();

        query.ShouldBe(OfficeFinderQuery.Unfiltered, new QueryComparer());
        query.IsFiltered.ShouldBeFalse();
        query.ToQueryString().ShouldBe(string.Empty);
    }

    [Fact]
    public void An_offered_region_and_text_are_read()
    {
        var query = Parse(("region", " south-east "), ("q", "  Example   City  "));

        query.Region.ShouldBe("south-east");
        query.Text.ShouldBe("Example City");
        query.Tokens.ShouldBe(["example", "city"]);
        query.IsFiltered.ShouldBeTrue();
        query.ToQueryString().ShouldBe("?region=south-east&q=Example%20City");
    }

    [Theory]
    [InlineData("west")]
    [InlineData("NORTH")]
    [InlineData("")]
    [InlineData("north,south-east")]
    public void A_region_the_finder_does_not_offer_is_ignored(string region) => Parse(("region", region)).Region.ShouldBeNull();

    [Theory]
    [InlineData("\"Example\" AND city", new[] { "example", "and", "city" })]
    [InlineData("ex1*", new[] { "ex1" })]
    [InlineData("city~2 OR town^4", new[] { "city", "2", "or", "town", "4" })]
    [InlineData("title:(a || b) -c +d", new[] { "title", "a", "b", "c", "d" })]
    [InlineData("\\*:\\*", new string[0])]
    [InlineData("EX1 2AB", new[] { "ex1", "2ab" })]
    [InlineData("Zürich", new[] { "zurich" })]
    [InlineData("Straße", new[] { "strasse" })]
    [InlineData("Łódź", new[] { "lodz" })]
    [InlineData("Ørsted Æble Þing", new[] { "orsted", "aeble", "thing" })]
    [InlineData("١٢٣", new string[0])]
    [InlineData("city city CITY", new[] { "city" })]
    [InlineData("a b c d e f g", new[] { "a", "b", "c", "d", "e" })]
    public void Text_becomes_plain_tokens_and_query_syntax_only_separates_them(string text, string[] tokens) =>
        Parse(("q", text)).Tokens.ShouldBe(tokens);

    [Theory]
    [InlineData("*")]
    [InlineData("東京")]
    [InlineData("!!!")]
    public void Text_without_usable_letters_or_digits_is_still_a_filter_that_matches_nothing(string text)
    {
        var query = Parse(("q", text));

        query.IsFiltered.ShouldBeTrue();
        query.HasUnusableText.ShouldBeTrue();
        query.Tokens.ShouldBeEmpty();
    }

    [Fact]
    public void Text_with_a_token_is_usable() => Parse(("q", "nb1")).HasUnusableText.ShouldBeFalse();

    [Fact]
    public void A_long_token_is_cut()
    {
        var token = Parse(("q", new string('a', 60))).Tokens.ShouldHaveSingleItem();

        token.Length.ShouldBe(OfficeFinderQuery.MaxTokenLength);
    }

    [Fact]
    public void Long_text_is_cut_without_splitting_a_surrogate_pair()
    {
        var text = new string('a', OfficeFinderQuery.MaxTextLength - 1) + "😀tail";

        var clean = OfficeFinderQuery.Clean(text);

        clean.ShouldBe(new string('a', OfficeFinderQuery.MaxTextLength - 1));
    }

    [Fact]
    public void Text_that_is_only_space_or_control_characters_is_empty() =>
        Parse(("q", " \t\r\n\u0000 ")).ShouldBe(OfficeFinderQuery.Unfiltered, new QueryComparer());

    [Fact]
    public void Parsing_never_throws_and_tokens_are_only_safe_characters() =>
        Gen.Select(Hostile, Hostile).Sample((region, text) =>
        {
            var query = Parse(("region", region), ("q", text));

            (query.Region is null || Regions.Contains(query.Region)).ShouldBeTrue();
            query.Text.Length.ShouldBeLessThanOrEqualTo(OfficeFinderQuery.MaxTextLength);
            query.Text.ShouldNotContain('\n');
            query.Tokens.Count.ShouldBeLessThanOrEqualTo(OfficeFinderQuery.MaxTokens);
            foreach (var token in query.Tokens)
            {
                token.Length.ShouldBeInRange(1, OfficeFinderQuery.MaxTokenLength);
                token.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c)).ShouldBeTrue(token);
            }

            query.Tokens.Distinct().Count().ShouldBe(query.Tokens.Count);
        });

    [Fact]
    public void A_query_string_reads_back_as_the_same_query() =>
        Gen.Select(Gen.Int[0, 2], Hostile).Sample((region, text) =>
        {
            var query = Parse(("region", region switch { 0 => null, 1 => "north", _ => "south-east" }), ("q", text));
            var pairs = query.ToQueryString().TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('='))
                .Select<string[], (string Key, string? Value)>(pair => (pair[0], Uri.UnescapeDataString(pair[1])))
                .ToArray();

            Parse(pairs).ShouldBe(query, new QueryComparer());
        });

    private static OfficeFinderQuery Parse(params (string Key, string? Value)[] pairs) =>
        OfficeFinderQuery.Parse(pairs.ToDictionary(pair => pair.Key, pair => pair.Value), Regions);

    private sealed class QueryComparer : IEqualityComparer<OfficeFinderQuery>
    {
        public bool Equals(OfficeFinderQuery? x, OfficeFinderQuery? y) =>
            x?.Region == y?.Region && x?.Text == y?.Text && (x?.Tokens ?? []).SequenceEqual(y?.Tokens ?? []);

        public int GetHashCode(OfficeFinderQuery obj) => 0;
    }
}
