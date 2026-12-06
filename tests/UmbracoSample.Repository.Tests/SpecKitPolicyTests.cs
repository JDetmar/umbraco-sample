using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Spec Kit is the per-feature spec workflow, under the standard and the framework (ADR 0029). These tests keep it
/// in that place: the generated files are exactly what the locked version generates (ES-017), nothing optional is
/// installed, the constitution cites rules instead of restating them, and every spec carries the sections that tie
/// it to the framework and to the owner's approval.
/// </summary>
public sealed partial class SpecKitPolicyTests
{
    private const int ConstitutionLineCap = 60;

    private static readonly string[] Overrides = ["plan-template.md", "spec-template.md", "tasks-template.md"];

    private static readonly string[] Statuses = ["Draft", "Approved", "Implemented"];

    private static readonly string[] ConstitutionSources =
    [
        "../../docs/engineering-conformance.yml",
        "../../docs/engineering-rigor-framework.md",
        "../../docs/traceability.md",
        "../../docs/adr/README.md",
        "../../CLAUDE.md",
    ];

    private static string Root => RepositoryRoot.Find().FullName;

    [Fact]
    public void Generated_files_are_what_the_locked_version_generates()
    {
        var pin = PinnedVersion().Match(Read("tools", "spec-kit", "pyproject.toml"));
        pin.Success.ShouldBeTrue("tools/spec-kit/pyproject.toml pins specify-cli to one exact version.");
        var version = pin.Groups[1].Value;

        var locked = LockedPackage().Match(Read("tools", "spec-kit", "uv.lock"));
        locked.Success.ShouldBeTrue("uv.lock holds specify-cli.");
        locked.Groups[1].Value.ShouldBe(version, "The lock is resolved from pyproject.toml (make spec-kit-lock).");
        locked.Groups[2].Value.ShouldContain("hash = \"sha256:", customMessage: "The lock carries hashes (ES-013, ES-017).");
        Read("docs", "dependencies.md").ShouldContain($"`specify-cli` {version}", customMessage: "The dependency register names the locked version (ES-015).");

        JsonString(Path.Join(".specify", "init-options.json"), "speckit_version").ShouldBe(version, "Run make spec-kit-refresh after a lock change.");
        JsonString(Path.Join(".specify", "integration.json"), "version").ShouldBe(version);

        var manifests = Directory.GetFiles(Path.Join(Root, ".specify", "integrations"), "*.manifest.json");
        manifests.Length.ShouldBe(2, "One manifest for the shared files and one for the Claude Code commands.");

        var listed = new HashSet<string>(StringComparer.Ordinal);
        var changed = new List<string>();
        foreach (var manifest in manifests)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            document.RootElement.GetProperty("version").GetString().ShouldBe(version);
            foreach (var file in document.RootElement.GetProperty("files").EnumerateObject())
            {
                listed.Add(file.Name);
                var path = Path.Join(Root, file.Name);
                if (!File.Exists(path) || Sha256(path) != file.Value.GetString())
                {
                    changed.Add(file.Name);
                }
            }
        }

        changed.ShouldBeEmpty("Generated Spec Kit files are never edited by hand: tailor in .specify/templates/overrides/ (ADR 0029).");

