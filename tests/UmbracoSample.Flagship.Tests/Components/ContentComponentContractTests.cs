using System.Xml.Linq;
using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Domain.Media;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// Contract tests for the page header, media and text, image, quote, key figures, callout and link list components with
/// minimal and maximal content (TST-05, ES-001); empty blocks are covered in <see cref="ComponentContractTests"/>.
/// The same states are on the seed pages /fixture-minimal/ and /fixture-maximal/, rendered by the integration tests.
/// </summary>
public sealed class ContentComponentContractTests
{
    private static readonly LinkModel SomeLink = new("Read more", "/about/", OpensInNewTab: false);
    private static readonly LinkModel OtherLink = new("Elsewhere", "https://example.com/", OpensInNewTab: true);
    private static readonly ImageModel SomeImage = new("/media/image.jpg?width=1600", "A described image");
    private const string Markup = "<p>Some <strong>text</strong>.</p>";

    private static readonly ImageModel Photograph = new("/media/photo.png?width=1600", "A described photograph", 1600, 900, "/media/photo.png?width=400 400w");
    private static readonly PickedVideo Clip = new("/media/clip.mp4", "mp4", 1000);

    [Fact]
    public void Page_header_minimal_is_the_panel_around_the_title_alone()
    {
        var header = Map(ComponentMapper.PageHeaderAlias).ShouldBeOfType<PageHeaderModel>();

        header.ShouldBe(new PageHeaderModel(null, null, null));
        header.Layout.ShouldBe(PageHeaderLayout.Panel);
        header.Image.ShouldBeNull();
        header.HideTitle.ShouldBeFalse();
        header.SetAside.ShouldBe(PageHeaderSetAside.None);
    }

    [Fact]
    public void Page_header_maximal_carries_every_panel_field() =>
        Map(ComponentMapper.PageHeaderAlias, ("eyebrow", " Section "), ("intro", "  Intro  "), ("link", SomeLink))
            .ShouldBe(new PageHeaderModel("Section", "Intro", SomeLink));

    [Theory]
    [InlineData(" ")]
    [InlineData("")]
    public void Page_header_without_an_intro_still_renders(string intro) =>
        Map(ComponentMapper.PageHeaderAlias, ("eyebrow", "Section"), ("intro", intro), ("link", SomeLink))
            .ShouldBe(new PageHeaderModel("Section", null, SomeLink));

    [Theory]
    [InlineData(null, PageHeaderLayout.Panel)]
    [InlineData("", PageHeaderLayout.Panel)]
    [InlineData("Panel", PageHeaderLayout.Panel)]
    [InlineData("Title on image, start", PageHeaderLayout.ImageStart)]
    [InlineData(" title on image, START ", PageHeaderLayout.ImageStart)]
    [InlineData("Title on image, centred", PageHeaderLayout.ImageCentred)]
    [InlineData("Title on image, centered", PageHeaderLayout.Panel)]
    [InlineData("Title on image", PageHeaderLayout.Panel)]
    [InlineData("Sideways", PageHeaderLayout.Panel)]
    public void Page_header_reads_its_layout_and_falls_back_to_the_panel(string? stored, PageHeaderLayout layout) =>
        ComponentMapper.LayoutOf(stored).ShouldBe(layout);

    [Theory]
    [InlineData("Title on image, start", PageHeaderLayout.ImageStart)]
    [InlineData("Title on image, centred", PageHeaderLayout.ImageCentred)]
    public void Page_header_on_an_image_carries_the_image(string stored, PageHeaderLayout layout)
    {
        var block = new FakeBlockSource(ComponentMapper.PageHeaderAlias).With("layout", stored).With("image", Photograph).With("intro", "Intro");

        var header = ComponentMapper.Map(block).ShouldBeOfType<PageHeaderModel>();

        header.Layout.ShouldBe(layout);
        header.Image.ShouldBe(Photograph);
        header.Intro.ShouldBe("Intro");
        header.SetAside.ShouldBe(PageHeaderSetAside.None);
        block.RequestedWidths["image"].ShouldBe(1600);
        block.RequestedSrcSetWidths["image"].ShouldBe([400, 800, 1200, 1600]);
    }

