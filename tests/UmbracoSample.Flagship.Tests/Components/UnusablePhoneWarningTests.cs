using System.Text.Json;
using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// The warning on publishing a page with a phone number the site leaves off (docs/components/contact-panel.md, issue
/// 250): the rule is <see cref="ContactModel.PhoneLink"/> itself; numbers are read from a contact panel and a contact
/// card at any depth, in both stored forms of a nested Block List, and from a person or office page; the message
/// quotes each number as saved, up to 40 characters, and lists at most five. Only Block List values are walked, chosen by
/// property editor at every level, so a block pasted as JSON into a text field is never read.
/// </summary>
public sealed class UnusablePhoneWarningTests
{
    private static readonly Guid PanelKey = Guid.Parse("ebfa9776-0f49-4188-a5cc-61ee75bb1bbe");
    private static readonly Guid CardKey = Guid.Parse("126c5a9e-871c-4257-a96e-4c54130c213e");
    private static readonly Guid DirectoryKey = Guid.Parse("3f647284-2f26-4200-a924-768a7d9c9a21");
    private static readonly Guid GroupKey = Guid.Parse("3e1c691d-26f3-42e4-8fed-e3cbf28302ae");
    private static readonly Guid OtherKey = Guid.Parse("9c3a0f4e-5b1d-4e8a-a2f7-6d0c1b2e3f40");

    private const string BlockListEditor = "Umbraco.BlockList";
    private const string TextEditor = "Umbraco.TextBox";

    private const string Advice = "Enter the number alone, with at most one extension, such as 202 555 0132 ext. 2.";

