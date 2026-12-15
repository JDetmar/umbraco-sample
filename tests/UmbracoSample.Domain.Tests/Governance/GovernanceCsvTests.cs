using System.Text;
using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Tests.Support;
using static UmbracoSample.Domain.Tests.Governance.TestTrees;

namespace UmbracoSample.Domain.Tests.Governance;

/// <summary>
/// The list as a file (contracts/governance-export.md, "Encoding rules"; spec US4 scenario 6; FR-015, FR-017): RFC 4180
/// with CRLF line ends, UTF-8 with a byte-order mark, and a leading apostrophe on any cell a spreadsheet would run as a
/// formula. The oracle is <see cref="Rfc4180"/>, a reader written here from the RFC, so no test trusts the writer's own
/// quoting rule.
/// </summary>
public sealed class GovernanceCsvTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly Start = new(2026, 1, 1);

    /// <summary>Text with every character the rules treat specially, at the start, inside and at the end.</summary>
    private static readonly Gen<string> Awkward = Gen.String[Gen.Char["aZé漢 =+-@\t\r\n,\"';\u0000﻿"], 0, 24];

    private static readonly Gen<string> AnyText = Gen.OneOf(Awkward, Gen.String);

    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    [Fact]
    public void Any_cell_comes_back_from_an_RFC_4180_reader_as_written_or_behind_one_apostrophe() =>
        AnyText.Array[1, 12].Sample(fields =>
        {
            var parsed = Rfc4180.Parse(GovernanceCsv.Line(fields)).ShouldHaveSingleItem();

            parsed.Count.ShouldBe(fields.Length);
            for (var i = 0; i < fields.Length; i++)
            {
                parsed[i].ShouldBe(Guarded(fields[i]) ? $"'{fields[i]}" : fields[i]);
            }
        });

    [Fact]
    public void No_cell_starts_with_a_formula_character() =>
        AnyText.Array[1, 12].Sample(fields =>
            Rfc4180.Parse(GovernanceCsv.Line(fields)).Single().ShouldAllBe(cell => cell.Length == 0 || !FormulaStarts.Contains(cell[0])));

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+44 20 7946 0000", "'+44 20 7946 0000")]
    [InlineData("-Draft", "'-Draft")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\t=1", "'\t=1")]
    [InlineData("Plain", "Plain")]
    [InlineData("a=1", "a=1")]
    [InlineData("'quoted", "'quoted")]
    [InlineData("", "")]
    public void A_cell_that_starts_with_a_formula_character_is_shown_as_text(string value, string shown) =>
        Rfc4180.Parse(GovernanceCsv.Line([value])).Single().Single().ShouldBe(shown);

    [Theory]
    [InlineData("Plain", "Plain")]
    [InlineData("Comma, here", "\"Comma, here\"")]
    [InlineData("A \"quote\"", "\"A \"\"quote\"\"\"")]
    [InlineData("Line\nbreak", "\"Line\nbreak\"")]
    [InlineData("Return\rhere", "\"Return\rhere\"")]
    [InlineData("\rstart", "\"'\rstart\"")]
    [InlineData("=HYPERLINK(\"x\",\"y\")", "\"'=HYPERLINK(\"\"x\"\",\"\"y\"\")\"")]
    public void A_cell_is_quoted_only_when_it_holds_a_comma_quote_or_line_break_and_inner_quotes_are_doubled(string value, string written) =>
        GovernanceCsv.Line([value]).ShouldBe(written + "\r\n");

    [Fact]
    public void The_file_starts_with_a_byte_order_mark_and_the_heading_row()
    {
        var file = string.Concat(GovernanceCsv.Lines([]));

        Encoding.UTF8.GetBytes(file)[..3].ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        file.ShouldBe("﻿Site,Page,Address,Section,Owner,Owner set on,Review cycle (months),Cycle set on,Last reviewed,Due,Findings\r\n");
    }

    [Fact]
    public void No_pages_is_the_heading_row_only() =>
        Rfc4180.Parse(Body(GovernanceCsv.Lines([]))).ShouldHaveSingleItem().ShouldBe(GovernanceCsv.Columns);

    [Fact]
    public void Every_line_ends_with_CRLF_and_no_line_break_is_bare_outside_a_quoted_cell() =>
        Gen.Select(Forest, Gen.String.Array[OwnerIds.Length]).Sample((nodes, names) =>
        {
            var file = Body(GovernanceCsv.Lines(Evaluate(nodes, names).Rows));

            file.ShouldEndWith("\r\n");
            Rfc4180.Parse(file).ShouldAllBe(row => row.Count == GovernanceCsv.Columns.Count);
        });

    [Fact]
    public void One_row_per_page_in_tree_order_with_each_column_from_the_page_s_row() =>
        Gen.Select(Forest, Gen.String.Array[OwnerIds.Length]).Sample((nodes, names) =>
        {
            var rows = Evaluate(nodes, names).Rows;

            var parsed = Rfc4180.Parse(Body(GovernanceCsv.Lines(rows)));

            parsed[0].ShouldBe(GovernanceCsv.Columns);
            parsed.Count.ShouldBe(rows.Count + 1);
            for (var i = 0; i < rows.Count; i++)
            {
                parsed[i + 1].ShouldBe(GovernanceCsv.Cells(rows[i]).Select(cell => Guarded(cell) ? $"'{cell}" : cell));
            }
        });

    [Fact]
    public void A_page_s_cells_name_its_values_and_where_each_came_from()
    {
        var ada = new Owner(Owner("1"), "Ada Example", active: true);
        var row = new PageRow(
            Key(3),
            new NodeRef(Key(1), "Home"),
            "Graduate programme",
            "https://example.test/careers/graduate-programme/",
            new NodeRef(Key(2), "Careers"),
            ada,
            new NodeRef(Key(2), "Careers"),
            Cycle(6),
            CycleSetOn: null,
            new DateOnly(2026, 11, 2),
            new DateOnly(2027, 5, 2),
            Finding.None);

        GovernanceCsv.Cells(row).ShouldBe(["Home", "Graduate programme", "https://example.test/careers/graduate-programme/", "Careers", "Ada Example", "Careers", "6", "(default)", "2026-11-02", "2027-05-02", ""]);
    }

    [Fact]
    public void A_page_with_no_owner_and_no_due_date_has_those_cells_empty_and_names_its_findings_in_words()
    {
        var row = new PageRow(Key(3), new NodeRef(Key(1), "Home"), "About", null, new NodeRef(Key(3), "About"), null, null, Cycle(12), new NodeRef(Key(1), "Home"), null, null, Finding.NoOwner);

        GovernanceCsv.Cells(row).ShouldBe(["Home", "About", "", "About", "", "", "12", "Home", "", "", "no owner"]);
    }

    [Theory]
    [InlineData(Finding.NoOwner | Finding.Overdue, "no owner; overdue")]
    [InlineData(Finding.NoOwner | Finding.DueSoon, "no owner; due soon")]
    [InlineData(Finding.Overdue, "overdue")]
    [InlineData(Finding.DueSoon, "due soon")]
    [InlineData(Finding.None, "")]
    public void Findings_are_words_separated_by_semicolons(Finding findings, string words) =>
        GovernanceCsv.Cells(new PageRow(Key(3), new NodeRef(Key(1), "Home"), "About", null, new NodeRef(Key(3), "About"), null, null, Cycle(12), null, null, null, findings))[^1]
            .ShouldBe(words);

    [Fact]
    public void An_owner_is_named_by_display_name_and_never_by_an_email_address() =>
        Gen.Select(Forest, Gen.String.Array[OwnerIds.Length]).Sample((nodes, names) =>
        {
            var owners = Rfc4180.Parse(Body(GovernanceCsv.Lines(Evaluate(nodes, names).Rows))).Skip(1).Select(row => row[4]);

            owners.ShouldAllBe(owner => !owner.Contains('@', StringComparison.Ordinal));
        });

    private static bool Guarded(string value) => value.Length > 0 && FormulaStarts.Contains(value[0]);

    private static GovernanceResult Evaluate(List<GovernanceNode> nodes, string[] names)
    {
        var owners = OwnerIds.Select((id, i) => new Owner(id, names[i], active: true)).ToDictionary(owner => owner.Id);
        return GovernanceEvaluation.Evaluate(nodes, owners, Start, Today);
    }

    /// <summary>The file's text after its byte-order mark, which the writer always puts first.</summary>
    private static string Body(IEnumerable<string> pieces)
    {
        var file = string.Concat(pieces);
        file[0].ShouldBe('﻿');
        return file[1..];
    }
}
