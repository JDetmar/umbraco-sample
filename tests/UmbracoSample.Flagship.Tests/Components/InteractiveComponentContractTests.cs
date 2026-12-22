using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// Contract tests for the accordion, tabs and in-page navigation (TST-05, ES-001). Empty accordions and tabs are covered
/// in <see cref="ComponentContractTests"/>; an empty in-page navigation is a valid block whose links come from the page.
/// </summary>
public sealed class InteractiveComponentContractTests
{
    private const string Markup = "<p>Some <strong>text</strong> &amp; more.</p>";

    [Fact]
    public void Accordion_minimal_has_level_two_summaries_and_lets_several_open()
    {
        var key = Guid.NewGuid();
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.AccordionAlias) { Key = key }.With("items", Blocks(Item("Question", Markup))))
            .ShouldBeOfType<AccordionModel>();

        model.ShouldSatisfyAllConditions(
            m => m.BlockKey.ShouldBe(key),
            m => m.Heading.ShouldBeNull(),
            m => m.ItemHeadingLevel.ShouldBe(2),
            m => m.Faq.ShouldBeFalse(),
            m => m.SingleOpen.ShouldBeFalse(),
            m => m.GroupName.ShouldBeNull(),
            m => m.Items.ShouldHaveSingleItem().Summary.ShouldBe("Question"));
    }

    [Fact]
    public void Accordion_maximal_is_an_faq_with_one_item_open_at_a_time()
    {
        var key = Guid.NewGuid();
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.AccordionAlias) { Key = key }
                .With("heading", " Questions ").With("faqMode", true).With("singleOpen", true)
                .With("items", Blocks(Item(" First? ", Markup), Item(" ", Markup), Item("Empty answer", "<p></p>"), Item("Second?", Markup))))
            .ShouldBeOfType<AccordionModel>();

        model.Heading.ShouldBe("Questions");
        model.ItemHeadingLevel.ShouldBe(3);
        model.Faq.ShouldBeTrue();
        model.GroupName.ShouldBe($"a-{key:N}");
        model.Items.Select(item => item.Summary).ShouldBe(["First?", "Second?"]);
    }

    [Fact]
    public void Inline_formatting_leaves_no_stray_space_before_punctuation() =>
        new AccordionItemModel("Q", new Microsoft.AspNetCore.Html.HtmlString("<p>It is <strong>synthetic</strong>, written <em>for</em> tests.</p>")).PlainText
            .ShouldBe("It is synthetic, written for tests.");

    [Fact]
    public void An_answer_is_read_as_plain_text_for_structured_data() =>
        new AccordionItemModel("Q", new Microsoft.AspNetCore.Html.HtmlString("<p>Some <strong>text</strong> &amp;\n more.</p><ul><li>One</li><li>Two</li></ul>")).PlainText
            .ShouldBe("Some text & more. One Two");

    [Fact]
    public void Tabs_minimal_have_level_two_panel_headings_and_stable_panel_ids()
    {
        var key = Guid.Parse("0123456789abcdef0123456789abcdef");
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.TabsAlias) { Key = key }.With("tabs", Blocks(Tab("One", Markup), Tab("Two", Markup))))
            .ShouldBeOfType<TabsModel>();

        model.Heading.ShouldBeNull();
        model.PanelHeadingLevel.ShouldBe(2);
        model.HasTabList.ShouldBeTrue();
        model.Tabs.Select(tab => tab.Label).ShouldBe(["One", "Two"]);
        model.PanelId(0).ShouldBe("tab-01234567-1");
        model.PanelId(1).ShouldBe("tab-01234567-2");
    }

    [Fact]
    public void A_single_tab_has_no_tab_list()
    {
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.TabsAlias).With("tabs", Blocks(Tab("Only", Markup), Tab("Empty", "<p></p>"))))
            .ShouldBeOfType<TabsModel>();

        model.Tabs.ShouldHaveSingleItem();
        model.HasTabList.ShouldBeFalse();
    }

    [Fact]
    public void Tabs_maximal_skip_tabs_without_a_label_or_text()
    {
        var model = ComponentMapper.Map(new FakeBlockSource(ComponentMapper.TabsAlias)
                .With("heading", "Tabs").With("tabs", Blocks(Tab("One", Markup), Tab(" ", Markup), Tab("Blank", "<p>&nbsp;</p>"), Tab("Two", Markup), new FakeBlockSource(ComponentMapper.AccordionItemAlias).With("label", "Wrong type").With("text", Markup))))
            .ShouldBeOfType<TabsModel>();

        model.PanelHeadingLevel.ShouldBe(3);
        model.Tabs.Select(tab => tab.Label).ShouldBe(["One", "Two"]);
    }

    [Fact]
    public void An_accordion_item_drops_empty_paragraphs_at_either_end_of_its_text() =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.AccordionAlias).With("items", Blocks(Item("Question", "<p></p><p>Text</p><ul><li>Item</li></ul><p>&nbsp;</p>"))))
            .ShouldBeOfType<AccordionModel>().Items.ShouldHaveSingleItem().Html.ToString().ShouldBe("<p>Text</p><ul><li>Item</li></ul>");

    [Fact]
    public void A_tab_drops_empty_paragraphs_at_either_end_of_its_text() =>
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.TabsAlias).With("tabs", Blocks(Tab("Only", "<p></p><p>Text</p><ul><li>Item</li></ul><p>&nbsp;</p>"))))
            .ShouldBeOfType<TabsModel>().Tabs.ShouldHaveSingleItem().Html.ToString().ShouldBe("<p>Text</p><ul><li>Item</li></ul>");

    [Fact]
    public void In_page_navigation_maps_with_its_title_or_none()
    {
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.InPageNavAlias)).ShouldBeOfType<InPageNavModel>().Title.ShouldBeNull("the view supplies the default label");
        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.InPageNavAlias).With("title", " Contents ")).ShouldBeOfType<InPageNavModel>().Title.ShouldBe("Contents");
    }

    [Fact]
    public void In_page_navigation_links_to_every_other_visible_heading_in_order()
    {
        var nav = new InPageNavModel(Guid.NewGuid(), null, []);
        var cta = new CtaModel("Get started", null, new LinkModel("Go", "/", false));
        var quote = new QuoteModel("Words", "Person", null);
        var grid = new CardGridModel(null, [new CardModel("Card", null, null)]);
        var hidden = new LogoStripModel("Partners", HideHeading: true, []);
        var figures = new KeyFiguresModel("Get started", [new KeyFigureModel("1", "one")]);

        var body = PageBody.Arrange([nav, cta, quote, grid, hidden, figures], out _);

        body.Components[0].ShouldBeOfType<InPageNavModel>().Links.ShouldBe([
            new InPageLink("Get started", "section-get-started"),
            new InPageLink("Get started", "section-get-started-2"),
        ]);
        body.AnchorFor(cta).ShouldBe("section-get-started");
        body.AnchorFor(figures).ShouldBe("section-get-started-2");
        body.AnchorFor(quote).ShouldBeNull("a quote has no heading");
        body.AnchorFor(grid).ShouldBeNull("a grid without a heading is not a target");
        body.AnchorFor(hidden).ShouldBeNull("a heading hidden on screen is not a target");
    }

    [Fact]
    public void In_page_navigation_with_fewer_than_two_targets_is_left_out_and_no_ids_are_added()
    {
        var cta = new CtaModel("Only heading", null, new LinkModel("Go", "/", false));

        var body = PageBody.Arrange([new InPageNavModel(Guid.NewGuid(), null, []), cta], out _);

        body.Components.ShouldBe([cta]);
        body.AnchorFor(cta).ShouldBeNull();
    }

    [Fact]
    public void Without_an_in_page_navigation_headings_get_no_ids()
    {
        var cta = new CtaModel("Heading", null, new LinkModel("Go", "/", false));
        var steps = new StepsModel("Steps", [new StepModel("One", null)]);

        PageBody.Arrange([cta, steps], out _).Anchors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Get started", "section-get-started")]
    [InlineData("  What's new? (2026) ", "section-what-s-new-2026")]
    [InlineData("Café crème", "section-cafe-creme")]
    [InlineData("!!!", "section-heading")]
    [InlineData("Main", "section-main")]
    public void Heading_ids_are_readable_and_prefixed(string heading, string id) => Anchor.Slug(heading).ShouldBe(id);

    private static FakeBlockSource Item(string summary, string html) =>
        new FakeBlockSource(ComponentMapper.AccordionItemAlias).With("summary", summary).With("text", html);

    private static FakeBlockSource Tab(string label, string html) =>
        new FakeBlockSource(ComponentMapper.TabAlias).With("label", label).With("text", html);

    private static List<IBlockSource> Blocks(params IBlockSource[] blocks) => [.. blocks];
}
