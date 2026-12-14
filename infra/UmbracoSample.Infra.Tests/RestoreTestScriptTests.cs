using System.Diagnostics;
using System.Runtime.Versioning;
using Shouldly;

namespace UmbracoSample.Infra.Tests;

/// <summary>
/// Runs scripts/restore-test.sh against stand-ins for az, curl, date and sleep. The az stand-in behaves like the CLI after
/// azure/login: its sign-in lapses during the restore (AADSTS700024, as in runs 47771669635 and 49236611928), and only
/// an az login with a fresh OIDC token renews it.
/// The script runs on a Linux runner, and these tests on Linux and macOS, where bash and executable stand-ins exist.
/// </summary>
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("macos")]
public sealed class RestoreTestScriptTests : IDisposable
{
    private const string ClientId = "11111111-1111-1111-1111-111111111111";
    private const string RequestToken = "request-token-for-the-job";
    private const string FreshAssertion = "eyJfresh.oidc.assertion";

    private readonly DirectoryInfo _stubs = Directory.CreateTempSubdirectory("restore-test-stubs-");

    public RestoreTestScriptTests()
    {
        Stub("az", """
            echo "az $*" >> "$STUB_DIR/calls.log"
            case "$1 $2" in
              "account show") printf '%s\n%s\n%s\n' 11111111-1111-1111-1111-111111111111 22222222-2222-2222-2222-222222222222 33333333-3333-3333-3333-333333333333; exit 0 ;;
              "login --service-principal") [[ "$*" == *"--federated-token eyJfresh.oidc.assertion"* ]] && rm -f "$STUB_DIR/lapsed"; exit 0 ;;
              "account set") exit 0 ;;
            esac
            if [[ -f "$STUB_DIR/lapsed" ]]; then echo "ERROR: AADSTS700024: Client assertion is not within its valid time range." >&2; exit 1; fi
            case "$1 $2 $3" in
              "sql db restore") touch "$STUB_DIR/lapsed"; exit 0 ;;
              "sql db delete") exit 0 ;;
            esac
            case "$1 $2" in
              "account get-access-token") echo "sql.access.token"; exit 0 ;;
              "rest --method")
                if [[ "$*" == *"/start?"* ]]; then echo "/subscriptions/x/executions/check-1"
                elif [[ "$*" == *"properties.status"* ]]; then
                  if [[ -n "${STATUS_LAPSES:-}" ]]; then touch "$STUB_DIR/lapsed"; echo Failed; else echo Succeeded; fi
                else echo "example.azurecr.io/umbraco-sample@sha256:$(printf '0%.0s' {1..64})"; fi
                exit 0 ;;
            esac
            echo "unexpected: az $*" >&2; exit 3
            """);
        Stub("curl", """
            echo "curl $* stdin=$(cat)" >> "$STUB_DIR/calls.log"
            [[ -n "${OIDC_FAILS:-}" ]] && exit 22
            echo '{"count":1,"value":"eyJfresh.oidc.assertion"}'
            """);
        Stub("date", "echo 2026-12-14T06:36:31Z");
        Stub("sleep", "exit 0");
    }

    [Fact]
    public void Signs_in_again_after_the_restore_and_passes()
    {
        var (exitCode, output, error) = Run();

        exitCode.ShouldBe(0, error);
        output.ShouldContain("restore test passed");
        var calls = Calls();
        var restore = calls.FindIndex(call => call.StartsWith("az sql db restore", StringComparison.Ordinal));
        var signIn = calls.FindIndex(call => call.StartsWith("az login", StringComparison.Ordinal));
        restore.ShouldBeGreaterThanOrEqualTo(0);
        signIn.ShouldBeGreaterThan(restore, "the sign-in that renews the lapsed session comes after the restore");
        calls[signIn].ShouldContain($"-u {ClientId}", customMessage: "the same identity azure/login set up");
        calls.FindIndex(call => call.StartsWith("az rest", StringComparison.Ordinal)).ShouldBeGreaterThan(signIn);
        calls.Last().ShouldBe("az sql db delete -g rg -s umbraco-sample-dev-sql-abc123 -n umbraco-restore-test --yes --no-wait");
    }

