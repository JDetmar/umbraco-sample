using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Components.Articles;
using UmbracoSample.Components.Offices;
using UmbracoSample.Components.People;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// The contact panel's office, the office index fields, the office search guard and the leadership layout (TST-05).
/// Bio, leadership, office and finder pages are built from published content and the index, so the integration tests
/// cover them on the fixtures.
/// </summary>
public sealed class PeopleAndOfficeContractTests
{
    [Fact]
    public void A_contact_panel_carries_its_picked_office_for_the_page_to_resolve()
    {
        var office = Guid.NewGuid();

        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContactPanelAlias).With("heading", "Visit us").With("office", new List<Guid> { office }))
            .ShouldBeOfType<ContactPanelModel>();

        model.OfficeKey.ShouldBe(office);
        model.Office.ShouldBeNull("the office is resolved from published content when the page renders");
    }

    [Fact]
    public void A_contact_panel_without_an_office_works_as_before() =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.ContactPanelAlias).With("heading", "Talk to us"))
            .ShouldBe(new ContactPanelModel("Talk to us", null, null, null));

    [Fact]
    public void Indexing_an_office_adds_its_region_place_tokens_and_ancestors()
    {
        var region = Guid.NewGuid();
        var fields = ContentIndexFields.TransformOffice(new Dictionary<string, IReadOnlyList<object>>
        {
            ["region"] = [$"umb://document/{region:N}"],
            ["city"] = ["Port Calloway"],
            ["postalCode"] = ["PC7 3DD"],
            ["path"] = ["-1,1050,1200,1234"],
        });

        fields[OfficeFields.RegionField].ShouldBe([region.ToString("N")]);
        fields[OfficeFields.PlaceField].ShouldBe(["port", "calloway", "pc7", "3dd", "pc73dd"]);
        fields[ArticleFields.AncestorField].ShouldBe(["1050", "1200", "1234"]);
    }

    [Fact]
    public void Indexing_an_office_without_a_region_or_place_adds_neither()
    {
        var fields = ContentIndexFields.TransformOffice(new Dictionary<string, IReadOnlyList<object>> { ["path"] = ["-1,1050"] });

        fields.ShouldNotContainKey(OfficeFields.RegionField);
        fields.ShouldNotContainKey(OfficeFields.PlaceField);
    }

    [Theory]
    [InlineData("northbridge", true)]
    [InlineData("nb1", true)]
    [InlineData("", false)]
    [InlineData("North", false)]
    [InlineData("nb*", false)]
    [InlineData("a b", false)]
    [InlineData("\"x\"", false)]
    public void Only_lower_case_letters_and_digits_reach_an_office_query(string token, bool safe) =>
        ExamineOfficeSearch.IsSafe(token).ShouldBe(safe);

    [Fact]
    public void A_token_longer_than_the_limit_is_not_safe() =>
        ExamineOfficeSearch.IsSafe(new string('a', Domain.Offices.OfficeFinderQuery.MaxTokenLength + 1)).ShouldBeFalse();

    [Fact]
    public void Leadership_with_two_groups_is_tabs_with_stable_panel_ids()
    {
        var page = Guid.Parse("0123456789abcdef0123456789abcdef");
        var model = new LeadershipModel(page, null, [new PeopleGroupModel("Executive team", []), new PeopleGroupModel("Board", [])]);

        model.AsTabs.ShouldBeTrue();
        model.PanelId(0).ShouldBe("tab-01234567-1");
        model.PanelId(1).ShouldBe("tab-01234567-2");
    }

    [Fact]
    public void Leadership_with_one_group_is_a_plain_list() =>
        new LeadershipModel(Guid.NewGuid(), null, [new PeopleGroupModel("Board", [])]).AsTabs.ShouldBeFalse();

    [Fact]
    public void A_full_bio_drops_empty_paragraphs_at_either_end_of_its_text() =>
        PeopleCatalog.FullBio(new FakeBlockSource(PeopleFields.PersonAlias).With("fullBio", "<p></p><p>Text</p><ul><li>Item</li></ul><p>&nbsp;</p>"))
            .ShouldNotBeNull().ToString().ShouldBe("<p>Text</p><ul><li>Item</li></ul>");

    [Fact]
    public void A_full_bio_of_only_empty_paragraphs_is_not_rendered() =>
        PeopleCatalog.FullBio(new FakeBlockSource(PeopleFields.PersonAlias).With("fullBio", "<p></p><p>&nbsp;</p>")).ShouldBeNull();
}
