using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The secret scan (`make secrets`, ES-024) allows a GUID-valued key only in uSync files, where it is a public item
/// identifier. Every committed uSync file must sit on a path that allowlist names: otherwise a newly saved type whose
/// generated GUID happens to score as high entropy fails `make validate` on a correct change, in every branch of the
/// clone, because the scan reads every local ref. This test fails first when a uSync folder moves or a new one appears.
/// </summary>
public sealed partial class SecretScanPolicyTests
{
    private static readonly string Root = RepositoryRoot.Find().FullName;

    [Fact]
    public void Every_usync_folder_is_on_the_secret_scan_allowlist()
    {
        var allowlisted = UsyncAllowlistPaths();

        var usyncFiles = UsyncFiles();
        usyncFiles.ShouldContain(path => path.StartsWith("src/UmbracoSample.Schema/uSync/Root/", StringComparison.Ordinal),
            "The shared schema (ADR 0025) is among the uSync files this test checks.");
        usyncFiles.ShouldContain(path => path.StartsWith("src/UmbracoSample.Flagship/uSync/v", StringComparison.Ordinal),
            "A host's own uSync folder is among the uSync files this test checks.");

        var uncovered = usyncFiles
            .Where(path => !allowlisted.Any(pattern => pattern.IsMatch(path)))
            .Select(path => path[..path.LastIndexOf('/')])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        uncovered.ShouldBeEmpty(
            "These folders hold uSync files that the uSync allowlist paths in .gitleaks.toml do not match. Widen the uSync allowlist paths there to cover them.");
    }

    [Fact]
    public void The_usync_allowlist_stays_narrow()
    {
        // ES-024: the allowlist is for uSync identifiers only; a GUID-shaped value anywhere else is still scanned.
        string[] outside =
        [
            "src/UmbracoSample.Flagship/appsettings.json",
            "src/UmbracoSample.Flagship/nuget.config",
            "src/UmbracoSample.Flagship/uSync/v17/notes.txt",
            "src/UmbracoSample.Flagship/uSync/Shared/DataTypes/Picker.config",
        ];

        foreach (var pattern in UsyncAllowlistPaths())
        {
            outside.Where(path => pattern.IsMatch(path)).ShouldBeEmpty($"The uSync allowlist path {pattern} matches files outside the uSync folders.");
        }
    }

    /// <summary>
    /// Tracked uSync files: every .config file under a uSync folder, and any .config file that carries a uSync item key,
    /// wherever it lives, so a folder renamed away from "uSync" is still found.
    /// </summary>
    private static List<string> UsyncFiles() =>
        RepositoryRoot.TrackedFiles()
            .Where(path => path.EndsWith(".config", StringComparison.Ordinal))
            .Where(path => path.Contains("/uSync/", StringComparison.Ordinal)
                || (File.Exists(Path.Join(Root, path)) && ItemKey().IsMatch(File.ReadAllText(Path.Join(Root, path)))))
            .ToList();

    /// <summary>
    /// The path patterns of the .gitleaks.toml allowlist entries for uSync files. Gitleaks uses Go's RE2; these patterns
    /// use only syntax that .NET reads the same way. An entry whose paths this cannot read fails here, so a reformatted
    /// entry is never skipped in silence. What gitleaks itself does with the entries is checked against fixtures by
    /// scripts/secrets-allowlist-check.sh under `make secrets`.
    /// </summary>
    private static List<Regex> UsyncAllowlistPaths()
    {
        var entries = File.ReadAllText(Path.Join(Root, ".gitleaks.toml"))
            .Split("[[allowlists]]")
            .Skip(1)
            .Where(entry => entry.Contains("uSync", StringComparison.Ordinal))
            .Select(entry => PathsArray().Matches(entry)
                .SelectMany(paths => LiteralString().Matches(paths.Groups[1].Value))
                .Select(literal => new Regex(literal.Groups[1].Value, RegexOptions.None, TimeSpan.FromSeconds(1)))
                .ToList())
            .ToList();

        entries.ShouldNotBeEmpty(".gitleaks.toml has an allowlist entry for uSync item keys.");
        entries.ShouldAllBe(paths => paths.Count > 0,
            "Every uSync allowlist entry in .gitleaks.toml keeps its paths on one line, as paths = ['''<pattern>'''], so this test can read them.");
        return [.. entries.SelectMany(paths => paths)];
    }

    [GeneratedRegex(@"^paths\s*=\s*\[(.*)\]\s*$", RegexOptions.Multiline)]
    private static partial Regex PathsArray();

    [GeneratedRegex(@"'''(.+?)'''")]
    private static partial Regex LiteralString();

    [GeneratedRegex(@"Key=""[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}""")]
    private static partial Regex ItemKey();
}
