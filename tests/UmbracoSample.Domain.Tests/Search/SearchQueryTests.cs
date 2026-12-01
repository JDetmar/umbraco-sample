using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Search;
using UmbracoSample.Domain.Text;

namespace UmbracoSample.Domain.Tests.Search;

/// <summary>Site search's query string and ranking: example and property tests, hostile input included (ES-001, ES-026).</summary>
public sealed class SearchQueryTests
{
    private static readonly Gen<string> Hostile =
        Gen.String[Gen.Char["aZ09 éßŁø-_.,'\"*?~^:()[]{}!&|+\\/<>%\r\n\t\u0000​٣東😀"], 0, 300];

    [Fact]
    public void No_parameters_has_nothing_to_search_for()
    {
        var query = Parse();

        query.Text.ShouldBeEmpty();
        query.Words.ShouldBeEmpty();
        query.Page.ShouldBe(1);
        query.CanSearch.ShouldBeFalse();
        query.HasUnusableText.ShouldBeFalse("nothing typed is not unusable text");
        query.ToQueryString(1).ShouldBe(string.Empty);
    }

    [Fact]
    public void Text_and_page_are_read()
    {
        var query = Parse(("q", "  Risk   Advisory  "), ("page", " 3 "));

        query.Text.ShouldBe("Risk Advisory");
        query.Words.ShouldBe(["risk", "advisory"]);
        query.Page.ShouldBe(3);
        query.CanSearch.ShouldBeTrue();
        query.ToQueryString(3).ShouldBe("?q=Risk%20Advisory&page=3");
        query.ToQueryString(1).ShouldBe("?q=Risk%20Advisory", "page 1 is the bare query");
    }

    [Theory]
    [InlineData("\"risk\" AND (data OR plans)", new[] { "risk", "and", "data", "or", "plans" })]
    [InlineData("title:risk^4 body:data~2", new[] { "title", "risk", "4", "body", "data", "2" })]
    [InlineData("risk* -data +plans", new[] { "risk", "data", "plans" })]
    [InlineData("\\*:\\*", new string[0])]
    [InlineData("<script>alert(1)</script>", new[] { "script", "alert", "1" })]
    [InlineData("Łódź Straße Ørsted", new[] { "lodz", "strasse", "orsted" })]
    [InlineData("Zürich café", new[] { "zurich", "cafe" })]
    [InlineData("risk Risk RISK", new[] { "risk" })]
    [InlineData("a b c d e f g h i j", new[] { "a", "b", "c", "d", "e", "f", "g", "h" })]
    public void Text_becomes_plain_words_and_query_syntax_only_separates_them(string text, string[] words) =>
        Parse(("q", text)).Words.ShouldBe(words);

    [Theory]
    [InlineData("*")]
    [InlineData("東京")]
    [InlineData("\"\" ()")]
    public void Text_without_usable_letters_or_digits_cannot_search(string text)
    {
        var query = Parse(("q", text));

        query.CanSearch.ShouldBeFalse();
        query.HasUnusableText.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("abc", 1)]
    [InlineData("2.5", 1)]
    [InlineData("1e3", 1)]
    [InlineData("9999999999", 1)]
    [InlineData("٣", 1)]
    [InlineData("007", 7)]
    [InlineData("999999999", 999_999_999)]
    public void A_page_is_a_positive_number_or_the_first_page(string? page, int expected) =>
        Parse(("q", "risk"), ("page", page)).Page.ShouldBe(expected);

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(10, 2, 1)]
    [InlineData(11, 2, 2)]
    [InlineData(25, 99, 3)]
    [InlineData(25, 3, 3)]
    public void A_page_past_the_end_is_clamped_to_the_last_page(int total, int page, int expected) =>
        Parse(("q", "risk"), ("page", page.ToString(System.Globalization.CultureInfo.InvariantCulture))).ClampTo(total).Page.ShouldBe(expected);

    [Fact]
    public void Very_long_text_is_cut()
    {
        var query = Parse(("q", string.Concat(Enumerable.Repeat("word ", 5_000))));

        query.Text.Length.ShouldBeLessThanOrEqualTo(SearchQuery.MaxTextLength);
        query.Words.ShouldBe(["word"]);
    }

    [Fact]
    public void Parsing_never_throws_and_words_are_only_safe_characters() =>
        Gen.Select(Hostile, Hostile).Sample((text, page) =>
        {
            var query = Parse(("q", text), ("page", page));

            query.Text.Length.ShouldBeLessThanOrEqualTo(SearchQuery.MaxTextLength);
            query.Text.ShouldNotContain('\n');
            query.Page.ShouldBeGreaterThanOrEqualTo(1);
            query.Words.Count.ShouldBeLessThanOrEqualTo(SearchQuery.MaxWords);
            query.Words.ShouldAllBe(word => SearchText.IsWord(word));
            query.Words.Distinct().Count().ShouldBe(query.Words.Count);
            query.CanSearch.ShouldBe(query.Words.Count > 0);
        });

    [Fact]
    public void A_query_string_reads_back_as_the_same_query() =>
        Gen.Select(Hostile, Gen.Int[1, 50]).Sample((text, page) =>
        {
            var query = Parse(("q", text), ("page", page.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var pairs = query.ToQueryString(query.Page).TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('='))
                .Select<string[], (string Key, string? Value)>(pair => (pair[0], Uri.UnescapeDataString(pair[1])))
                .ToArray();

            var read = Parse(pairs);
            read.Text.ShouldBe(query.Text);
            read.Words.ShouldBe(query.Words);
            read.Page.ShouldBe(query.Page);
        });

    [Fact]
    public void Title_matches_rank_above_summary_matches_which_rank_above_body_matches()
    {
        var body = new SearchCandidate(1, ["other"], ["other"]);
        var summary = new SearchCandidate(2, ["other"], ["risk"]);
        var title = new SearchCandidate(3, ["risk", "advisory"], []);

        SearchRanking.Rank([body, summary, title], ["risk"]).Select(candidate => candidate.Id).ShouldBe([3, 2, 1]);
    }

    [Fact]
    public void More_words_in_the_title_rank_higher_and_a_word_matches_the_start_of_a_page_word()
    {
        var one = new SearchCandidate(1, ["risk"], []);
        var both = new SearchCandidate(2, ["risks", "advisory"], []);

        SearchRanking.Rank([one, both], ["risk", "advis"]).Select(candidate => candidate.Id).ShouldBe([2, 1]);
        SearchRanking.Matches(["advisory"], ["visory"]).ShouldBe(0, "a word matches only the start of a page word");
    }

    [Fact]
    public void Ranking_keeps_every_candidate_and_orders_equals_the_same_way_whatever_order_they_arrive_in() =>
        Gen.Int[0, 20].SelectMany(count => Gen.Shuffle(Enumerable.Range(0, count).Select(i => new SearchCandidate(i, [$"page{i % 4}"], [])).ToArray()))
            .Sample(candidates =>
            {
                var ranked = SearchRanking.Rank(candidates, ["page"]);

                ranked.Count.ShouldBe(candidates.Length);
                ranked.ShouldBe(SearchRanking.Rank(candidates.Reverse(), ["page"]));
                ranked.Select(candidate => candidate.TitleWords[0]).ShouldBeInOrder(SortDirection.Ascending, StringComparer.Ordinal);
            });

    private static SearchQuery Parse(params (string Key, string? Value)[] pairs) =>
        SearchQuery.Parse(pairs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase));
}
