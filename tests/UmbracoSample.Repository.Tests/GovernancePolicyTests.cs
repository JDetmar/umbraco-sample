using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Review date is retired in two steps (FR-007, FR-022, research R14). In the first, it stays in the schema, relabelled as
/// no longer used, and no code reads it, so the second step can remove it without changing what any outlet reports.
/// </summary>
public sealed class GovernancePolicyTests
{
    private const string RetiredAlias = "reviewDate";

    /// <summary>Where the alias belongs while the field exists: the schema, the seed content and its generators, and prose.</summary>
    private static readonly string[] AllowedPrefixes =
    [
        "src/UmbracoSample.Schema/uSync/",
        "src/UmbracoSample.Flagship/uSync/v17/Content/",
        "src/UmbracoSample.MultiSite/uSync/v17/Content/",
        "scripts/sample-content.mjs",
        "scripts/multisite-content.mjs",
        "docs/",
        "specs/",
    ];

    /// <summary>Code that must name the alias, each for a reason. The second step (FR-022) empties this list.</summary>
    private static readonly Dictionary<string, string> Exceptions = new(StringComparer.Ordinal)
    {
        ["tests/UmbracoSample.Repository.Tests/GovernancePolicyTests.cs"] = "this test names the alias it looks for",
        ["tests/UmbracoSample.Flagship.Tests/Governance/GovernanceSchemaTests.cs"] = "checks the field keeps its key, alias and editor until it is removed",
        ["tests/UmbracoSample.Integration.Tests/Governance/InheritanceTests.cs"] = "shows an old review date plays no part in the summary",
    };

    [Fact]
    public void No_code_reads_the_retired_review_date()
    {
        var root = RepositoryRoot.Find().FullName;

        RepositoryRoot.TrackedFiles()
            .Where(path => !AllowedPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal)))
            .Where(path => !Exceptions.ContainsKey(path))
            .Where(path => File.Exists(Path.Join(root, path)) && File.ReadAllText(Path.Join(root, path)).Contains(RetiredAlias, StringComparison.Ordinal))
            .ShouldBeEmpty($"Nothing reads {RetiredAlias} once Last reviewed replaces it (FR-007); a file that must name it goes in the exceptions with its reason.");
    }

    [Fact]
    public void Every_exception_still_names_the_alias()
    {
        var root = RepositoryRoot.Find().FullName;

        Exceptions.Keys
            .Where(path => !File.Exists(Path.Join(root, path)) || !File.ReadAllText(Path.Join(root, path)).Contains(RetiredAlias, StringComparison.Ordinal))
            .ShouldBeEmpty("An exception that no longer names the alias is removed from the list, so it cannot hide a new reader.");
    }
}
