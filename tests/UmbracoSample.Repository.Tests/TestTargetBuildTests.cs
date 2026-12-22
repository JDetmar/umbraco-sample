using System.Diagnostics;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// <c>make test</c> and <c>make test-integration</c> run <c>dotnet test --no-build</c>, so each depends on
/// <c>build</c>: without it they silently test the previous build, and an edit that breaks a test or does not compile
/// goes unnoticed (ES-052). <c>make validate</c> runs each of its steps as a sub-make through
/// <c>scripts/run-steps.sh</c>, so its <c>test</c> step builds again, up to date (owner ruling on issue 245); these tests
/// check that the build comes before the tests rather than counting builds. <c>make test</c> hands every fast project,
/// the Node tests and the coverage report to the same runner, which runs them all and lists the failures (ES-053); its
/// failure handling is tested on made-up steps in <c>scripts/test/run-steps.test.mjs</c>, and the wiring here.
/// </summary>
public sealed class TestTargetBuildTests
{
    // The solution build only: a CONFIG override does not change this prefix, and the infrastructure solution's build
    // (infra/UmbracoSample.Infra.slnx, in make infra-test) does not match it.
    private const string SolutionBuild = "dotnet build UmbracoSample.slnx";
    private const string TestRun = "dotnet test";
    private const string NodeTests = "node --test \"scripts/test/*.test.mjs\"";

    // The steps of make validate, which issue 245 keeps unchanged.
    private static readonly string[] ValidateSteps = ["lockfiles-check", "format-check", "frontend", "frontend-test", "build", "test", "infra-test", "secrets"];

    // node scripts/coverage-report.mjs <coverage directory> tests/coverage-floors.json: the directory is not matched
    // literally, because COVERAGE_DIR=... on the Make command line reaches the sub-makes.
    private static readonly Regex CoverageReport = new(@"^node scripts/coverage-report\.mjs \S+ tests/coverage-floors\.json\s*$", RegexOptions.Multiline | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    [Theory]
    [InlineData("test")]
    [InlineData("test-integration")]
    public void A_test_target_builds_the_solution_before_it_runs_a_test(string target)
    {
        var commands = DryRun(target);
        var build = commands.IndexOf(SolutionBuild, StringComparison.Ordinal);
        var test = commands.IndexOf(TestRun, StringComparison.Ordinal);

        build.ShouldBeGreaterThanOrEqualTo(0, $"make {target} does not build the solution, so it would test an old build: restore build as its prerequisite ({target}: build).");
        test.ShouldBeGreaterThanOrEqualTo(0, $"make {target} runs no dotnet test.");
        build.ShouldBeLessThan(test, $"make {target} runs a test before it builds the solution: restore build as its prerequisite ({target}: build).");
    }

    [Theory]
    [InlineData("test")]
    [InlineData("validate")]
    public void The_fast_tests_run_every_project_then_the_node_tests_then_the_coverage_report(string target)
    {
        var commands = DryRun(target);
        var build = commands.IndexOf(SolutionBuild, StringComparison.Ordinal);
        build.ShouldBeGreaterThanOrEqualTo(0, $"make {target} does not build the solution: restore build as test's prerequisite (test: build).");

        var lastProject = -1;
        foreach (var project in FastTestProjects())
        {
            var run = commands.IndexOf($"dotnet test --project tests/{project} ", build, StringComparison.Ordinal);
            run.ShouldBeGreaterThanOrEqualTo(0, $"make {target} does not run the fast test project tests/{project} after the solution build: restore test-project-{project} in FAST_TEST_STEPS, and the project's dotnet test in the test-project-% recipe.");
            lastProject = Math.Max(lastProject, run);
        }

        var node = commands.IndexOf(NodeTests, lastProject, StringComparison.Ordinal);
        node.ShouldBeGreaterThanOrEqualTo(0, $"make {target} does not run {NodeTests} after the fast test projects: restore test-scripts after the projects in FAST_TEST_STEPS.");

        CoverageReport.IsMatch(commands[node..]).ShouldBeTrue($"make {target} does not run node scripts/coverage-report.mjs <coverage directory> tests/coverage-floors.json after the Node tests: restore coverage-report last in FAST_TEST_STEPS.");
    }

    [Fact]
    public void A_dry_run_of_validate_reports_no_step_as_passed()
    {
        var commands = DryRun("validate");
        var testSteps = FastTestProjects().Select(project => $"test-project-{project}").Concat(["test-scripts", "coverage-report"]);

        foreach (var (name, step) in ValidateSteps.Select(step => ("validate", step)).Concat(testSteps.Select(step => ("test", step))))
        {
            var status = StatusOf(commands, name, step);
            status.ShouldNotBeNull($"make -n validate prints no summary line \"{name}: {step}: <status>\": restore the step and its run through scripts/run-steps.sh.");
            status.ShouldBe("listed", $"make -n validate reports {name}'s step {step} as \"{status}\", though a dry run runs nothing: restore $(DRY_RUN) on the scripts/run-steps.sh line of make {name}.");
        }

        commands.ShouldContain("validate: dry run, ", Case.Sensitive, "make -n validate does not end with its dry-run line: restore $(DRY_RUN) on the scripts/run-steps.sh line of make validate.");
        commands.ShouldContain("test: dry run, ", Case.Sensitive, "make -n validate does not report make test as a dry run: restore $(DRY_RUN) on the scripts/run-steps.sh line of make test.");
    }

    /// <summary>The fast test projects, found as the Makefile finds them: every tests/*.Tests folder but the integration tests.</summary>
    private static List<string> FastTestProjects()
    {
        var projects = new DirectoryInfo(Path.Combine(RepositoryRoot.Find().FullName, "tests"))
            .GetDirectories("*.Tests")
            .Select(directory => directory.Name)
            .Where(name => !name.EndsWith("Integration.Tests", StringComparison.Ordinal))
            .ToList();
        projects.ShouldNotBeEmpty("No fast test project found under tests/.");
        return projects;
    }

    /// <summary>The status field of the runner's summary line <c>&lt;name&gt;: &lt;step&gt;: &lt;status&gt;</c>, or null.</summary>
    private static string? StatusOf(string commands, string name, string step)
    {
        var prefix = $"{name}: {step}: ";
        return commands.Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
            .Select(line => line[prefix.Length..])
            .FirstOrDefault();
    }

    /// <summary>The commands <c>make -n</c> prints for a target: what it would run, without running it.</summary>
    private static string DryRun(string target)
    {
        var startInfo = new ProcessStartInfo("make", ["-n", target])
        {
            WorkingDirectory = RepositoryRoot.Find().FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment.Remove("ISOLATED");

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start make.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        // ES-043: a bounded wait; a dry run takes well under a second. The output is read while waiting, so a process
        // that never exits fails here instead of blocking the read.
        if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"make -n {target} did not exit within 30 seconds.");
        }

        return process.ExitCode == 0 ? output.Result : throw new InvalidOperationException($"make -n {target} failed: {error.Result}");
    }
}
