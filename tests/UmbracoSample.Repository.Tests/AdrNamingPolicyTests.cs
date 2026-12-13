using System.Globalization;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Architecture decision records (ES-019) are named ADR-NNNN-short-title.md and listed in the index, so they are easy to
/// find by name and none is orphaned.
/// </summary>
public sealed partial class AdrNamingPolicyTests
{
    private static readonly string[] NonRecords = ["README.md", "template.md"];

    [Fact]
    public void Every_record_is_named_ADR_NNNN_and_listed_in_the_index()
    {
        var folder = Path.Join(RepositoryRoot.Find().FullName, "docs", "adr");
        var index = File.ReadAllText(Path.Join(folder, "README.md"));
        var records = Directory.GetFiles(folder)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !NonRecords.Contains(name))
            .ToList();
        var indexed = IndexLink().Matches(index).Select(match => match.Groups[1].Value).ToList();

        records.ShouldNotBeEmpty();
        records.Where(name => !RecordName().IsMatch(name)).ShouldBeEmpty("ADRs are named ADR-NNNN-short-title.md.");
        records.Where(name => !index.Contains($"]({name})", StringComparison.Ordinal)).ShouldBeEmpty("Every ADR is linked from docs/adr/README.md.");
        indexed.Where(name => !records.Contains(name)).ShouldBeEmpty("Every ADR linked from the index exists.");
        records.Select(name => name[..8]).GroupBy(number => number).Where(g => g.Count() > 1).Select(g => g.Key).ShouldBeEmpty("ADR numbers are unique.");
    }

    [Fact]
    public void Records_from_0900_are_indexed_only_under_the_downstream_heading()
    {
        // Records 0001 to 0899 belong to the reference implementation, and a repository built on it numbers its own from
        // 0900 and indexes them under the last heading, which the reference implementation never edits. A catch-up then
        // brings in no duplicate number and no conflicting index row (docs/adr/README.md). This holds in both kinds of
        // repository, so the test is inherited unchanged.
        var index = File.ReadAllLines(Path.Join(RepositoryRoot.Find().FullName, "docs", "adr", "README.md"));

        NumberingViolations(index).ShouldBeEmpty();
        var rows = RecordNumbers(index).ToHashSet();
        Directory.GetFiles(Path.Join(RepositoryRoot.Find().FullName, "docs", "adr"), "ADR-*.md")
            .Select(file => int.Parse(Path.GetFileName(file)[4..8], CultureInfo.InvariantCulture))
            .Where(number => !rows.Contains(number))
            .ShouldBeEmpty("Every record is the first cell of an index row, so the numbering rule sees where it is indexed.");
        string.Join('\n', index).ShouldContain($"from {DownstreamRangeStart:D4}", Case.Sensitive, "docs/adr/README.md states the reserved range.");
        RecordName().IsMatch($"ADR-{DownstreamRangeStart:D4}-a-downstream-decision.md").ShouldBeTrue("A downstream record passes the naming rule.");
    }

    /// <summary>
    /// Fixed indexes for the numbering rule, so both halves of it are seen failing even where the downstream section is
    /// empty, as it is in the reference implementation, and so a downstream index that follows the rule is seen passing.
    /// </summary>
    public static TheoryData<string, string[], bool> NumberingCases => new()
    {
        { "the reference implementation, downstream section empty", Index(Row(31), Row(899)), true },
        { "a downstream table that also links the record it amends", [.. Index(Row(31)), "", "| ADR | Decision | Status |", "|---|---|---|", "| [0900](ADR-0900-local.md) | Amends [0013](ADR-0013-cd.md) | Accepted |"], true },
        { "0900 in the reference implementation's table", Index(Row(31), Row(900)), false },
        { "0901 in the reference implementation's table, with other link text", Index(Row(31), "| [ADR 0901](ADR-0901-local.md) | A decision | Accepted |"), false },
        { "0899 under the downstream heading", [.. Index(Row(31)), "", "| ADR | Decision | Status |", "|---|---|---|", Row(899)], false },
        { "no records above the downstream heading", Index(), false },
        { "the downstream heading missing", ["| ADR | Decision | Status |", "|---|---|---|", Row(31)], false },
        { "a heading after the downstream heading", [.. Index(Row(31)), "", "## Later", "", Row(900)], false },
    };

    [Theory]
    [MemberData(nameof(NumberingCases))]
    public void The_numbering_rule_tells_the_ranges_apart(string name, string[] index, bool valid)
    {
        NumberingViolations(index).Count.ShouldBe(valid ? 0 : 1, name);
    }

    private const int DownstreamRangeStart = 900;

    private const string DownstreamHeading = "## Records of repositories built on the reference implementation";

    private static string Row(int number) => $"| [{number:D4}](ADR-{number:D4}-decision.md) | A decision | Accepted |";

    private static string[] Index(params string[] rows) =>
        ["# Architecture decision records", "", "| ADR | Decision | Status |", "|---|---|---|", .. rows, "", "## Numbering", "", "Text.", "", DownstreamHeading, "", "Text."];

    /// <summary>
    /// What breaks the numbering rule in an ADR index: records below 0900 are indexed above the last heading, which is the
    /// downstream heading, and records from 0900 only below it. Only the record cell of a row counts, so a decision that
    /// links the record it amends is not mistaken for a record.
    /// </summary>
    private static List<string> NumberingViolations(IReadOnlyList<string> index)
    {
        var heading = index.ToList().IndexOf(DownstreamHeading);
        if (heading < 0)
        {
            return [$"docs/adr/README.md keeps the heading \"{DownstreamHeading}\"."];
        }

        if (index.Skip(heading + 1).Any(line => line.StartsWith("## ", StringComparison.Ordinal)))
        {
            return [$"\"{DownstreamHeading}\" is the last second-level heading of docs/adr/README.md."];
        }

        var above = RecordNumbers(index.Take(heading));
        var below = RecordNumbers(index.Skip(heading + 1));
        var violations = new List<string>();
        if (above.Count == 0)
        {
            violations.Add("The reference implementation's records are indexed above the downstream heading.");
        }

        violations.AddRange(above.Where(number => number >= DownstreamRangeStart).Select(number =>
            $"ADR {number:D4} is indexed in the reference implementation's table; records from {DownstreamRangeStart:D4} belong to repositories built on it and go under \"{DownstreamHeading}\"."));
        violations.AddRange(below.Where(number => number < DownstreamRangeStart).Select(number =>
            $"ADR {number:D4} is indexed under \"{DownstreamHeading}\"; a repository built on the reference implementation numbers its records from {DownstreamRangeStart:D4}."));
        return violations;
    }

    private static List<int> RecordNumbers(IEnumerable<string> lines) =>
        [.. lines.Select(line => RecordCell().Match(line)).Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];

    [GeneratedRegex(@"^\|\s*\[[^\]]*\]\(ADR-(\d{4})-[^)]+\)\s*\|")]
    private static partial Regex RecordCell();

    [GeneratedRegex(@"\]\((ADR-[^)]+)\)")]
    private static partial Regex IndexLink();

    [GeneratedRegex(@"^ADR-\d{4}-[a-z0-9]+(-[a-z0-9]+)*\.md$")]
    private static partial Regex RecordName();
}
