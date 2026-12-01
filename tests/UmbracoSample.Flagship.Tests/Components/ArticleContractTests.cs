using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Components.Articles;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// The content list mapping, the article type list and the article index fields (TST-05, ES-001). Article cards, pages
/// and listings are built from published content and the index, so the integration tests cover them on the fixtures.
/// </summary>
public sealed class ArticleContractTests
{
    [Fact]
    public void Content_list_minimal_is_the_latest_three_as_cards()
    {
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias).With("heading", " News ")).ShouldBeOfType<ContentListModel>();

        model.ShouldBe(model with { Heading = "News", Source = ContentListSource.Latest, TypeSlug = null, Topic = null, Cards = true, Count = 3 });
        model.PickedKeys.ShouldBeEmpty();
        model.Items.ShouldBeEmpty("items come from the index when the page renders");
    }

    [Fact]
    public void Content_list_maximal_carries_every_choice()
    {
        var picked = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var topic = Guid.NewGuid();

        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias)
                .With("heading", "Picked").With("source", "Picked items").With("items", picked).With("articleType", "Case study")
                .With("topic", new List<Guid> { topic }).With("layout", "List").With("count", 12))
            .ShouldBeOfType<ContentListModel>();

        model.Source.ShouldBe(ContentListSource.Picked);
        model.PickedKeys.ShouldBe(picked);
        model.TypeSlug.ShouldBe("case-study");
        model.Topic.ShouldBe(topic);
        model.Cards.ShouldBeFalse();
        model.Count.ShouldBe(12);
    }

    [Fact]
    public void Picked_items_without_a_count_show_every_pick() =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias).With("heading", "H").With("source", "Picked items").With("count", 0))
            .ShouldBeOfType<ContentListModel>().Count.ShouldBe(ContentListModel.MaxCount);

    [Theory]
    [InlineData("Related to this page", ContentListSource.Related)]
    [InlineData("Latest articles", ContentListSource.Latest)]
    [InlineData("Something else", ContentListSource.Latest)]
    public void Content_list_source_comes_from_the_fixed_list(string source, ContentListSource expected) =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias).With("heading", "H").With("source", source))
            .ShouldBeOfType<ContentListModel>().Source.ShouldBe(expected);

    [Theory]
    [InlineData(0, ContentListModel.DefaultCount)]
    [InlineData(-5, ContentListModel.DefaultCount)]
    [InlineData(1, 1)]
    [InlineData(13, 12)]
    [InlineData(7, 7)]
    public void Content_list_count_is_one_to_twelve_and_empty_means_the_default(int count, int expected) =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias).With("heading", "H").With("count", count))
            .ShouldBeOfType<ContentListModel>().Count.ShouldBe(expected);

    [Fact]
    public void Content_list_without_a_heading_is_not_rendered() =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContentListAlias).With("heading", " ")).ShouldBeNull();

    [Theory]
    [InlineData("News release", "news-release")]
    [InlineData(" case study ", "case-study")]
    [InlineData("Video", "video")]
    [InlineData("Blog post", null)]
    [InlineData(null, null)]
    public void Article_types_map_labels_to_slugs(string? label, string? slug) => ArticleTypes.SlugOf(label).ShouldBe(slug);

    [Fact]
    public void Every_article_type_has_a_unique_slug_that_reads_back_as_its_label()
    {
        ArticleTypes.All.Select(type => type.Slug).Distinct().Count().ShouldBe(ArticleTypes.All.Count);
        foreach (var (label, slug) in ArticleTypes.All)
        {
            ArticleTypes.LabelOf(slug).ShouldBe(label);
        }

        ArticleTypes.LabelOf("unknown").ShouldBeNull();
    }

    [Fact]
    public void Indexing_adds_the_type_topics_date_year_and_ancestors()
    {
        var topicA = Guid.NewGuid();
        var topicB = Guid.NewGuid();
        var values = new Dictionary<string, IReadOnlyList<object>>
        {
            ["articleType"] = ["[\"News release\"]"],
            ["topics"] = [$"umb://document/{topicA:N},umb://document/{topicB:N}"],
            ["publishDate"] = [new DateTime(2025, 3, 14, 0, 0, 0, DateTimeKind.Utc)],
            ["path"] = ["-1,1050,1100,1234"],
            ["nodeName"] = ["Unchanged"],
        };

        var fields = ContentIndexFields.Transform(values);

        fields[ArticleFields.TypeField].ShouldBe(["news-release"]);
        fields[ArticleFields.TopicField].ShouldBe([topicA.ToString("N"), topicB.ToString("N")]);
        fields[ArticleFields.DateField].ShouldBe([new DateTime(2025, 3, 14, 0, 0, 0, DateTimeKind.Utc).Ticks]);
        fields[ArticleFields.YearField].ShouldBe(["2025"]);
        fields[ArticleFields.AncestorField].ShouldBe(["1050", "1100", "1234"], "-1 is the content root, not a node");
        fields["nodeName"].ShouldBe(["Unchanged"]);
    }

    [Fact]
    public void Indexing_leaves_out_fields_it_cannot_read()
    {
        var fields = ContentIndexFields.Transform(new Dictionary<string, IReadOnlyList<object>>
        {
            ["articleType"] = ["[\"Blog post\"]"],
            ["topics"] = ["not a key"],
            ["publishDate"] = ["not a date"],
            ["path"] = ["-1,abc"],
        });

        fields.ShouldNotContainKey(ArticleFields.TypeField);
        fields.ShouldNotContainKey(ArticleFields.TopicField);
        fields.ShouldNotContainKey(ArticleFields.DateField);
        fields.ShouldNotContainKey(ArticleFields.YearField);
        fields.ShouldNotContainKey(ArticleFields.AncestorField);
    }

    [Theory]
    [InlineData("[\"Insight\"]", "Insight")]
    [InlineData("Insight", "Insight")]
    [InlineData("  Webinar ", "Webinar")]
    public void A_dropdown_value_is_read_as_stored_json_or_plain_text(string raw, string expected) =>
        ContentIndexFields.DropdownValue(raw).ShouldBe(expected);

    [Theory]
    [InlineData("2025-03-14T00:00:00", 2025)]
    [InlineData("2026-11-02 09:30:00", 2026)]
    public void An_indexed_date_is_read_from_text(string text, int year) =>
        ContentIndexFields.Date(text)!.Value.Year.ShouldBe(year);

    [Fact]
    public void An_indexed_date_is_read_from_ticks_and_offsets()
    {
        var date = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

        ContentIndexFields.Date(date.Ticks).ShouldBe(date);
        ContentIndexFields.Date(new DateTimeOffset(date)).ShouldBe(date);
        ContentIndexFields.Date(-1L).ShouldBeNull();
        ContentIndexFields.Date(null).ShouldBeNull();
    }

    [Fact]
    public void Picker_keys_are_read_from_udis_and_guids_without_duplicates()
    {
        var key = Guid.NewGuid();

        ContentIndexFields.Keys($"umb://document/{key:N},{key},[\"{key:D}\"]").ShouldBe([key]);
        ContentIndexFields.Keys(null).ShouldBeEmpty();
    }
}
