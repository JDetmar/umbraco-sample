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
        var heading = Array.IndexOf(index, DownstreamHeading);
        heading.ShouldBeGreaterThan(0, $"docs/adr/README.md keeps the heading \"{DownstreamHeading}\".");
        index.Skip(heading + 1).ShouldNotContain(line => line.StartsWith("## ", StringComparison.Ordinal),
            $"\"{DownstreamHeading}\" is the last second-level heading of docs/adr/README.md.");

        var above = Numbers(index.Take(heading));
        var below = Numbers(index.Skip(heading + 1));
        above.ShouldNotBeEmpty("The reference implementation's records are indexed above the downstream heading.");
        above.Where(number => number >= DownstreamRangeStart).ShouldBeEmpty(
            $"Records from {DownstreamRangeStart:D4} belong to repositories built on the reference implementation; index them under \"{DownstreamHeading}\".");
        below.Where(number => number < DownstreamRangeStart).ShouldBeEmpty(
            $"Only records from {DownstreamRangeStart:D4} are indexed under \"{DownstreamHeading}\"; renumber a downstream record from {DownstreamRangeStart:D4}.");
        string.Join('\n', index).ShouldContain($"from {DownstreamRangeStart:D4}", Case.Sensitive, "docs/adr/README.md states the reserved range.");
        RecordName().IsMatch($"ADR-{DownstreamRangeStart:D4}-a-downstream-decision.md").ShouldBeTrue("A downstream record passes the naming rule.");
    }

    private const int DownstreamRangeStart = 900;

    private const string DownstreamHeading = "## Records of repositories built on this one";

    private static List<int> Numbers(IEnumerable<string> lines) =>
        [.. lines.SelectMany(line => IndexLink().Matches(line)).Select(match => int.Parse(match.Groups[1].Value[4..8], CultureInfo.InvariantCulture))];

    [GeneratedRegex(@"\]\((ADR-[^)]+)\)")]
    private static partial Regex IndexLink();

    [GeneratedRegex(@"^ADR-\d{4}-[a-z0-9]+(-[a-z0-9]+)*\.md$")]
    private static partial Regex RecordName();
}
