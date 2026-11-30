using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Text;

namespace UmbracoSample.Domain.Tests.Search;

/// <summary>The words shared by the index and every search: the same fold on both sides (ES-001, ES-026).</summary>
public sealed class SearchTextTests
{
    [Fact]
    public void Indexed_text_and_a_query_fold_to_the_same_words() =>
        SearchText.Words("Łódź office, Straße 12", 100, 10).ShouldBe(SearchText.Words("lodz OFFICE strasse 12", 100, 10));

    [Fact]
    public void Body_text_keeps_many_words_up_to_its_caps()
    {
        var text = string.Join(' ', Enumerable.Range(0, 500).Select(i => $"word{i}"));

        SearchText.Words(text, 100_000, 3_000).Count.ShouldBe(500);
        SearchText.Words(text, 100_000, 50).Count.ShouldBe(50);
        SearchText.Words(text, 20, 3_000).ShouldBe(["word0", "word1", "word2", "wo"], "the text is cut to its length first");
    }

    [Theory]
    [InlineData("risk", true)]
    [InlineData("ex12ab", true)]
    [InlineData("", false)]
    [InlineData("Risk", false)]
    [InlineData("risk*", false)]
    [InlineData("a b", false)]
    [InlineData("é", false)]
    public void Only_lower_case_letters_and_digits_are_a_word(string word, bool expected) => SearchText.IsWord(word).ShouldBe(expected);

    [Fact]
    public void Words_never_throw_and_are_always_safe() =>
        Gen.String.Select(Gen.Int[1, 400], Gen.Int[0, 50]).Sample((text, length, count) =>
        {
            var words = SearchText.Words(text, length, count);

            words.Count.ShouldBeLessThanOrEqualTo(count);
            words.ShouldAllBe(word => SearchText.IsWord(word));
        });

    [Fact]
    public void Cleaning_never_splits_a_surrogate_pair_or_keeps_a_lone_one() =>
        Gen.String.Select(Gen.Int[1, 200]).Sample((text, length) =>
        {
            var clean = SearchText.Clean(text, length);

            clean.Length.ShouldBeLessThanOrEqualTo(length);
            for (var i = 0; i < clean.Length; i++)
            {
                if (char.IsHighSurrogate(clean[i]))
                {
                    (i + 1 < clean.Length && char.IsLowSurrogate(clean[i + 1])).ShouldBeTrue();
                }
                else if (char.IsLowSurrogate(clean[i]))
                {
                    (i > 0 && char.IsHighSurrogate(clean[i - 1])).ShouldBeTrue();
                }
            }
        });
}