    [Theory]
    [InlineData("Phone: 202 555 0132")]
    [InlineData("202 555 0132 / 202 555 0133")]
    public void A_number_the_site_cannot_link_is_refused(string phone) => UnusablePhoneWarning.Refused(phone).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("202 555 0132")]
    [InlineData("202 555 0132 ext. 2")]
    public void An_empty_field_or_a_number_that_links_is_not_refused(string? phone) => UnusablePhoneWarning.Refused(phone).ShouldBeFalse();

    [Fact]
    public void A_contact_panel_s_refused_phone_is_returned_as_saved()
    {
        var value = Blocks(Block(PanelKey, ("contactName", "Ada"), ("contactPhone", "  Phone: 202 555 0132 ")));

        Numbers("contentPage", ("blocks", value)).ShouldBe(["  Phone: 202 555 0132 "]);
    }

    [Fact]
    public void A_card_in_a_directory_stored_as_objects_is_returned_even_without_a_name()
    {
        // The uSync seed's form (fixture-maximal.config): nested Block List values are objects.
        var card = Block(CardKey, ("phone", "Phone: 202 555 0132"));
        var value = Blocks(Block(DirectoryKey, ("groups", Blocks(Block(GroupKey, ("heading", "Team"), ("contacts", Blocks(card)))))));

        Numbers("contentPage", ("blocks", value)).ShouldBe(["Phone: 202 555 0132"]);
    }

    [Fact]
    public void A_card_in_a_directory_stored_as_json_strings_is_returned()
    {
        // An editor's save: each nested Block List value is a JSON string inside the outer value.
        var card = Block(CardKey, ("name", "Ada"), ("phone", "Call 202 555 0132"));
        var group = Block(GroupKey, ("heading", "Team"), ("contacts", Json(Blocks(card))));
        var value = Blocks(Block(DirectoryKey, ("groups", Json(Blocks(group)))));

        Numbers("contentPage", ("blocks", value)).ShouldBe(["Call 202 555 0132"]);
    }

    [Fact]
    public void A_number_that_links_gives_nothing_in_either_place()
    {
        var card = Block(CardKey, ("name", "Ada"), ("phone", "202 555 0132 ext. 2"));
        var value = Blocks(
            Block(PanelKey, ("contactPhone", "+1 (202) 555-0132")),
            Block(DirectoryKey, ("groups", Json(Blocks(Block(GroupKey, ("contacts", Json(Blocks(card)))))))));

        Numbers("contentPage", ("blocks", value)).ShouldBeEmpty();
    }

    [Fact]
    public void Only_the_phone_alias_of_each_element_type_is_read()
    {
        var value = Blocks(
            Block(PanelKey, ("phone", "Phone: 1"), ("contactEmail", "Phone: 2")),
            Block(CardKey, ("contactPhone", "Phone: 3")),
            Block(OtherKey, ("phone", "Phone: 4"), ("contactPhone", "Phone: 5")));

        Numbers("contentPage", ("blocks", value)).ShouldBeEmpty();
    }

    [Fact]
    public void A_host_without_the_element_types_reads_no_blocks()
    {
        var value = Blocks(Block(PanelKey, ("contactPhone", "Phone: 202 555 0132")));

        UnusablePhoneWarning.RefusedNumbers("contentPage", [("blocks", BlockListEditor, Json(value))], null, null, Editor).ShouldBeEmpty();
    }

    [Fact]
    public void Numbers_come_in_document_order_without_duplicates()
    {
        var value = Blocks(
            Block(PanelKey, ("contactPhone", "Phone: 1")),
            Block(PanelKey, ("contactPhone", "Phone: 2")),
            Block(PanelKey, ("contactPhone", "Phone: 1")));

        Numbers("contentPage", ("blocks", value)).ShouldBe(["Phone: 1", "Phone: 2"]);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"contentData\": [")]
    [InlineData("{} trailing")]
    public void A_value_that_does_not_parse_gives_nothing_and_the_page_s_phone_is_still_read(string broken)
    {
        UnusablePhoneWarning.RefusedNumbers("person", [("blocks", BlockListEditor, broken), ("phone", TextEditor, "Phone: 202 555 0132")], PanelKey, CardKey, Editor)
            .ShouldBe(["Phone: 202 555 0132"]);
    }

    [Fact]
    public void A_lone_surrogate_gives_nothing_and_does_not_throw()
    {
        // Escaped, System.Text.Json parses it but cannot read it as text; raw, it cannot be encoded as UTF-8 JSON.
        var escaped = "{\"contentData\": [{\"contentTypeKey\": \"" + PanelKey + "\", \"values\": [{\"alias\": \"contactPhone\", \"value\": \"\\uD800\"}]}]}";
        var raw = "{\"contentData\": [{\"contentTypeKey\": \"" + PanelKey + "\", \"values\": [{\"alias\": \"contactPhone\", \"value\": \"x" + '\uD800' + "\"}]}]}";

        UnusablePhoneWarning.RefusedNumbers("contentPage", [("escaped", BlockListEditor, escaped)], PanelKey, CardKey, Editor).ShouldBeEmpty();
        UnusablePhoneWarning.RefusedNumbers("contentPage", [("raw", BlockListEditor, raw)], PanelKey, CardKey, Editor).ShouldBe(["x\uFFFD"], "the lone surrogate is replaced before the parse");
    }

    [Fact]
    public void A_block_pasted_into_a_text_field_is_not_read_and_the_empty_phone_gives_nothing()
    {
        // A person's shortBio is plain text: an editor can paste a contact panel's JSON there as an example.
        var example = Json(Blocks(Block(PanelKey, ("contactPhone", "Phone: 202 555 0132"))));

        UnusablePhoneWarning.RefusedNumbers("person", [("phone", TextEditor, ""), ("shortBio", "Umbraco.TextArea", example)], PanelKey, CardKey, Editor)
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_block_pasted_into_a_text_field_inside_a_block_is_not_read()
    {
        // The card's name and a directory's heading are text, not Block Lists, in either stored form.
        var example = Blocks(Block(PanelKey, ("contactPhone", "Phone: 202 555 0132")));
        var value = Blocks(
            Block(CardKey, ("name", Json(example)), ("phone", "")),
            Block(DirectoryKey, ("heading", Json(example))),
            Block(DirectoryKey, ("heading", example)));

        Numbers("contentPage", ("blocks", value)).ShouldBeEmpty();
    }

    [Fact]
    public void A_nested_string_that_does_not_parse_gives_nothing_for_its_own_part_only()
    {
        var value = Blocks(
            Block(DirectoryKey, ("groups", "{ not json")),
            Block(PanelKey, ("contactPhone", "Phone: 202 555 0132")));

        Numbers("contentPage", ("blocks", value)).ShouldBe(["Phone: 202 555 0132"]);
    }

    [Fact]
    public void A_document_deeper_than_a_parse_allows_gives_nothing_and_does_not_throw()
    {
        var deep = "{\"a\":" + new string('[', 200) + new string(']', 200) + "}";

        UnusablePhoneWarning.RefusedNumbers("person", [("deep", BlockListEditor, deep), ("phone", TextEditor, "Phone: 1")], PanelKey, CardKey, Editor).ShouldBe(["Phone: 1"]);
    }

    /// <summary>
    /// The panel sits 2 levels down, and each nested string adds 4 and each nested object 5, so 9 strings and 5 objects put
    /// it at 63, the last level read, and 8 and 6 put it at 64, where the walk stops: one limit across all the documents.
    /// </summary>
    [Theory]
    [InlineData(9, 5, true)]
    [InlineData(8, 6, false)]
    public void The_walk_stops_sixty_four_levels_down_counted_across_nested_strings(int strings, int objects, bool read)
    {
        var value = Blocks(Block(PanelKey, ("contactPhone", "Phone: 202 555 0132")));
        for (var level = 0; level < objects; level++)
        {
            value = Blocks(Block(GroupKey, ("contacts", value)));
        }

        for (var level = 0; level < strings; level++)
        {
            value = Blocks(Block(GroupKey, ("contacts", Json(value))));
        }

        Numbers("contentPage", ("blocks", value)).Count.ShouldBe(read ? 1 : 0);
    }

    [Theory]
    [InlineData("person")]
    [InlineData("office")]
    public void A_person_s_or_an_office_s_refused_phone_is_returned(string type) =>
        UnusablePhoneWarning.RefusedNumbers(type, [("phone", TextEditor, "Phone: 202 555 0132"), ("email", TextEditor, "Phone: 1")], PanelKey, CardKey, Editor)
            .ShouldBe(["Phone: 202 555 0132"]);

    [Fact]
    public void A_phone_on_another_page_type_is_ignored() =>
        UnusablePhoneWarning.RefusedNumbers("contentPage", [("phone", TextEditor, "Phone: 202 555 0132")], PanelKey, CardKey, Editor).ShouldBeEmpty();

    [Fact]
    public void No_refused_number_is_no_message() => UnusablePhoneWarning.Message([]).ShouldBeNull();

    [Fact]
    public void One_number_is_quoted_as_saved_with_its_page() =>
        UnusablePhoneWarning.Message([("Contact us", " Phone: 202 555 0132 ")]).ShouldBe(
            $"The phone number \" Phone: 202 555 0132 \" on Contact us is left off the page because it cannot be dialled. The page is published. {Advice}");

    [Fact]
    public void Several_numbers_on_one_page_name_it_once_as_published() =>
        UnusablePhoneWarning.Message([("A", "Phone: 1"), ("A", "Phone: 2")]).ShouldBe(
            $"2 phone numbers are left off the page because they cannot be dialled: \"Phone: 1\" on A, \"Phone: 2\" on A. The page is published. {Advice}");

    [Fact]
    public void Five_numbers_are_all_listed() =>
        UnusablePhoneWarning.Message([.. Enumerable.Range(1, 5).Select(n => ($"P{n}", $"N{n}"))]).ShouldBe(
            $"5 phone numbers are left off their pages because they cannot be dialled: \"N1\" on P1, \"N2\" on P2, \"N3\" on P3, \"N4\" on P4, \"N5\" on P5. The pages are published. {Advice}");

    [Fact]
    public void More_than_five_list_five_and_count_the_rest() =>
        UnusablePhoneWarning.Message([.. Enumerable.Range(1, 7).Select(n => ($"P{n}", $"N{n}"))]).ShouldBe(
            $"7 phone numbers are left off their pages because they cannot be dialled: \"N1\" on P1, \"N2\" on P2, \"N3\" on P3, \"N4\" on P4, \"N5\" on P5 and 2 more. The pages are published. {Advice}");

    [Fact]
    public void A_number_of_forty_characters_is_quoted_whole()
    {
        var number = new string('9', 39) + "x";

        UnusablePhoneWarning.Message([("A", number)])!.ShouldStartWith($"The phone number \"{number}\" on A ");
    }

    [Fact]
    public void A_longer_number_is_cut_to_forty_characters_and_ends_in_an_ellipsis()
    {
        var number = new string('a', 40) + "b";

        UnusablePhoneWarning.Message([("A", number)])!.ShouldStartWith($"The phone number \"{new string('a', 40)}…\" on A ");
    }

    [Fact]
    public void The_cut_never_splits_a_surrogate_pair()
    {
        var number = new string('a', 39) + "😀" + "b";

        UnusablePhoneWarning.Message([("A", number)])!.ShouldStartWith($"The phone number \"{new string('a', 39)}…\" on A ");
    }

    /// <summary>Each value is a page property using the Block List editor.</summary>
    private static IReadOnlyList<string> Numbers(string type, params (string Alias, object Value)[] values) =>
        UnusablePhoneWarning.RefusedNumbers(
            type,
            [.. values.Select(item => (item.Alias, BlockListEditor, Stored(item.Value)))],
            PanelKey,
            CardKey,
            Editor);

    /// <summary>A property's stored value: text as it is, anything else as JSON.</summary>
    private static string Stored(object value) => value is string text ? text : Json(value);

    /// <summary>The shared schema's nested Block Lists: a directory's groups and a group's contacts; any other property is text.</summary>
    private static string? Editor(Guid type, string alias) =>
        (type == DirectoryKey && alias == "groups") || (type == GroupKey && alias == "contacts") ? BlockListEditor : TextEditor;

    /// <summary>A Block List value shaped as Umbraco stores it.</summary>
    private static object Blocks(params object[] blocks) => new
    {
        contentData = blocks,
        settingsData = Array.Empty<object>(),
    };

    private static object Block(Guid type, params (string Alias, object Value)[] values) => new
    {
        contentTypeKey = type,
        key = Guid.NewGuid(),
        values = values.Select(value => new PropertyValue(value.Alias, null, null, value.Value)).ToArray(),
    };

    private static string Json(object value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);

    /// <summary>One entry of a block's <c>values</c>, written with the camel-case names Umbraco stores.</summary>
    private sealed record PropertyValue(string Alias, string? Culture, string? Segment, object Value);
}
