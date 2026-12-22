using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// Contract tests for the feature list, steps, downloads, data table, contact panel, contact directory and logo strip
/// components with minimal and maximal content (TST-05, ES-001); empty blocks are covered in
/// <see cref="ComponentContractTests"/>. The same states are on /fixture-minimal/ and /fixture-maximal/.
/// </summary>
public sealed class ListAndContactComponentContractTests
{
    private static readonly LinkModel SomeLink = new("Read more", "/about/", OpensInNewTab: false);
    private static readonly ImageModel Logo = new("/media/logo.png?width=1600", "Sample Partner");
    private static readonly FileModel Pdf = new(new LinkModel("Report", "/media/report.pdf", false), "pdf", 1_572_864);

    [Fact]
    public void Feature_list_minimal_is_stacked_with_level_two_item_headings()
    {
        var model = Map(ComponentMapper.FeatureListAlias, ("items", Blocks(Feature("One"), Feature("Two")))).ShouldBeOfType<FeatureListModel>();

        model.Grid.ShouldBeFalse();
        model.Heading.ShouldBeNull();
        model.ItemHeadingLevel.ShouldBe(2, "without a list heading, item headings are level 2");
        model.Items.ShouldBe([new FeatureModel("One", null, null), new FeatureModel("Two", null, null)]);
    }

    [Fact]
    public void Feature_list_maximal_is_a_grid_with_level_three_item_headings()
    {
        var model = Map(ComponentMapper.FeatureListAlias,
                ("heading", " Features "), ("intro", " Intro "), ("layout", "Grid"),
                ("items", Blocks(Feature("One").With("text", " Text ").With("link", SomeLink), Feature(" "), new FakeBlockSource(ComponentMapper.StepAlias).With("heading", "Wrong type"))))
            .ShouldBeOfType<FeatureListModel>();

        model.ShouldSatisfyAllConditions(
            m => m.Heading.ShouldBe("Features"),
            m => m.Intro.ShouldBe("Intro"),
            m => m.Grid.ShouldBeTrue(),
            m => m.ItemHeadingLevel.ShouldBe(3),
            m => m.Items.ShouldBe([new FeatureModel("One", "Text", SomeLink)]));
    }

    [Theory]
    [InlineData("Stacked", false)]
    [InlineData(" grid ", true)]
    [InlineData("Mosaic", false)]
    public void Feature_list_layout_comes_from_the_fixed_list(string layout, bool grid) =>
        Map(ComponentMapper.FeatureListAlias, ("layout", layout), ("items", Blocks(Feature("One")))).ShouldBeOfType<FeatureListModel>().Grid.ShouldBe(grid);

    [Fact]
    public void Steps_keep_their_order_and_skip_untitled_steps()
    {
        var model = Map(ComponentMapper.StepsAlias, ("heading", "How"), ("steps", Blocks(Step("First").With("text", " Do this. "), Step(" "), Step("Second")))).ShouldBeOfType<StepsModel>();

        model.Steps.ShouldBe([new StepModel("First", "Do this."), new StepModel("Second", null)]);
    }

    [Fact]
    public void Steps_need_a_heading_and_a_step()
    {
        Map(ComponentMapper.StepsAlias, ("heading", " "), ("steps", Blocks(Step("First")))).ShouldBeNull();
        Map(ComponentMapper.StepsAlias, ("heading", "How"), ("steps", Blocks(Step("")))).ShouldBeNull();
    }

    [Fact]
    public void Downloads_carry_their_files_and_need_a_heading()
    {
        Map(ComponentMapper.DownloadsAlias, ("heading", "Files"), ("files", new List<FileModel> { Pdf })).ShouldBe(new DownloadsModel("Files", [Pdf]), new DownloadsComparer());
        Map(ComponentMapper.DownloadsAlias, ("heading", " "), ("files", new List<FileModel> { Pdf })).ShouldBeNull();
        Map(ComponentMapper.DownloadsAlias, ("heading", "Files"), ("files", new List<FileModel>())).ShouldBeNull();
    }

