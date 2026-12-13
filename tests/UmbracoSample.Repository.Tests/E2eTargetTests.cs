using System.Diagnostics;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Several checkouts can each run their own stack: <c>make run ISOLATED=1</c> starts one beside another in the Aspire
/// CLI's isolated mode, on random ports. So the e2e, Lighthouse and smoke targets never assume a port: they test the
/// stack this checkout runs, which scripts/local-stack.mjs finds through the Aspire CLI (its node tests cover that), or
/// the stack <c>E2E_BASE_URL</c> and <c>E2E_MULTISITE_PORT</c> name together. These tests hold the parts around it.
/// </summary>
public sealed partial class E2eTargetTests
{
    [Fact]
    public void A_named_stack_is_tested_as_named_and_printed()
    {
        var (exitCode, output, _) = PrintTarget(("E2E_BASE_URL", "http://example.test:41000"), ("E2E_MULTISITE_PORT", "41001"));

        exitCode.ShouldBe(0);
        output.ShouldContain("e2e target: flagship http://example.test:41000, multi-site host port 41001; named by E2E_BASE_URL and E2E_MULTISITE_PORT");
    }

    [Theory]
    [InlineData("E2E_BASE_URL", "http://example.test:41000")]
    [InlineData("E2E_MULTISITE_PORT", "41001")]
    public void Half_a_named_stack_is_refused_because_it_would_test_two_stacks(string name, string value)
    {
        var (exitCode, _, error) = PrintTarget((name, value));

        exitCode.ShouldBe(2);
        error.ShouldContain("Give E2E_BASE_URL and E2E_MULTISITE_PORT together");
    }

    /// <summary>
    /// The e2e target is chosen in one place, scripts/e2e.sh, and read in one place, e2e/target.cjs. A port written
    /// anywhere else in the suite or the script is a default that can silently test another checkout's stack.
    /// </summary>
    [Fact]
    public void The_e2e_suite_reads_its_target_in_one_place_and_writes_no_port()
    {
        var root = RepositoryRoot.Find().FullName;
        var suite = RepositoryRoot.TrackedFiles()
            .Where(path => path.StartsWith("e2e/", StringComparison.Ordinal)
                && (path.EndsWith(".mjs", StringComparison.Ordinal) || path.EndsWith(".cjs", StringComparison.Ordinal) || path.EndsWith(".js", StringComparison.Ordinal)))
            .ToList();
        suite.ShouldContain("e2e/target.cjs");

        foreach (var path in suite)
        {
            var text = File.ReadAllText(Path.Join(root, path));
            PortLiteral().IsMatch(text).ShouldBeFalse($"{path} writes a port of the default stack; read the target from e2e/target.cjs.");
            if (path != "e2e/target.cjs")
            {
                text.ShouldNotContain("E2E_BASE_URL", customMessage: $"{path} reads the target itself; import it from e2e/target.cjs.");
                text.ShouldNotContain("E2E_MULTISITE_PORT", customMessage: $"{path} reads the target itself; import it from e2e/target.cjs.");
            }
        }

        foreach (var path in new[] { "scripts/e2e.sh", "scripts/local-stack.mjs", "Makefile" })
        {
            PortLiteral().IsMatch(File.ReadAllText(Path.Join(root, path)))
                .ShouldBeFalse($"{path} names a port of the default stack; the stack this checkout runs may be on any port.");
        }
    }

    [Fact]
    public void Make_run_starts_an_isolated_stack_only_when_asked()
    {
        DryRun("run").ShouldNotContain("--isolated");
        DryRun("run", "ISOLATED=1").ShouldContain("dotnet aspire run --apphost src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj --isolated");
        DryRun("schema", "ISOLATED=1").ShouldContain("UMBRACO_SAMPLE_SCHEMA_MODE=edit dotnet aspire run --apphost src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj --isolated");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("yes")]
    [InlineData("true")]
    public void An_isolated_value_other_than_1_is_refused_rather_than_guessed(string value) =>
        Should.Throw<InvalidOperationException>(() => DryRun("run", $"ISOLATED={value}"))
            .Message.ShouldContain($"ISOLATED must be 1 or unset, not '{value}'");

    /// <summary>
    /// The admin password comes only from the AppHost's user secret, which isolated mode copies (CLAUDE.md). A value
    /// on a command line or in the environment would override it, and the owner could not sign in to that back office.
    /// </summary>
    [Theory]
    [InlineData("run")]
    [InlineData("run", "ISOLATED=1")]
    [InlineData("schema")]
    [InlineData("schema", "ISOLATED=1")]
    public void No_way_of_starting_a_stack_passes_the_admin_password(params string[] arguments)
    {
        var commands = DryRun(arguments);

        commands.ShouldNotContain("umbraco-admin-password", Case.Insensitive);
        commands.ShouldNotContain("UnattendedUserPassword", Case.Insensitive);
    }

    /// <summary>Runs <c>scripts/e2e.sh --print-target</c>, which needs no container, with the given environment.</summary>
    private static (int ExitCode, string Output, string Error) PrintTarget(params (string Name, string Value)[] environment)
    {
        var startInfo = Start("bash", "scripts/e2e.sh", "--print-target");
        startInfo.Environment.Remove("E2E_BASE_URL");
        startInfo.Environment.Remove("E2E_MULTISITE_PORT");
        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        return Run(startInfo);
    }

    /// <summary>The commands <c>make -n</c> prints for a target: what it would run, without running it.</summary>
    private static string DryRun(params string[] arguments)
    {
        var startInfo = Start("make", ["-n", .. arguments]);
        startInfo.Environment.Remove("ISOLATED");
        var (exitCode, output, error) = Run(startInfo);
        return exitCode == 0 ? output : throw new InvalidOperationException($"make -n {string.Join(' ', arguments)} failed: {error}");
    }

    private static ProcessStartInfo Start(string file, params string[] arguments) =>
        new(file, arguments)
        {
            WorkingDirectory = RepositoryRoot.Find().FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

    private static (int ExitCode, string Output, string Error) Run(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start {startInfo.FileName}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        // ES-043: a bounded wait; each of these takes well under a second. The output is read while waiting, so a
        // process that never exits fails here instead of blocking the read.
        if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{startInfo.FileName} {string.Join(' ', startInfo.ArgumentList)} did not exit within 30 seconds.");
        }

        return (process.ExitCode, output.Result, error.Result);
    }

    [GeneratedRegex(@"\b4383[5-9]\b")]
    private static partial Regex PortLiteral();
}