    /// <summary>The fake returns no image for one without alt text, as the published source does.</summary>
    [Theory]
    [InlineData("Title on image, start")]
    [InlineData("Title on image, centred")]
    public void Page_header_on_an_image_without_a_usable_image_is_the_panel(string stored)
    {
        var header = Map(ComponentMapper.PageHeaderAlias, ("layout", stored), ("intro", "Intro")).ShouldBeOfType<PageHeaderModel>();

        header.Layout.ShouldBe(PageHeaderLayout.Panel);
        header.Image.ShouldBeNull();
        header.Intro.ShouldBe("Intro");
        header.SetAside.ShouldBe(PageHeaderSetAside.Layout);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Panel")]
    [InlineData("Sideways")]
    public void Page_header_panel_sets_its_image_aside(string? stored)
    {
        var header = Map(ComponentMapper.PageHeaderAlias, ("layout", stored ?? string.Empty), ("image", Photograph)).ShouldBeOfType<PageHeaderModel>();

        header.Layout.ShouldBe(PageHeaderLayout.Panel);
        header.Image.ShouldBeNull();
        header.SetAside.ShouldBe(PageHeaderSetAside.Image);
    }

    [Fact]
    public void Page_header_panel_without_an_image_sets_nothing_aside() =>
        Map(ComponentMapper.PageHeaderAlias, ("layout", "Panel"), ("intro", "Intro")).ShouldBeOfType<PageHeaderModel>()
            .SetAside.ShouldBe(PageHeaderSetAside.None);

    [Theory]
    [InlineData("Title on image, start")]
    [InlineData("Title on image, centred")]
    public void Page_header_hides_its_title_only_on_an_image(string stored)
    {
        var header = Map(ComponentMapper.PageHeaderAlias, ("layout", stored), ("image", Photograph), ("hideTitle", true)).ShouldBeOfType<PageHeaderModel>();

        header.HideTitle.ShouldBeTrue();
        header.Image.ShouldBe(Photograph);
        header.SetAside.ShouldBe(PageHeaderSetAside.None);
    }

    [Theory]
    [InlineData("Panel", true, PageHeaderSetAside.HideTitle | PageHeaderSetAside.Image)]
    [InlineData("Panel", false, PageHeaderSetAside.HideTitle)]
    [InlineData("Title on image, start", false, PageHeaderSetAside.HideTitle | PageHeaderSetAside.Layout)]
    [InlineData("Title on image, centred", false, PageHeaderSetAside.HideTitle | PageHeaderSetAside.Layout)]
    public void Page_header_shows_a_title_it_cannot_hide(string stored, bool withImage, PageHeaderSetAside setAside)
    {
        var block = new FakeBlockSource(ComponentMapper.PageHeaderAlias).With("layout", stored).With("hideTitle", true);
        if (withImage)
        {
            block.With("image", Photograph);
        }

        var header = ComponentMapper.Map(block).ShouldBeOfType<PageHeaderModel>();

        header.HideTitle.ShouldBeFalse();
        header.Layout.ShouldBe(PageHeaderLayout.Panel);
        header.Image.ShouldBeNull();
        header.SetAside.ShouldBe(setAside);
    }

    [Theory]
    [InlineData("Title on image, start", false)]
    [InlineData("Title on image, centred", false)]
    [InlineData("Title on image, centred", true)]
    public void Page_header_on_an_image_carries_its_video(string stored, bool hideTitle)
    {
        var header = Map(ComponentMapper.PageHeaderAlias, ("layout", stored), ("image", Photograph), ("backgroundVideo", Clip), ("hideTitle", hideTitle)).ShouldBeOfType<PageHeaderModel>();

        header.Video.ShouldBe("/media/clip.mp4");
        header.Image.ShouldBe(Photograph);
        header.HideTitle.ShouldBe(hideTitle);
        header.SetAside.ShouldBe(PageHeaderSetAside.None);
    }

    [Theory]
    [InlineData("Panel", false, PageHeaderSetAside.Video)]
    [InlineData("Panel", true, PageHeaderSetAside.Video | PageHeaderSetAside.Image)]
    [InlineData("Title on image, start", false, PageHeaderSetAside.Video | PageHeaderSetAside.Layout)]
    public void Page_header_without_an_image_to_play_over_sets_its_video_aside(string stored, bool withImage, PageHeaderSetAside setAside)
    {
        var block = new FakeBlockSource(ComponentMapper.PageHeaderAlias).With("layout", stored).With("backgroundVideo", Clip);
        if (withImage)
        {
            block.With("image", Photograph);
        }

        var header = ComponentMapper.Map(block).ShouldBeOfType<PageHeaderModel>();

        header.Layout.ShouldBe(PageHeaderLayout.Panel);
        header.Video.ShouldBeNull();
        header.SetAside.ShouldBe(setAside);
    }

    /// <summary>What the back office stored about the file decides; the first row is an item deleted or in the recycle bin.</summary>
    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData("", "mp4", 1000L, false)]
    [InlineData("/media/clip.webm", "webm", 1000L, false)]
    [InlineData("/media/clip", null, 1000L, false)]
    [InlineData("/media/clip.mp4", "mp4", null, false)]
    [InlineData("/media/clip.mp4", "mp4", 0L, false)]
    [InlineData("/media/clip.mp4", "mp4", VideoLimits.MaxBytes + 1L, false)]
    [InlineData("/media/clip.mp4", "mp4", (long)VideoLimits.MaxBytes, true)]
    [InlineData("/media/clip.MP4", "MP4", 1L, true)]
    public void Page_header_keeps_its_image_and_plays_only_a_stored_mp4_within_the_size_limit(string? url, string? extension, long? bytes, bool plays)
    {
        var header = Map(ComponentMapper.PageHeaderAlias, ("layout", "Title on image, start"), ("image", Photograph), ("backgroundVideo", new PickedVideo(url, extension, bytes)))
            .ShouldBeOfType<PageHeaderModel>();

        header.Layout.ShouldBe(PageHeaderLayout.ImageStart);
        header.Image.ShouldBe(Photograph);
        header.Video.ShouldBe(plays ? url : null);
        header.SetAside.ShouldBe(plays ? PageHeaderSetAside.None : PageHeaderSetAside.Video);
    }

