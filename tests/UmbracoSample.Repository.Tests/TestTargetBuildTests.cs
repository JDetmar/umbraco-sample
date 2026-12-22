using System.Diagnostics;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// <c>make test</c> and <c>make test-integration</c> run <c>dotnet test --no-build</c>, so each depends on
/// <c>build</c>: without it they silently test the previous build, and an edit that breaks a test or does not compile
/// goes unnoticed (ES-052). Make runs a prerequisite once per invocation, so <c>make validate</c>, which names both
/// <c>build</c> and <c>test</c>, still builds the solution once (ES-053).
/// </summary>
public sealed class TestTargetBuildTests
{
    // The solution build only: a CONFIG override does not change this prefix, and the infrastructure solution's build
    // (infra/UmbracoSample.Infra.slnx, in make infra-test) does not match it.
    private const string SolutionBuild = "dotnet build UmbracoSample.slnx";
    private const string TestRun = "dotnet test";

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

    [Fact]
    public void Validate_builds_the_solution_once()
    {
        var commands = DryRun("validate");
        var builds = 0;
        for (var at = commands.IndexOf(SolutionBuild, StringComparison.Ordinal); at >= 0; at = commands.IndexOf(SolutionBuild, at + 1, StringComparison.Ordinal))
        {
            builds++;
        }

        builds.ShouldBe(1, "make validate should build the solution exactly once: build is its prerequisite and test's, and no recipe should build the solution again.");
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
