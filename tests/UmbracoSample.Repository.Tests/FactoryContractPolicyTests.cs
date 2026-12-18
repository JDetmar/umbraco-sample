using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The issue-driven factory (ADR 0035) takes `.factory/test.sh` as its proof of done, and that script must run the same
/// fast check CLAUDE.md requires before handoff, `make validate` (ES-053). Its scratch folder `.factory/run/` must stay
/// ignored, or a run commits its working files.
/// </summary>
public sealed class FactoryContractPolicyTests
{
    private static readonly string Root = RepositoryRoot.Find().FullName;

    private static readonly string[] Ignores = [".factory/run/", ".factory/run", "/.factory/run/", "/.factory/run"];

    [Fact]
    public void Factory_test_script_runs_make_validate()
    {
        var lines = CodeLines(".factory/test.sh");

        lines.ShouldContain(
            line => line.Trim() == "make validate",
            ".factory/test.sh must run `make validate` on a line of its own, uncommented: it is the factory's proof of done (ADR 0035, ES-053).");
    }

    [Fact]
    public void Gitignore_ignores_the_factory_run_folder()
    {
        var lines = CodeLines(".gitignore");

        // Compared literally: leading whitespace changes what Git matches.
        lines.ShouldContain(
            line => Ignores.Contains(line),
            ".gitignore must ignore `.factory/run/`, the factory's scratch folder (ADR 0035).");
    }

    private static List<string> CodeLines(string relativePath) =>
        File.ReadAllLines(Path.Combine(Root, relativePath))
            .Select(line => line.TrimEnd())
            .Where(line => !line.TrimStart().StartsWith('#'))
            .ToList();
}
