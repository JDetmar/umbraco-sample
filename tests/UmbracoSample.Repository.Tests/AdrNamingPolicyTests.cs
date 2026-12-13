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
    public void This_repository_s_index_table_stays_below_the_downstream_range()
    {
        // Records from 0900 belong to repositories built on this one, which list them in a table of their own, so a
        // catch-up from here never brings in a duplicate number or a conflicting index row (docs/adr/README.md).
        var index = File.ReadAllLines(Path.Join(RepositoryRoot.Find().FullName, "docs", "adr", "README.md"));
        var firstTable = index
            .SkipWhile(line => !line.StartsWith("| ADR |", StringComparison.Ordinal))
            .TakeWhile(line => line.StartsWith('|'))
            .ToList();
        var numbers = firstTable.SelectMany(line => IndexLink().Matches(line)).Select(match => int.Parse(match.Groups[1].Value[4..8], CultureInfo.InvariantCulture)).ToList();

        numbers.ShouldNotBeEmpty("docs/adr/README.md starts its index with a table headed | ADR |.");
        numbers.Where(number => number >= DownstreamRangeStart).ShouldBeEmpty(
            $"Records {DownstreamRangeStart:D4} and up belong to repositories built on this one; they go in a table of their own at the end of docs/adr/README.md.");
        string.Join('\n', index).ShouldContain($"from {DownstreamRangeStart:D4}", Case.Sensitive, "docs/adr/README.md states the reserved range.");
        RecordName().IsMatch($"ADR-{DownstreamRangeStart:D4}-a-downstream-decision.md").ShouldBeTrue("A downstream record passes the naming rule.");
    }

    private const int DownstreamRangeStart = 900;

    [GeneratedRegex(@"\]\((ADR-[^)]+)\)")]
    private static partial Regex IndexLink();

    [GeneratedRegex(@"^ADR-\d{4}-[a-z0-9]+(-[a-z0-9]+)*\.md$")]
    private static partial Regex RecordName();
}