    /// <summary>The field's help is the only place an editor meets the limits before an upload is refused.</summary>
    [Fact]
    public void The_background_video_help_text_states_the_limits()
    {
        var type = XDocument.Load(Path.Join(RepositoryRoot(), "src", "UmbracoSample.Schema", "uSync", "Root", "ContentTypes", "pageheaderblock.config"));

        var help = type.Descendants("GenericProperty").Single(property => property.Element("Alias")?.Value == "backgroundVideo").Element("Description")!.Value;

        help.ShouldContain($"at most {VideoLimits.MaxBytes / 1024 / 1024} MB, {VideoLimits.MaxSeconds} seconds and {VideoLimits.MaxWidth} × {VideoLimits.MaxHeight}, with no sound and no location metadata");
    }

    [Fact]
    public void Media_and_text_minimal_puts_the_image_on_the_left()
    {
        var model = Map(ComponentMapper.MediaTextAlias, ("image", SomeImage), ("heading", "Heading"), ("text", Markup)).ShouldBeOfType<MediaTextModel>();

        model.Image.ShouldBe(SomeImage);
        model.ImageOnRight.ShouldBeFalse();
        model.Heading.ShouldBe("Heading");
        model.Html.ToString().ShouldBe(Markup);
        model.Link.ShouldBeNull();
    }

    [Theory]
    [InlineData("Right", true)]
    [InlineData(" right ", true)]
    [InlineData("Left", false)]
    [InlineData("Sideways", false)]
    public void Media_and_text_reads_the_image_position(string position, bool onRight) =>
        Map(ComponentMapper.MediaTextAlias, ("image", SomeImage), ("imagePosition", position), ("heading", "Heading"), ("text", Markup), ("link", SomeLink))
            .ShouldBeOfType<MediaTextModel>().ImageOnRight.ShouldBe(onRight);