        // The other direction: nothing sits beside the generated commands, scripts and shipped templates
        // that the generator did not list, so a hand-added file cannot pass as generated.
        var present = Directory.GetDirectories(Path.Join(Root, ".claude", "skills"), "speckit-*")
            .SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(Path.Join(Root, ".specify", "scripts"), "*", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(Path.Join(Root, ".specify", "templates"), "*", SearchOption.TopDirectoryOnly))
            .Select(path => Path.GetRelativePath(Root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();
        present.Count.ShouldBeGreaterThan(9);
        present.Where(path => !listed.Contains(path)).ShouldBeEmpty("Every command, script and shipped template comes from the generator.");
    }

    [Fact]
    public void Nothing_optional_is_installed_and_tailoring_stays_in_the_overrides()
    {
        var specify = Path.Join(Root, ".specify");

        Directory.Exists(Path.Join(specify, "extensions")).ShouldBeFalse("A Spec Kit extension needs an ADR first (ADR 0029).");
        File.Exists(Path.Join(specify, "extensions.yml")).ShouldBeFalse("Extension hooks run commands on their own; none is registered (ADR 0029).");
        Directory.Exists(Path.Join(specify, "presets")).ShouldBeFalse("A Spec Kit preset needs an ADR first (ADR 0029).");

        Directory.GetFiles(Path.Join(specify, "templates", "overrides"))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToArray()
            .ShouldBe(Overrides, customMessage: "The tailored templates are the spec, the plan and the tasks (ADR 0029).");

        JsonString(Path.Join(".specify", "init-options.json"), "feature_numbering")
            .ShouldBe("timestamp", "Timestamp names keep two branches that each add a spec from colliding.");

        var plan = Read(".specify", "templates", "overrides", "plan-template.md");
        plan.ShouldContain("## Deviations");
        plan.ShouldNotContain("Complexity Tracking", customMessage: "ES-038: a plan never justifies its own violation.");

        var tasks = Read(".specify", "templates", "overrides", "tasks-template.md");
        tasks.ShouldContain("**Tests**: Required.");
        tasks.ShouldNotContain("optional", Case.Insensitive, "ES-037: tests are not optional.");

        var spec = Read(".specify", "templates", "overrides", "spec-template.md");
        spec.ShouldContain("**Tests**: Requested for every user story", customMessage: "The tasks command writes test tasks only when the spec asks for them.");
        spec.ShouldContain("## CMS Considerations");
        spec.ShouldContain("## Framework Requirements Touched");
        spec.ShouldContain("## Owner Approval");
    }

    [Fact]
    public void The_constitution_cites_its_sources_and_stays_short()
    {
        var folder = Path.Join(Root, ".specify", "memory");
        var text = File.ReadAllText(Path.Join(folder, "constitution.md"));
        var lines = text.Split('\n');

        lines.Length.ShouldBeLessThanOrEqualTo(ConstitutionLineCap, "The constitution points at rules; it does not hold them (ADR 0029).");

        var links = RelativeLink().Matches(text).Select(match => match.Groups[1].Value).Distinct().ToList();
        links.Where(link => !File.Exists(Path.GetFullPath(Path.Join(folder, link)))).ShouldBeEmpty("Every link in the constitution resolves.");
        ConstitutionSources.Where(source => !links.Contains(source)).ShouldBeEmpty("The constitution links to each source of rules.");

        var principles = PrincipleHeading().Split(text).Skip(1).Select(section => section.Split("\n## ")[0]).ToList();
        principles.ShouldNotBeEmpty();
        principles.Where(principle => !principle.Contains("Source:", StringComparison.Ordinal))
            .ShouldBeEmpty("Every principle names the clause, ADR or document it comes from.");
    }

    [Fact]
    public void Every_spec_has_a_status_and_the_sections_that_tie_it_to_the_framework()
    {
        var specs = Path.Join(Root, "specs");
        if (!Directory.Exists(specs))
        {
            return;
        }

        var problems = new List<string>();
        foreach (var feature in Directory.GetDirectories(specs))
        {
            var name = Path.GetFileName(feature);
            var path = Path.Join(feature, "spec.md");
            if (!File.Exists(path))
            {
                problems.Add($"{name}: no spec.md");
                continue;
            }

            var text = File.ReadAllText(path);
            var status = SpecStatus().Match(text);
            if (!status.Success || !Statuses.Contains(status.Groups[1].Value))
            {
                problems.Add($"{name}: Status is one of {string.Join(", ", Statuses)}");
                continue;
            }

            if (!text.Contains("## CMS Considerations", StringComparison.Ordinal) || !text.Contains("## Framework Requirements Touched", StringComparison.Ordinal))
            {
                problems.Add($"{name}: the CMS and framework sections are missing");
            }

            if (!text.Contains("**Tests**: Requested for every user story", StringComparison.Ordinal))
            {
                problems.Add($"{name}: the spec asks for tests for every story, or the tasks command leaves them out");
            }

            if (status.Groups[1].Value == "Draft")
            {
                if (File.Exists(Path.Join(feature, "plan.md")) || File.Exists(Path.Join(feature, "tasks.md")))
                {
                    problems.Add($"{name}: a plan or task list is written only after the owner approves the spec");
                }

                continue;
            }

            if (text.Contains("NEEDS CLARIFICATION", StringComparison.Ordinal))
            {
                problems.Add($"{name}: an approved spec has no open clarification");
            }

            if (!OwnerApproval().IsMatch(text))
            {
                problems.Add($"{name}: an approved spec records the owner's approval as a date and a link");
            }
        }

        problems.ShouldBeEmpty();
    }

    private static string Read(params string[] path) => File.ReadAllText(Path.Join([Root, .. path]));

    private static string? JsonString(string relativePath, string property)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Join(Root, relativePath)));
        return document.RootElement.GetProperty(property).GetString();
    }

    private static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [GeneratedRegex(@"""specify-cli==(\d+\.\d+\.\d+)""")]
    private static partial Regex PinnedVersion();

    [GeneratedRegex(@"\[\[package\]\]\nname = ""specify-cli""\nversion = ""([^""]+)""\n(.*?)(?=\n\[\[package\]\]|\z)", RegexOptions.Singleline)]
    private static partial Regex LockedPackage();

    [GeneratedRegex(@"\]\((\.[^)#]+)\)")]
    private static partial Regex RelativeLink();

    [GeneratedRegex(@"^### ", RegexOptions.Multiline)]
    private static partial Regex PrincipleHeading();

    [GeneratedRegex(@"^\*\*Status\*\*: (\w+)\s*$", RegexOptions.Multiline)]
    private static partial Regex SpecStatus();

    [GeneratedRegex(@"^- \*\*Approved\*\*: \d{4}-\d{2}-\d{2}, \[[^\]]+\]\(https://[^)]+\)", RegexOptions.Multiline)]
    private static partial Regex OwnerApproval();
}
