using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;
using UmbracoSample.AppHost;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// One port base moves every fixed port of a local stack, so several checkouts can each run their own (LocalPorts in the
/// AppHost, <c>make run PORT_BASE=...</c>), and <c>make e2e PORT_BASE=...</c> tests the stack started with the same base.
/// The AppHost derives the ports in C#, scripts/e2e.sh derives the two it tests in bash, and these tests keep them equal.
/// </summary>
public sealed partial class LocalPortsTests
{
    public static TheoryData<int> Bases => [LocalPorts.MinimumBase, 8000, 43835, 44000, 60000, LocalPorts.MaximumBase];

    [Theory]
    [MemberData(nameof(Bases))]
    public void A_base_gives_distinct_unprivileged_ports_in_one_run(int portBase)
    {
        var ports = LocalPorts.FromBase(portBase).All.Select(entry => entry.Port).ToList();

        ports.Count.ShouldBe(LocalPorts.Span);
        ports.Distinct().Count().ShouldBe(ports.Count, "No two uses share a port.");
        ports.ShouldAllBe(port => port >= 1024 && port <= IPEndPoint.MaxPort);
        ports.ShouldBe(Enumerable.Range(portBase, LocalPorts.Span), "A stack takes the ports from its base up, so bases Span apart never overlap.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(80)]
    [InlineData(LocalPorts.MinimumBase - 1)]
    [InlineData(LocalPorts.MaximumBase + 1)]
    [InlineData(IPEndPoint.MaxPort)]
    public void A_base_that_would_reach_a_privileged_or_invalid_port_is_refused(int portBase) =>
        Should.Throw<ArgumentOutOfRangeException>(() => LocalPorts.FromBase(portBase));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_a_base_the_launch_profiles_decide(string? value) =>
        LocalPorts.FromConfiguration(value).ShouldBeNull();

    [Theory]
    [InlineData("44000x")]
    [InlineData("-44000")]
    [InlineData("44 000")]
    [InlineData("4.4e4")]
    [InlineData("044000")]
    public void A_base_that_is_not_a_whole_number_is_refused_not_ignored(string value) =>
        Should.Throw<ArgumentException>(() => LocalPorts.FromConfiguration(value));

    [Fact]
    public void The_dashboard_settings_name_the_dashboard_ports()
    {
        var ports = LocalPorts.FromConfiguration("44000")!;

        ports.DashboardSettings.ShouldBe(new Dictionary<string, string?>
        {
            ["ASPNETCORE_URLS"] = "https://localhost:44002;http://localhost:44003",
            ["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"] = "https://localhost:44004",
            ["ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL"] = "https://localhost:44005",
        });
    }

    [Fact]
    public void A_port_something_listens_on_is_reported_with_its_use()
    {
        // The OS picks a free port; the test then asks for the stack whose multi-site host would need it.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var taken = ((IPEndPoint)listener.LocalEndpoint).Port;
        if (taken - 1 < LocalPorts.MinimumBase || taken - 1 > LocalPorts.MaximumBase)
        {
            Assert.Skip($"The OS gave port {taken}, which no valid base reaches as its multi-site port.");
        }

        LocalPorts.FromBase(taken - 1).InUse().ShouldContain(("multi-site host", taken));
    }

    [Theory]
    [InlineData(44000)]
    [InlineData(LocalPorts.MinimumBase)]
    [InlineData(LocalPorts.MaximumBase)]
    public void The_e2e_script_tests_the_sites_of_the_stack_with_the_same_base(int portBase)
    {
        var ports = LocalPorts.FromBase(portBase);

        var (flagship, multiSite) = E2eTarget(portBase.ToString(System.Globalization.CultureInfo.InvariantCulture));

        flagship.ShouldBe(ports.Flagship);
        multiSite.ShouldBe(ports.MultiSite);
    }

    [Theory]
    [InlineData(LocalPorts.MinimumBase - 1)]
    [InlineData(LocalPorts.MaximumBase + 1)]
    public void The_e2e_script_refuses_the_bases_the_apphost_refuses(int portBase) =>
        Should.Throw<InvalidOperationException>(() => E2eTarget(portBase.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("044000")]
    [InlineData("08000")]
    [InlineData("44000x")]
    public void The_e2e_script_refuses_the_base_strings_the_apphost_refuses(string portBase)
    {
        Should.Throw<ArgumentException>(() => LocalPorts.FromConfiguration(portBase));
        Should.Throw<InvalidOperationException>(() => E2eTarget(portBase));
    }

    [Fact]
    public void Without_a_base_the_e2e_script_tests_the_ports_the_launch_profiles_give_the_sites()
    {
        var (flagship, multiSite) = E2eTarget(portBase: null);

        flagship.ShouldBe(LaunchProfilePort("UmbracoSample.Flagship"));
        multiSite.ShouldBe(LaunchProfilePort("UmbracoSample.MultiSite"));
        multiSite.ShouldBe(flagship + 1, "The default stack keeps the layout a base gives, so PORT_BASE=<the default> tests it too.");
    }

    /// <summary>
    /// The e2e target is chosen in one place, scripts/e2e.sh, and read in one place, e2e/target.cjs. A port written
    /// anywhere else in the suite is a second default that can silently test another checkout's stack.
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

        var script = File.ReadAllText(Path.Join(root, "scripts", "e2e.sh"));
        PortLiteral().Count(script).ShouldBe(1, "scripts/e2e.sh names the default base once and derives the rest.");
    }

    private static int LaunchProfilePort(string project)
    {
        var path = Path.Join(RepositoryRoot.Find().FullName, "src", project, "Properties", "launchSettings.json");
        using var settings = JsonDocument.Parse(File.ReadAllText(path));
        var url = settings.RootElement.GetProperty("profiles").GetProperty(project).GetProperty("applicationUrl").GetString()!;
        return new Uri(url).Port;
    }

    /// <summary>Runs <c>scripts/e2e.sh --print-target</c>, which needs no container, and reads the two ports it chose.</summary>
    private static (int Flagship, int MultiSite) E2eTarget(string? portBase)
    {
        var startInfo = new ProcessStartInfo("bash", ["scripts/e2e.sh", "--print-target"])
        {
            WorkingDirectory = RepositoryRoot.Find().FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment.Remove("E2E_BASE_URL");
        startInfo.Environment.Remove("E2E_MULTISITE_PORT");
        startInfo.Environment.Remove("PORT_BASE");
        if (portBase is not null)
        {
            startInfo.Environment["PORT_BASE"] = portBase;
        }

        using var script = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start bash.");
        var output = script.StandardOutput.ReadToEndAsync();
        var error = script.StandardError.ReadToEndAsync();

        // ES-043: a bounded wait; printing the target takes milliseconds. The output is read while waiting, so a script
        // that never exits fails here instead of blocking the read.
        if (!script.WaitForExit(TimeSpan.FromSeconds(30)))
        {
            script.Kill(entireProcessTree: true);
            throw new TimeoutException("scripts/e2e.sh --print-target did not exit within 30 seconds.");
        }

        if (script.ExitCode != 0)
        {
            throw new InvalidOperationException($"scripts/e2e.sh --print-target failed: {error.Result}");
        }

        var match = TargetLine().Match(output.Result);
        match.Success.ShouldBeTrue($"Unexpected target line: {output.Result}");
        return (int.Parse(match.Groups["flagship"].Value, System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(match.Groups["multisite"].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"\b4383[5-9]\b")]
    private static partial Regex PortLiteral();

    [GeneratedRegex(@"^e2e target: flagship https?://[^:/]+:(?<flagship>\d+), multi-site host port (?<multisite>\d+) ", RegexOptions.Multiline)]
    private static partial Regex TargetLine();
}
