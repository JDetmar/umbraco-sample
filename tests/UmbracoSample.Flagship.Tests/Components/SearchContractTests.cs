using Microsoft.AspNetCore.Html;
using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Components.Articles;
using UmbracoSample.Components.Search;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// What site search reads from a page and what it indexes (TST-05, ES-025): the body text from blocks and nested items,
/// rich text stripped to words, the summary order, the excerpt, the caps, and that contact details, links and settings
/// never reach the index. Which pages are searchable, and the query itself, are covered by the integration tests.
/// </summary>
public sealed class SearchContractTests
{
    [Fact]
    public void The_body_reads_page_text_then_block_text_then_nested_items_with_rich_text_stripped()
    {
        var page = new FakeBlockSource("contentPage")
            .With("intro", "Page intro.")
            .With("blocks", Blocks(
                new FakeBlockSource("richTextBlock").With("text", new HtmlString("<h2>Field notes</h2><p>Rich <strong>text</strong> &amp; more.</p>")),
                new FakeBlockSource("accordionBlock").With("heading", "Questions").With("items", Blocks(
                    new FakeBlockSource("accordionItem").With("summary", "What is a quasar?").With("text", new HtmlString("<p>An answer.</p>")))),
                new FakeBlockSource("cardGridBlock").With("cards", Blocks(new FakeBlockSource("cardBlock").With("title", "Pulsar").With("text", "Card text.")))));

        PageText.Body(page, 1_000).ShouldBe("Page intro. Field notes Rich text & more. Questions What is a quasar? An answer. Pulsar Card text.");
    }

    [Fact]
    public void Contact_details_links_and_settings_never_reach_the_body()
    {
        var page = new FakeBlockSource("contentPage").With("blocks", Blocks(
            new FakeBlockSource(ComponentMapper.ContactPanelAlias)
                .With("heading", "Talk to us")
                .With("contactName", "Sam Sample")
                .With("contactEmail", "sam@example.com")
                .With("contactPhone", "+44 20 7946 0000")
                .With("link", LinkModel.TryCreate("Secret link text", "/somewhere/", null)!),
            new FakeBlockSource("contactDirectoryBlock").With("heading", "Directory").With("groups", Blocks(
                new FakeBlockSource("contactGroup").With("heading", "Team").With("contacts", Blocks(
                    new FakeBlockSource("contactCard").With("name", "Alex Example").With("email", "alex@example.com").With("phone", "555-0101").With("role", "Lead"))))),
            new FakeBlockSource("dataTableBlock").With("caption", "Table caption").With("rows", "Secret | Cells"),
            new FakeBlockSource("formBlock").With("heading", "Get in touch").With("list", "secret-list").With("thankYou", "Thanks")));

        var body = PageText.Body(page, 1_000);

        body.ShouldBe("Talk to us Directory Table caption Get in touch");
        foreach (var hidden in new[] { "Sam", "sam@", "7946", "Secret", "Alex", "555", "Lead", "secret-list", "Thanks" })
        {
            body.ShouldNotContain(hidden);
        }
    }

    [Fact]
    public void The_body_is_cut_to_its_cap()
    {
        var page = new FakeBlockSource("contentPage").With("blocks", Blocks(
            new FakeBlockSource("richTextBlock").With("text", new HtmlString("<p>" + string.Concat(Enumerable.Repeat("word ", 1_000)) + "</p>")),
            new FakeBlockSource("richTextBlock").With("text", new HtmlString("<p>after the cap</p>"))));

        var body = PageText.Body(page, 100);

        body.Length.ShouldBe(100);
        body.ShouldNotContain("after");
    }

    [Theory]
    [InlineData("A summary.", "A bio.", "Meta.", "A summary.")]
    [InlineData(null, "A bio.", "Meta.", "A bio.")]
    [InlineData(" ", null, "Meta.", "Meta.")]
    [InlineData(null, null, null, null)]
    public void The_summary_is_the_first_of_summary_short_bio_and_meta_description(string? summary, string? bio, string? meta, string? expected)
    {
        var page = new FakeBlockSource("page");
        if (summary is not null)
        {
            page.With("summary", summary);
        }

        if (bio is not null)
        {
            page.With("shortBio", bio);
        }

        if (meta is not null)
        {
            page.With("metaDescription", meta);
        }

        PageText.Summary(page).ShouldBe(expected);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("Short.", "Short.")]
    [InlineData("one two three four", "one two…")]
    public void The_excerpt_is_cut_at_a_word(string body, string? expected) => PageText.Excerpt(body, 10).ShouldBe(expected);

    [Fact]
    public void A_searchable_page_gets_its_flag_ancestors_and_words()
    {
        var result = new Dictionary<string, IEnumerable<object>>();
        var values = new Dictionary<string, IReadOnlyList<object>> { ["path"] = ["-1,1050,1100"] };

        ContentIndexFields.AddSearch(result, values, new SearchDocument("Łódź office", "A summary, a SUMMARY.", "Body text body"));

        result[SearchFields.SearchableField].ShouldBe(["1"]);
        result[ArticleFields.AncestorField].ShouldBe(["1050", "1100"]);
        result[SearchFields.TitleField].ShouldBe(["lodz", "office"]);
        result[SearchFields.SummaryField].ShouldBe(["a", "summary"]);
        result[SearchFields.TextField].ShouldBe(["body", "text"]);
    }

    [Fact]
    public void A_page_that_is_not_searchable_gets_no_search_field()
    {
        var result = new Dictionary<string, IEnumerable<object>>();

        ContentIndexFields.AddSearch(result, new Dictionary<string, IReadOnlyList<object>> { ["path"] = ["-1,1050"] }, null);

        result.ShouldBeEmpty();
    }

    private static List<IBlockSource> Blocks(params IBlockSource[] blocks) => [.. blocks];
}