    [Theory]
    [InlineData("pdf", "PDF")]
    [InlineData(" .xlsx ", "XLSX")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void A_file_type_is_its_extension_in_capitals(string? extension, string? type) =>
        (Pdf with { Extension = extension }).Type.ShouldBe(type);

    [Fact]
    public void A_file_without_a_known_size_has_no_size() => (Pdf with { Bytes = null }).Size.ShouldBeNull();

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1, "1 byte")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1_572_864, "1.5 MB")]
    [InlineData(1_048_575, "1 MB")]
    [InlineData(5_368_709_120, "5 GB")]
    public void File_sizes_read_as_people_say_them(long bytes, string expected) => FileSize.Format(bytes).ShouldBe(expected);

    [Fact]
    public void Data_table_carries_its_caption_parsed_rows_and_block_key()
    {
        var key = Guid.NewGuid();
        var block = new FakeBlockSource(ComponentMapper.DataTableAlias) { Key = key }.With("caption", " Results ").With("rows", "A | B\n1 | 2");

        var model = ComponentMapper.Map(block).ShouldBeOfType<DataTableModel>();

        model.BlockKey.ShouldBe(key);
        model.Caption.ShouldBe("Results");
        model.Table.Header.ShouldBe(["A", "B"]);
        model.Table.Rows.ShouldHaveSingleItem().ShouldBe(["1", "2"]);
    }

    [Theory]
    [InlineData(" ", "A | B\n1 | 2")]
    [InlineData("Results", "A | B")]
    [InlineData("Results", "A | B\n1 | 2 | 3")]
    public void Data_table_needs_a_caption_and_a_readable_table(string caption, string rows) =>
        Map(ComponentMapper.DataTableAlias, ("caption", caption), ("rows", rows)).ShouldBeNull();

    [Fact]
    public void Contact_panel_minimal_has_only_its_heading() =>
        Map(ComponentMapper.ContactPanelAlias, ("heading", " Talk to us ")).ShouldBe(new ContactPanelModel("Talk to us", null, null, null));

    [Fact]
    public void Contact_panel_maximal_has_a_named_contact_with_working_links()
    {
        var model = Map(ComponentMapper.ContactPanelAlias,
                ("heading", "Talk to us"), ("text", " Text "), ("contactName", " Sam Sample "), ("contactRole", " Coordinator "),
                ("contactEmail", " sam@example.com "), ("contactPhone", "+44 (0)20 7946-0000"), ("link", SomeLink))
            .ShouldBeOfType<ContactPanelModel>();

        model.Text.ShouldBe("Text");
        model.Link.ShouldBe(SomeLink);
        model.Contact.ShouldBe(new ContactModel(
            "Sam Sample",
            "Coordinator",
            new LinkModel("sam@example.com", "mailto:sam@example.com", false),
            new LinkModel("+44 (0)20 7946-0000", "tel:+4402079460000", false)));
    }

    [Theory]
    [InlineData("sam@example.com")]
    [InlineData("first.last+tag@sub.example.co.uk")]
    [InlineData("o-k_1@example-site.test")]
    public void A_plain_address_becomes_a_mailto_link(string email) =>
        ContactModel.EmailLink(email).ShouldBe(new LinkModel(email, $"mailto:{email}", false));

    [Fact]
    public void A_contact_needs_a_name_even_with_an_email() =>
        Map(ComponentMapper.ContactPanelAlias, ("heading", "Talk to us"), ("contactEmail", "sam@example.com")).ShouldBeOfType<ContactPanelModel>().Contact.ShouldBeNull();

    [Theory]
    [InlineData("not an email")]
    [InlineData("@example.com")]
    [InlineData("sam@")]
    [InlineData("a@b@c")]
    [InlineData("sam@exa mple.com")]
    [InlineData("sam@example.com?cc=other@example.com")]
    [InlineData("sam@example.com?subject=Hi&body=Hello")]
    [InlineData("a%40b@example.com")]
    [InlineData("sam@example")]
    [InlineData("sam,other@example.com")]
    [InlineData("\"sam\"@example.com")]
    public void An_unusable_email_is_left_out(string email) => ContactModel.EmailLink(email).ShouldBeNull();

    [Theory]
    [InlineData("call me")]
    [InlineData("12")]
    [InlineData("+")]
    [InlineData("555/0100")]
    [InlineData("ext. 2")]
    [InlineData("x 2")]
    [InlineData("555 0132 ext 2 ext 3")]
    [InlineData("555 0132 ext 2a")]
    [InlineData("555 0132 x 12345678")]
    [InlineData("555 0132 ext. 1 2")]
    [InlineData("555 0132 ext: 2")]
    [InlineData("555 0132 extn 2")]
    [InlineData("555 0132, 2")]
    [InlineData("555 0132,, ext 2")]
    [InlineData("555 0132 ext.")]
    [InlineData("555 0132 ext \u0662")]
    [InlineData("555 0132 ext\u0131nsion 2")]
    [InlineData("555 0132 extens\u0131on 2")]
    public void An_unusable_phone_number_is_left_out(string phone) => ContactModel.PhoneLink(phone).ShouldBeNull();

    [Theory]
    [InlineData("555 0132;ext=2")]
    [InlineData("555 0132 ext 2;phone-context=x")]
    [InlineData("555 0132 ext ;2")]
    [InlineData("555?0132 x 2")]
    [InlineData("555 0132 x 2?a=b")]
    [InlineData("555 0132 ext=2")]
    [InlineData("555 0132;phone-context=example.com ext 2")]
    public void No_character_of_a_phone_number_adds_to_its_link(string phone) => ContactModel.PhoneLink(phone).ShouldBeNull();

    [Theory]
    [InlineData("555-0101", "tel:5550101")]
    [InlineData("+1 555 0100", "tel:+15550100")]
    [InlineData("020.7946.0000", "tel:02079460000")]
    [InlineData("202 555 0132", "tel:2025550132")]
    [InlineData("555 0132 12", "tel:555013212")]
    public void A_phone_number_dials_only_its_digits(string phone, string url) => ContactModel.PhoneLink(phone)!.Url.ShouldBe(url);

    [Theory]
    [InlineData("202 555 0132 ext. 2", "202 555 0132 ext. 2", "tel:2025550132;ext=2")]
    [InlineData("555-0132 ext 2", "555-0132 ext 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 extension 2", "555-0132 extension 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 x 2", "555-0132 x 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 #2", "555-0132 #2", "tel:5550132;ext=2")]
    [InlineData("555-0132, Ext. 2", "555-0132, Ext. 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 X 2", "555-0132 X 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 EXTENSION 2", "555-0132 EXTENSION 2", "tel:5550132;ext=2")]
    [InlineData("555-0132x2", "555-0132x2", "tel:5550132;ext=2")]
    [InlineData("555-0132ext.2", "555-0132ext.2", "tel:5550132;ext=2")]
    [InlineData("555-0132,ext 2", "555-0132,ext 2", "tel:5550132;ext=2")]
    [InlineData("555-0132 , ext 2", "555-0132 , ext 2", "tel:5550132;ext=2")]
    [InlineData("555-0132,extension2", "555-0132,extension2", "tel:5550132;ext=2")]
    [InlineData("555-0132, x 2", "555-0132, x 2", "tel:5550132;ext=2")]
    [InlineData("555-0132,# 2", "555-0132,# 2", "tel:5550132;ext=2")]
    [InlineData("+1 202 555 0132 ext. 2", "+1 202 555 0132 ext. 2", "tel:+12025550132;ext=2")]
    [InlineData("+44 20 7946 0000 ext. 5", "+44 20 7946 0000 ext. 5", "tel:+442079460000;ext=5")]
    [InlineData("555-0132 x 1234567", "555-0132 x 1234567", "tel:5550132;ext=1234567")]
    [InlineData(" 555-0132 x 2 ", "555-0132 x 2", "tel:5550132;ext=2")]
    [InlineData("555-0132ext2", "555-0132ext2", "tel:5550132;ext=2")]
    [InlineData("555-0132extension2", "555-0132extension2", "tel:5550132;ext=2")]
    [InlineData("555-0132#2", "555-0132#2", "tel:5550132;ext=2")]
    public void A_phone_number_may_end_in_one_extension(string phone, string text, string url) =>
        ContactModel.PhoneLink(phone).ShouldBe(new LinkModel(text, url, false));

    [Fact]
    public void Contact_directory_keeps_groups_with_named_contacts()
    {
        var model = Map(ComponentMapper.ContactDirectoryAlias, ("heading", "People"), ("groups", Blocks(
                Group("Team", Card("Jordan").With("role", "Lead"), Card(" ")),
                Group("Empty team", Card("")),
                Group(" ", Card("Nameless group member")))))
            .ShouldBeOfType<ContactDirectoryModel>();

        var group = model.Groups.ShouldHaveSingleItem();
        group.Heading.ShouldBe("Team");
        group.Contacts.ShouldBe([new ContactModel("Jordan", "Lead", null, null)]);
    }

    [Fact]
    public void Contact_directory_cards_keep_their_email_address_and_number()
    {
        var model = Map(ComponentMapper.ContactDirectoryAlias, ("heading", "People"), ("groups", Blocks(
                Group("Team", Card("Riley").With("email", " riley@example.com ").With("phone", "555-0101")))))
            .ShouldBeOfType<ContactDirectoryModel>();

        model.Groups.ShouldHaveSingleItem().Contacts.ShouldHaveSingleItem().ShouldBe(
            new ContactModel("Riley", null, ContactModel.EmailLink("riley@example.com"), ContactModel.PhoneLink("555-0101")));
    }

    [Fact]
    public void Contact_directory_with_no_usable_group_is_not_rendered() =>
        Map(ComponentMapper.ContactDirectoryAlias, ("heading", "People"), ("groups", Blocks(Group("Team", Card(" "))))).ShouldBeNull();

    [Fact]
    public void Logo_strip_keeps_logos_with_alt_text_and_their_links()
    {
        var model = Map(ComponentMapper.LogoStripAlias, ("heading", "Partners"), ("hideHeading", true), ("logos", Blocks(
                Logo_(Logo).With("link", SomeLink),
                new FakeBlockSource(ComponentMapper.LogoAlias),
                Logo_(Logo))))
            .ShouldBeOfType<LogoStripModel>();

        model.HideHeading.ShouldBeTrue();
        model.Logos.ShouldBe([new LogoModel(Logo, SomeLink), new LogoModel(Logo, null)]);
    }

    [Fact]
    public void Logos_are_requested_at_logo_size_not_full_width()
    {
        var logo = Logo_(Logo);

        ComponentMapper.Map(new FakeBlockSource(ComponentMapper.LogoStripAlias).With("heading", "Partners").With("logos", Blocks(logo)));

        logo.RequestedWidths["image"].ShouldBe(LogoModel.ImageWidth);
        LogoModel.ImageWidth.ShouldBeLessThan(ImageModel.DefaultWidth);
    }

    [Fact]
    public void Logo_strip_shows_its_heading_unless_asked_not_to() =>
        Map(ComponentMapper.LogoStripAlias, ("heading", "Partners"), ("logos", Blocks(Logo_(Logo)))).ShouldBeOfType<LogoStripModel>().HideHeading.ShouldBeFalse();

    [Fact]
    public void Logo_strip_needs_a_heading_and_a_logo()
    {
        Map(ComponentMapper.LogoStripAlias, ("heading", " "), ("logos", Blocks(Logo_(Logo)))).ShouldBeNull();
        Map(ComponentMapper.LogoStripAlias, ("heading", "Partners"), ("logos", Blocks(new FakeBlockSource(ComponentMapper.LogoAlias)))).ShouldBeNull();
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

    private static FakeBlockSource Feature(string heading) => new FakeBlockSource(ComponentMapper.FeatureAlias).With("heading", heading);

    private static FakeBlockSource Step(string title) => new FakeBlockSource(ComponentMapper.StepAlias).With("title", title);

    private static FakeBlockSource Card(string name) => new FakeBlockSource(ComponentMapper.ContactCardAlias).With("name", name);

    private static FakeBlockSource Group(string heading, params IBlockSource[] cards) =>
        new FakeBlockSource(ComponentMapper.ContactGroupAlias).With("heading", heading).With("contacts", Blocks(cards));

    private static FakeBlockSource Logo_(ImageModel image) => new FakeBlockSource(ComponentMapper.LogoAlias).With("image", image);

    private static List<IBlockSource> Blocks(params IBlockSource[] blocks) => [.. blocks];

    private sealed class DownloadsComparer : IEqualityComparer<IComponentModel?>
    {
        public bool Equals(IComponentModel? x, IComponentModel? y) =>
            x is DownloadsModel a && y is DownloadsModel b && a.Heading == b.Heading && a.Files.SequenceEqual(b.Files);

        public int GetHashCode(IComponentModel? obj) => 0;
    }
}