    [Fact]
    public void Media_and_text_keeps_its_link() =>
        Map(ComponentMapper.MediaTextAlias, ("image", SomeImage), ("heading", "Heading"), ("text", Markup), ("link", SomeLink))
            .ShouldBeOfType<MediaTextModel>().Link.ShouldBe(SomeLink);

    [Fact]
    public void Media_and_text_without_a_usable_image_still_renders_its_text() =>
        Map(ComponentMapper.MediaTextAlias, ("heading", "Heading"), ("text", Markup)).ShouldBeOfType<MediaTextModel>().Image.ShouldBeNull();

    [Theory]
    [InlineData(" ", Markup)]
    [InlineData("Heading", "<p></p>")]
    public void Media_and_text_needs_a_heading_and_visible_text(string heading, string text) =>
        Map(ComponentMapper.MediaTextAlias, ("image", SomeImage), ("heading", heading), ("text", text)).ShouldBeNull();

    [Fact]
    public void Image_minimal_has_only_the_image() =>
        Map(ComponentMapper.ImageAlias, ("image", SomeImage)).ShouldBe(new FigureModel(SomeImage, null, null));

    [Fact]
    public void Image_maximal_carries_caption_and_credit() =>
        Map(ComponentMapper.ImageAlias, ("image", SomeImage), ("caption", " Caption "), ("credit", " Studio "))
            .ShouldBe(new FigureModel(SomeImage, "Caption", "Studio"));

    [Fact]
    public void Image_without_a_usable_image_is_not_rendered_even_with_a_caption() =>
        Map(ComponentMapper.ImageAlias, ("caption", "Caption"), ("credit", "Studio")).ShouldBeNull();

    [Theory]
    [InlineData(ComponentMapper.ImageAlias)]
    [InlineData(ComponentMapper.HeroAlias)]
    [InlineData(ComponentMapper.MediaTextAlias)]
    public void Block_images_are_requested_at_1600_and_offer_the_smaller_widths(string alias)
    {
        // The image block spans the page's column, at most 1184 px wide, so a common desktop screen needs 1200, not
        // 1600; the hero's and media and text's image takes half of it from 48rem and the whole of it on a phone.
        var source = new FakeBlockSource(alias).With("image", SomeImage).With("heading", "Heading").With("text", Markup);

        ComponentMapper.Map(source).ShouldNotBeNull();

        source.RequestedWidths["image"].ShouldBe(1600);
        source.RequestedSrcSetWidths["image"].ShouldBe([400, 800, 1200]);
    }

    [Fact]
    public void Every_content_image_offers_the_same_smaller_widths() =>
        ImageModel.CandidateWidths.ShouldBe([400, 800, 1200]);

    [Fact]
    public void Each_image_has_the_sizes_of_its_stylesheet()
    {
        // Literal values, so that a change to one is deliberate and the views' sizes stay in step with the stylesheets.
        ImageModel.ColumnSizes.ShouldBe("(min-width: 76rem) 74rem, 100vw");
        ImageModel.HalfColumnSizes.ShouldBe("(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw");
        ImageModel.CardSizes.ShouldBe("(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw");
        ImageModel.PersonCardSizes.ShouldBe("(min-width: 76rem) 18rem, (min-width: 34rem) 50vw, 100vw");
        ImageModel.ArticleSizes.ShouldBe("(min-width: 50rem) 50rem, 100vw");
        ImageModel.PortraitSizes.ShouldBe("12rem");
    }

    [Fact]
    public void Quote_minimal_and_maximal()
    {
        Map(ComponentMapper.QuoteAlias, ("quote", " Words "), ("name", " Person ")).ShouldBe(new QuoteModel("Words", "Person", null));
        Map(ComponentMapper.QuoteAlias, ("quote", "Words"), ("name", "Person"), ("role", " Role ")).ShouldBe(new QuoteModel("Words", "Person", "Role"));
    }