    [Fact]
    public void Keeps_both_tokens_out_of_arguments_and_masks_the_fresh_one()
    {
        var (exitCode, output, error) = Run();

        exitCode.ShouldBe(0, error);
        var curl = Calls().Single(call => call.StartsWith("curl", StringComparison.Ordinal));
        curl.ShouldContain("&audience=api://AzureADTokenExchange");
        curl.Split(" stdin=")[0].ShouldNotContain(RequestToken);
        curl.ShouldEndWith($"stdin=Authorization: bearer {RequestToken}");
        output.ShouldContain($"::add-mask::{FreshAssertion}");
        output.Replace($"::add-mask::{FreshAssertion}", string.Empty, StringComparison.Ordinal).ShouldNotContain(FreshAssertion);
    }

    [Fact]
    public void Deletes_the_copy_when_the_session_lapses_again_during_the_check()
    {
        var (exitCode, _, error) = Run(("STATUS_LAPSES", "1"));

        exitCode.ShouldBe(1);
        error.ShouldContain("restore check Failed");
        var cleanup = Calls().TakeLast(5).ToList();
        cleanup[1].ShouldStartWith("curl ", customMessage: "a fresh OIDC token for the second sign-in");
        cleanup.Where((_, index) => index != 1).ShouldBe([
            "az sql db delete -g rg -s umbraco-sample-dev-sql-abc123 -n umbraco-restore-test --yes --no-wait",
            $"az login --service-principal -u {ClientId} -t 22222222-2222-2222-2222-222222222222 --federated-token {FreshAssertion} --output none",
            "az account set --subscription 33333333-3333-3333-3333-333333333333",
            "az sql db delete -g rg -s umbraco-sample-dev-sql-abc123 -n umbraco-restore-test --yes --no-wait",
        ]);
    }

    [Fact]
    public void Fails_when_no_fresh_token_can_be_had()
    {
        var (exitCode, output, _) = Run(("OIDC_FAILS", "1"));

        exitCode.ShouldNotBe(0);
        output.ShouldNotContain("restore test passed");
        Calls().ShouldNotContain(call => call.StartsWith("az login", StringComparison.Ordinal));
    }

    public void Dispose() => _stubs.Delete(recursive: true);

    private void Stub(string name, string body)
    {
        var path = Path.Join(_stubs.FullName, name);
        File.WriteAllText(path, "#!/usr/bin/env bash\n" + body + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private List<string> Calls() => [.. File.ReadAllLines(Path.Join(_stubs.FullName, "calls.log"))];

    private (int ExitCode, string Output, string Error) Run(params (string Name, string Value)[] environment)
    {
        var script = Path.GetFullPath(Path.Join(AppContext.BaseDirectory, "../../../../UmbracoSample.Infra/scripts/restore-test.sh"));
        var startInfo = new ProcessStartInfo("bash", [script])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment["PATH"] = _stubs.FullName + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        startInfo.Environment["STUB_DIR"] = _stubs.FullName;
        startInfo.Environment["RESOURCE_GROUP"] = "rg";
        startInfo.Environment["SQL_SERVER_FQDN"] = "umbraco-sample-dev-sql-abc123.database.windows.net";
        startInfo.Environment["DATABASE"] = "umbraco";
        startInfo.Environment["JOB_ID"] = "/subscriptions/33333333-3333-3333-3333-333333333333/resourceGroups/rg/providers/Microsoft.App/jobs/db-user";
        startInfo.Environment["ACTIONS_ID_TOKEN_REQUEST_URL"] = "https://token.example.invalid/idtoken?api-version=2.0";
        startInfo.Environment["ACTIONS_ID_TOKEN_REQUEST_TOKEN"] = RequestToken;
        startInfo.Environment["GITHUB_STEP_SUMMARY"] = Path.Join(_stubs.FullName, "summary.md");
        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start bash.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        // ES-043: a bounded wait; with sleep stubbed out the script finishes in well under a second.
        if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("restore-test.sh did not exit within 30 seconds.");
        }

        return (process.ExitCode, output.Result, error.Result);
    }
}
