using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Components.Articles;
using UmbracoSample.Components.Offerings;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// The sections a service or industry page renders after its blocks: their fixed order, their headings and which are
/// left out, for empty, minimal and maximal content (TST-05). The page tiles and their sources come from published
/// content and the index, so the integration tests cover them on the fixtures.
/// </summary>
public sealed class OfferingContractTests
{
    private static readonly PageCard Service = new(Guid.NewGuid(), "Risk advisory", "/expertise/risk-advisory/", "A summary.", null);
    private static readonly PageCard Industry = new(Guid.NewGuid(), "Manufacturing", "/expertise/manufacturing/", null, null);
    private static readonly ContactModel Contact = new("Sam Sample", "Chief Operating Officer", null, null, "/people/sam-sample/");
    private static readonly ArticleSummary Insight = new(1, Guid.NewGuid(), "An insight", "/insights/one/", "Insight", new DateOnly(2026, 9, 15), "A summary.", null, []);

    [Fact]
    public void A_page_with_nothing_picked_and_no_insights_adds_no_section() =>
        OfferingSections.Arrange([], [], [], []).ShouldBeEmpty();

    [Fact]
    public void Each_section_renders_on_its_own_when_only_it_has_something_to_show()
    {
        OfferingSections.Arrange([], [], [], [Insight]).ShouldHaveSingleItem().ShouldBeOfType<ContentListModel>().Heading.ShouldBe("Related insights");
        OfferingSections.Arrange([], [], [Contact], []).ShouldHaveSingleItem().ShouldBeOfType<KeyContactsModel>().Heading.ShouldBe("Key contacts");
        OfferingSections.Arrange([], [Industry], [], []).ShouldHaveSingleItem().ShouldBeOfType<PageGridModel>().Heading.ShouldBe("Related industries");
        OfferingSections.Arrange([Service], [], [], []).ShouldHaveSingleItem().ShouldBeOfType<PageGridModel>().Heading.ShouldBe("Related services");
    }

    [Fact]
    public void Every_section_renders_in_the_fixed_order()
    {
        var sections = OfferingSections.Arrange([Service], [Industry], [Contact], [Insight]);

        sections.Select(section => section.ViewName).ShouldBe(["PageGrid", "PageGrid", "KeyContacts", "ContentList"]);
        sections.OfType<PageGridModel>().Select(grid => grid.Heading).ShouldBe(["Related services", "Related industries"]);
        sections.OfType<PageGridModel>().ShouldAllBe(grid => grid.CardHeadingLevel == 3);
        sections.OfType<KeyContactsModel>().Single().Contacts.ShouldBe([Contact]);

        var insights = sections.OfType<ContentListModel>().Single();
        insights.Cards.ShouldBeTrue("related insights reuse the content list's cards");
        insights.Items.ShouldBe([Insight]);
    }

    [Fact]
    public void A_grid_without_a_heading_puts_its_tile_titles_at_level_two()
    {
        new PageGridModel(null, [Service]).CardHeadingLevel.ShouldBe(2);
        new PageGridModel("Services and industries", [Service]).CardHeadingLevel.ShouldBe(3);
    }

    [Fact]
    public void Indexing_an_article_adds_each_picked_service_and_industry()
    {
        var service = Guid.NewGuid();
        var industry = Guid.NewGuid();

        var fields = ContentIndexFields.Transform(new Dictionary<string, IReadOnlyList<object>>
        {
            ["services"] = [$"umb://document/{service:N}"],
            ["industries"] = [$"umb://document/{industry:N},umb://document/{service:N}"],
        });

        fields[ArticleFields.PageField].ShouldBe([service.ToString("N"), industry.ToString("N")], "each page once");
    }

    [Fact]
    public void Indexing_an_article_that_picks_no_page_adds_no_page_field() =>
        ContentIndexFields.Transform(new Dictionary<string, IReadOnlyList<object>> { ["services"] = [""] })
            .ShouldNotContainKey(ArticleFields.PageField);
}