    [Theory]
    [InlineData("Words", " ")]
    [InlineData(" ", "Person")]
    public void Quote_needs_words_and_a_name(string quote, string name) =>
        Map(ComponentMapper.QuoteAlias, ("quote", quote), ("name", name), ("role", "Role")).ShouldBeNull();

    [Fact]
    public void Key_figures_minimal_has_no_heading()
    {
        var model = Map(ComponentMapper.KeyFiguresAlias, ("figures", Figures(Figure("1", "one"), Figure("2", "two")))).ShouldBeOfType<KeyFiguresModel>();

        model.Heading.ShouldBeNull();
        model.Figures.ShouldBe([new KeyFigureModel("1", "one"), new KeyFigureModel("2", "two")]);
    }

    [Fact]
    public void Key_figures_skip_figures_missing_a_value_or_label_and_other_types()
    {
        var model = Map(ComponentMapper.KeyFiguresAlias, ("heading", " Figures "), ("figures", Figures(
                Figure(" 40% ", " of pages "),
                Figure("7", " "),
                Figure(" ", "no value"),
                new FakeBlockSource(ComponentMapper.CardAlias).With("value", "9").With("label", "wrong type"))))
            .ShouldBeOfType<KeyFiguresModel>();

        model.Heading.ShouldBe("Figures");
        model.Figures.ShouldBe([new KeyFigureModel("40%", "of pages")]);
    }

    [Fact]
    public void Media_and_text_drops_empty_paragraphs_at_either_end_of_its_text() =>
        Map(ComponentMapper.MediaTextAlias, ("image", SomeImage), ("heading", "Heading"), ("text", "<p></p><p>Text</p><ul><li>Item</li></ul><p>&nbsp;</p>"))
            .ShouldBeOfType<MediaTextModel>().Html.ToString().ShouldBe("<p>Text</p><ul><li>Item</li></ul>");

    [Fact]
    public void Key_figures_with_no_usable_figure_are_not_rendered() =>
        Map(ComponentMapper.KeyFiguresAlias, ("heading", "Figures"), ("figures", Figures(Figure("7", "")))).ShouldBeNull();

    [Fact]
    public void Callout_minimal_is_information_without_a_heading()
    {
        var model = Map(ComponentMapper.CalloutAlias, ("text", Markup)).ShouldBeOfType<CalloutModel>();

        model.Tone.ShouldBe(CalloutTone.Info);
        model.Heading.ShouldBeNull();
        model.Html.ToString().ShouldBe(Markup);
    }

    [Fact]
    public void Callout_maximal_carries_tone_and_heading()
    {
        var model = Map(ComponentMapper.CalloutAlias, ("tone", "Warning"), ("heading", " Careful "), ("text", Markup)).ShouldBeOfType<CalloutModel>();

        model.Tone.ShouldBe(CalloutTone.Warning);
        model.Heading.ShouldBe("Careful");
    }

    [Theory]
    [InlineData("Info", CalloutTone.Info)]
    [InlineData("note", CalloutTone.Note)]
    [InlineData(" Warning ", CalloutTone.Warning)]
    [InlineData("2", CalloutTone.Info)]
    [InlineData("Danger", CalloutTone.Info)]
    [InlineData(null, CalloutTone.Info)]
    public void Callout_tone_comes_only_from_the_fixed_list(string? tone, CalloutTone expected) =>
        ComponentMapper.ToneOf(tone).ShouldBe(expected);

    [Fact]
    public void Callout_drops_empty_paragraphs_at_either_end_of_its_text() =>
        Map(ComponentMapper.CalloutAlias, ("text", "<p></p><p>Text</p><ul><li>Item</li></ul><p>&nbsp;</p>"))
            .ShouldBeOfType<CalloutModel>().Html.ToString().ShouldBe("<p>Text</p><ul><li>Item</li></ul>");

    [Fact]
    public void Callout_without_visible_text_is_not_rendered() =>
        Map(ComponentMapper.CalloutAlias, ("tone", "Warning"), ("heading", "Careful"), ("text", "<p>&nbsp;</p>")).ShouldBeNull();

