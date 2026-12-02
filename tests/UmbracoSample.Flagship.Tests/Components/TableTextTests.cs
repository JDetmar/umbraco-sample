using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>The data table's text format: one row per line, cells separated by a bar (docs/components/data-table.md).</summary>
public sealed class TableTextTests
{
    [Fact]
    public void The_first_line_is_the_header_and_cells_are_trimmed()
    {
        var table = TableText.Parse("  Name |  Value \n One | 1 \n Two|2").ShouldNotBeNull();

        table.Header.ShouldBe(["Name", "Value"]);
        table.Rows.Count.ShouldBe(2);
        table.Rows[0].ShouldBe(["One", "1"]);
        table.Rows[1].ShouldBe(["Two", "2"]);
    }

    [Fact]
    public void Markdown_bars_at_the_ends_and_the_separator_line_are_accepted()
    {
        var table = TableText.Parse("| Name | Value |\n|:---|---:|\n| One | 1 |").ShouldNotBeNull();

        table.Header.ShouldBe(["Name", "Value"]);
        table.Rows.ShouldHaveSingleItem().ShouldBe(["One", "1"]);
    }

    [Fact]
    public void Windows_line_endings_and_blank_lines_are_ignored() =>
        TableText.Parse("A | B\r\n\r\n1 | 2\r\n   \r\n3 | 4\r\n").ShouldNotBeNull().Rows.Count.ShouldBe(2);

    [Fact]
    public void A_short_row_is_padded_with_empty_cells() =>
        TableText.Parse("A | B | C\n1").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["1", "", ""]);

    [Fact]
    public void Empty_cells_inside_a_row_are_kept() =>
        TableText.Parse("A | B | C\n1 | | 3").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["1", "", "3"]);

    [Fact]
    public void An_escaped_bar_and_backslash_stay_in_the_cell()
    {
        var table = TableText.Parse("A | B\nx \\| y | back\\\\slash").ShouldNotBeNull();

        table.Rows.ShouldHaveSingleItem().ShouldBe(["x | y", "back\\slash"]);
    }

    [Fact]
    public void An_escaped_bar_at_the_end_of_a_line_is_text_not_a_closing_bar() =>
        TableText.Parse("A | B\n1 | 2 \\|").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["1", "2 |"]);

    [Fact]
    public void An_escaped_backslash_before_a_closing_bar_ends_the_cell() =>
        TableText.Parse("| A | B |\n| x | path\\\\|").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["x", "path\\"]);

    [Fact]
    public void Only_the_line_after_the_header_can_be_a_separator()
    {
        var table = TableText.Parse("A | B\n1 | 2\n--- | ---").ShouldNotBeNull();

        table.Rows.Count.ShouldBe(2);
        table.Rows[1].ShouldBe(["---", "---"]);
    }

    [Theory]
    [InlineData("--- | ---")]
    [InlineData(":-: | ---")]
    [InlineData("|:---|---:|")]
    [InlineData("::-:: | ---------")]
    public void After_the_header_a_line_of_dashes_and_colons_at_least_three_long_per_cell_is_a_separator(string line) =>
        TableText.Parse($"A | B\n{line}\n1 | 2").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["1", "2"]);

    [Theory]
    [InlineData("-- | --", "--", "--")]
    [InlineData("::: | :::", ":::", ":::")]
    [InlineData("-a- | -b-", "-a-", "-b-")]
    [InlineData("--- | abc", "---", "abc")]
    public void After_the_header_a_line_with_any_other_cell_is_data(string line, string first, string second) =>
        TableText.Parse($"A | B\n{line}").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe([first, second]);

    [Fact]
    public void A_bar_alone_after_the_header_is_an_empty_row_not_a_separator() =>
        TableText.Parse("A | B\n|\n1 | 2").ShouldNotBeNull().Rows.ShouldBe([["", ""], ["1", "2"]]);

    [Fact]
    public void A_backslash_at_the_end_of_a_line_is_kept() =>
        TableText.Parse("A | B\n1 | 2\\").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["1", "2\\"]);

    [Fact]
    public void A_lone_backslash_is_kept() =>
        TableText.Parse("A | B\nC:\\path | 2").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["C:\\path", "2"]);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("Header | only")]
    [InlineData("|---|---|\n| 1 | 2 |")]
    public void A_table_needs_a_header_and_a_data_row(string? text) =>
        TableText.Parse(text).ShouldBeNull();

    [Fact]
    public void A_row_wider_than_the_header_rejects_the_table() =>
        TableText.Parse("A | B\n1 | 2 | 3").ShouldBeNull();

    [Fact]
    public void An_empty_header_cell_rejects_the_table() =>
        TableText.Parse("A | | C\n1 | 2 | 3").ShouldBeNull();

    [Fact]
    public void A_single_column_table_is_allowed() =>
        TableText.Parse("Name\nOne\nTwo").ShouldNotBeNull().Rows.Count.ShouldBe(2);

    [Fact]
    public void Markup_in_cells_is_kept_as_text_for_the_view_to_encode() =>
        TableText.Parse("A\n<script>alert(1)</script>").ShouldNotBeNull().Rows.ShouldHaveSingleItem().ShouldBe(["<script>alert(1)</script>"]);
}