    [Fact]
    public void Link_list_minimal_and_maximal()
    {
        Map(ComponentMapper.LinkListAlias, ("heading", " Areas "), ("links", Links(SomeLink)))
            .ShouldBeOfType<LinkListModel>().ShouldSatisfyAllConditions(
                model => model.Heading.ShouldBe("Areas"),
                model => model.Intro.ShouldBeNull(),
                model => model.Links.ShouldBe([SomeLink]));

        Map(ComponentMapper.LinkListAlias, ("heading", "Areas"), ("intro", " Intro "), ("links", Links(SomeLink, OtherLink)))
            .ShouldBeOfType<LinkListModel>().ShouldSatisfyAllConditions(
                model => model.Intro.ShouldBe("Intro"),
                model => model.Links.ShouldBe([SomeLink, OtherLink]));
    }

    [Fact]
    public void Link_list_needs_a_heading_and_a_link()
    {
        Map(ComponentMapper.LinkListAlias, ("heading", "Areas"), ("links", Links())).ShouldBeNull();
        Map(ComponentMapper.LinkListAlias, ("heading", " "), ("links", Links(SomeLink))).ShouldBeNull();
    }

    [Fact]
    public void A_leading_page_header_is_taken_out_to_hold_the_title()
    {
        var header = new PageHeaderModel(null, "Intro", null);
        var quote = new QuoteModel("Words", "Person", null);

        var body = PageBody.Arrange([header, quote], out var misplaced);

        body.Header.ShouldBe(header);
        body.Components.ShouldBe([quote]);
        misplaced.ShouldBe(0);
    }

    [Fact]
    public void A_page_header_that_is_not_first_is_left_out_and_counted()
    {
        var quote = new QuoteModel("Words", "Person", null);

        var body = PageBody.Arrange([quote, new PageHeaderModel(null, "Late", null), new PageHeaderModel(null, "Later", null)], out var misplaced);

        body.Header.ShouldBeNull();
        body.Components.ShouldBe([quote]);
        misplaced.ShouldBe(2);
    }

    [Fact]
    public void A_page_header_after_a_block_that_does_not_render_is_not_moved_up()
    {
        var quote = new QuoteModel("Words", "Person", null);

        var body = PageBody.Arrange([null, new PageHeaderModel(null, "Second", null), quote], out var misplaced);

        body.Header.ShouldBeNull("the editor's first block was not the page header");
        body.Components.ShouldBe([quote]);
        misplaced.ShouldBe(1);
    }

    [Fact]
    public void Blocks_that_do_not_render_are_left_out_of_the_body() =>
        PageBody.Arrange([new PageHeaderModel(null, "Intro", null), null, new QuoteModel("Words", "Person", null)], out _)
            .Components.ShouldBe([new QuoteModel("Words", "Person", null)]);

    [Fact]
    public void Each_line_of_a_quote_is_a_paragraph() =>
        new QuoteModel("First line.\r\n\r\n  Second line. \nThird line.\n", "Person", null).Paragraphs
            .ShouldBe(["First line.", "Second line.", "Third line."]);

    [Fact]
    public void A_page_with_no_components_has_no_header()
    {
        var body = PageBody.Arrange([], out var misplaced);

        body.Header.ShouldBeNull();
        body.Components.ShouldBeEmpty();
        misplaced.ShouldBe(0);
    }

    private static IComponentModel? Map(string alias, params (string Alias, object Value)[] values)
    {
        var block = new FakeBlockSource(alias);
        foreach (var (property, value) in values)
        {
            block.With(property, value);
        }

        return ComponentMapper.Map(block);
    }

    private static FakeBlockSource Figure(string value, string label) =>
        new FakeBlockSource(ComponentMapper.KeyFigureAlias).With("value", value).With("label", label);

    private static List<IBlockSource> Figures(params IBlockSource[] figures) => [.. figures];

    private static List<LinkModel> Links(params LinkModel[] links) => [.. links];

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find UmbracoSample.slnx above the test output.");
    }
}
