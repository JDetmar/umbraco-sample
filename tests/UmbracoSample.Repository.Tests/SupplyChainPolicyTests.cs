using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Executable supply-chain rules (ES-013, ES-017, ES-018): they fail the authoritative gate when a rule is broken.
/// </summary>
public sealed partial class SupplyChainPolicyTests
{
    private static readonly string[] NpmDependencySections = ["dependencies", "devDependencies"];

    [Fact]
    public void Third_party_actions_are_pinned_to_a_full_commit_sha()
    {
        var violations = WorkflowFiles()
            .SelectMany(file => UsesLines(file).Select(line => (file.Name, line)))
            .Where(entry => !IsLocalAction(entry.line) && !PinnedUses().IsMatch(entry.line))
            .Select(entry => $"{entry.Name}: {entry.line}")
            .ToList();

        violations.ShouldBeEmpty("ES-017: pin every third-party action as owner/repo@<40-char sha> # <tag>.");
    }

    [Fact]
    public void Every_workflow_declares_top_level_permissions()
    {
        var missing = WorkflowFiles()
            .Where(file => !File.ReadAllLines(file.FullName).Any(line => line.StartsWith("permissions:", StringComparison.Ordinal)))
            .Select(file => file.Name)
            .ToList();

        var broad = WorkflowFiles()
            .Where(file => File.ReadAllLines(file.FullName).Any(line => BroadPermissions().IsMatch(line)))
            .Select(file => file.Name)
            .ToList();

        missing.ShouldBeEmpty("ES-017: every workflow declares least-privilege top-level permissions.");
        broad.ShouldBeEmpty("ES-017: write-all and read-all grant more than any job needs; list each permission.");
    }

    [Fact]
    public void Write_permissions_are_granted_only_to_allowlisted_jobs()
    {
        // (workflow, job, permission): each write grant is reviewed here before it can exist (ES-017).
        (string, string, string)[] allowed = [("ci.yml", "publish", "packages"), ("codeql.yml", "analyze", "security-events"), ("infra.yml", "preview", "id-token"), ("ci.yml", "deploy-dev", "id-token"), ("dev-check.yml", "check", "id-token"), ("restore-test.yml", "restore", "id-token"), ("dependabot-lockfiles.yml", "commit", "permission-contents")];

        var grants = new List<(string, string, string)>();
        foreach (var file in WorkflowFiles())
        {
            string? job = null;
            foreach (var line in File.ReadAllLines(file.FullName))
            {
                var jobMatch = JobHeader().Match(line);
                if (jobMatch.Success)
                {
                    job = jobMatch.Groups[1].Value;
                }

                var grant = WriteGrant().Match(line);
                if (grant.Success)
                {
                    grants.Add((file.Name, job ?? "<top level>", grant.Groups[1].Value));
                }
            }
        }

        grants.ShouldNotBeEmpty();
        grants.Except(allowed).ShouldBeEmpty("ES-017: a new write permission needs review; add it to this allowlist with a reason in the ledger.");
    }

    [Fact]
    public void The_job_that_holds_the_lock_file_app_token_runs_no_repository_code()
    {
        // ADR 0037: the commit job holds a GitHub App token that can push. It may run only the actions and commands listed
        // here, and the diff guard only as the base commit's copy, so the pull request's code never runs with the token.
        // pull_request_target would hand the pull request's code a write token and the repository's secrets (ES-017).
        var lines = File.ReadAllLines(Path.Join(RepositoryRoot.Find().FullName, ".github", "workflows", "dependabot-lockfiles.yml"));
        lines.ShouldNotContain(line => line.Contains("pull_request_target", StringComparison.Ordinal));

        var commitJob = lines.SkipWhile(line => line != "  commit:").Skip(1).TakeWhile(line => !JobHeader().IsMatch(line))
            .Where(line => !line.TrimStart().StartsWith('#'))
            .ToList();
        commitJob.Select(line => UsesAction().Match(line)).Where(match => match.Success).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList()
            .ShouldBe(["actions/checkout", "actions/create-github-app-token", "actions/download-artifact"], customMessage: "ES-017: the job holding the App token uses only these actions.");

        string[] allowedCommands = ["git", "gh"];
        const string guard = "bash \"$GUARD\" \"$PATCH\"";
        var commands = RunBlockLines(commitJob)
            .Where(line => line != guard)
            .SelectMany(line => ShellSeparator().Split(SingleQuoted().Replace(line, "''")))
            .Select(segment => segment.Trim().TrimStart('!').Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).SkipWhile(word => Assignment().IsMatch(word)).FirstOrDefault())
            .OfType<string>()
            .ToList();
        commands.ShouldNotBeEmpty();
        commands.Where(command => !allowedCommands.Contains(command))
            .ShouldBeEmpty("ES-017: the job holding the App token runs only git and gh, and the diff guard as the base commit's copy.");
        commitJob.ShouldContain(line => line.Trim() == guard);
        commitJob.ShouldContain(line => line.Trim() == "git show \"${BASE_SHA}:scripts/lockfiles-apply.sh\" > \"$GUARD\"");
        commitJob.ShouldContain(line => line.Trim() == "BASE_SHA: ${{ github.event.pull_request.base.sha }}");

        lines.Where(line => line.Contains("LOCKFILES_APP_", StringComparison.Ordinal)).Except(commitJob)
            .ShouldBeEmpty("ES-017: only the commit job reads the App's credentials.");
    }

    // The trimmed lines of every `run: |` block in a job's lines, and the command of every one-line `run:`.
    private static IEnumerable<string> RunBlockLines(List<string> job)
    {
        for (var index = 0; index < job.Count; index++)
        {
            var trimmed = job[index].Trim().TrimStart('-').Trim();
            if (!trimmed.StartsWith("run:", StringComparison.Ordinal))
            {
                continue;
            }

            var inline = trimmed["run:".Length..].Trim();
            if (inline != "|" && inline != ">")
            {
                yield return inline;
                continue;
            }

            var indent = job[index].Length - job[index].TrimStart().Length;
            while (index + 1 < job.Count && (job[index + 1].Trim().Length == 0 || job[index + 1].Length - job[index + 1].TrimStart().Length > indent))
            {
                index++;
                if (job[index].Trim().Length > 0)
                {
                    yield return job[index].Trim();
                }
            }
        }
    }

    [Fact]
    public void The_dev_deploy_runs_only_from_main_in_the_dev_environment_one_at_a_time()
    {
        // The dev environment binds the OIDC subject the deploy identity trusts; dropping it, or the main-only
        // condition, would let other runs ask for the deploy identity's token (ADR 0013, threat model 0002 R4).
        var job = JobBlock("ci.yml", "deploy-dev");

        job.ShouldContain("    needs: publish");
        job.ShouldContain("    environment: dev");
        job.ShouldContain("github.ref == 'refs/heads/main'");
        job.ShouldContain("      group: pulumi-${{ matrix.stack }}");
        job.ShouldContain("      cancel-in-progress: false");
        job.ShouldContain("persist-credentials: false");
        job.ShouldContain("steps.current.outputs.deploy == 'true'");
        job.ShouldContain("stack-name: ${{ vars.PULUMI_ORG }}/umbraco-sample/${{ matrix.stack }}");
        JobBlock("infra.yml", "preview").ShouldContain("      group: pulumi-dev");
    }

    [Fact]
    public void Cd_deploys_only_the_dev_stacks_and_sites_dev_only_once_the_owner_enables_it()
    {
        // The delegation envelope lets CD deploy dev and sites-dev only, and sites-dev only after the owner's go for its
        // first up (CLAUDE.md, ADR 0013, ADR 0024). The matrix names no other stack, in the deploy or the daily check.
        foreach (var (file, jobName) in new[] { ("ci.yml", "deploy-dev"), ("dev-check.yml", "check") })
        {
            var job = JobBlock(file, jobName);
            var stacks = StackName().Matches(job).Select(match => match.Groups[1].Value).Distinct().Order().ToList();

            stacks.ShouldBe(["dev", "sites-dev"], $"{file} {jobName} deploys or checks only the dev stacks");
            job.ShouldContain("vars.CD_SITES_DEV_ENABLED == 'true' &&", customMessage: $"{file} {jobName} adds sites-dev only when the owner enables it");
        }
    }

    [Fact]
    public void The_dev_smoke_test_waits_for_the_deployed_image_to_serve()
    {
        // pulumi up returns while the old revision still serves; without the wait the smoke test checks the old code.
        var job = JobBlock("ci.yml", "deploy-dev");
        var wait = job.IndexOf("- name: Wait for the new revision", StringComparison.Ordinal);
        var smoke = job.IndexOf("- name: Smoke test ${{ matrix.stack }}", StringComparison.Ordinal);

        wait.ShouldBeGreaterThan(job.IndexOf("id: up", StringComparison.Ordinal));
        smoke.ShouldBeGreaterThan(wait);
        job[wait..smoke].ShouldContain("steps.up.outputs.siteImage");
    }

    [Fact]
    public void The_daily_dev_check_only_previews_reviewed_code()
    {
        // It borrows the deploy identity (DEV-017), so it must stay read-only, main-only and owner-enabled.
        var job = JobBlock("dev-check.yml", "check");
        var lines = job.Split('\n');

        lines.ShouldContain("    if: vars.CD_DEV_ENABLED == 'true' && vars.DEV_CHECK_ENABLED == 'true' && github.ref == 'refs/heads/main'");
        lines.ShouldContain("    environment: dev");
        lines.ShouldContain("          persist-credentials: false");
        lines.ShouldContain("          expect-no-changes: true");
        lines.ShouldContain("      cancel-in-progress: false");
        lines.ShouldNotContain("      group: pulumi-dev", "a queued check would cancel a queued deploy in a shared group");

        // Only the read-only pulumi/actions commands, and no Pulumi or Azure CLI in run steps.
        lines.Select(line => PulumiCommand().Match(line)).Where(match => match.Success)
            .Select(match => match.Groups[1].Value).Distinct().Order()
            .ShouldBe(["output", "preview"]);
        lines.Where(line => !line.TrimStart().StartsWith('#') && CliInvocation().IsMatch(line))
            .ShouldBeEmpty("run steps in the daily check never call pulumi or az");
    }

    [Fact]
    public void Pulumi_runs_in_ci_never_print_a_property_diff()
    {
        // Actions logs are public; a Pulumi property diff prints systemData, which holds the sign-in name of whoever
        // created or last changed a resource (ADR 0014). PR comments and job summaries are public too.
        var offenders = WorkflowFiles()
            .SelectMany(file => File.ReadAllLines(file.FullName).Select(line => (file.Name, Line: line.Trim())))
            .Where(entry => !entry.Line.StartsWith('#') && PrintsPulumiProperties().IsMatch(entry.Line))
            .Select(entry => $"{entry.Name}: {entry.Line}")
            .ToList();

        offenders.ShouldBeEmpty("Pulumi steps in CI keep diff: false and post nothing to comments or summaries; use Pulumi Cloud or `make infra-preview` for a full diff.");
    }

    [Theory]
    [InlineData("diff: true")]
    [InlineData("diff: 'true'")]
    [InlineData("diff: \"True\"")]
    [InlineData("diff: ${{ inputs.diff }}")]
    [InlineData("comment-on-pr: true")]
    [InlineData("comment-on-summary: true")]
    [InlineData("always-include-summary: true")]
    [InlineData("run: pulumi preview --diff")]
    [InlineData("run: pulumi up --yes --show-secrets")]
    public void The_property_diff_check_catches_each_way_of_turning_it_on(string line) =>
        PrintsPulumiProperties().IsMatch(line).ShouldBeTrue();

    [Theory]
    [InlineData("diff: false")]
    [InlineData("comment-on-pr: false")]
    [InlineData("run: git diff --exit-code")]
    public void The_property_diff_check_allows_the_safe_settings(string line) =>
        PrintsPulumiProperties().IsMatch(line).ShouldBeFalse();

    // Any value other than a literal false turns the input on, including quoted or expression values.
    [GeneratedRegex(@"^(?:diff|comment-on-pr|comment-on-summary|always-include-summary)\s*:\s*(?!false\s*$)\S|pulumi\b.*\s--(?:diff|show-secrets)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PrintsPulumiProperties();

    [Fact]
    public void The_restore_test_runs_only_the_reviewed_script_on_main()
    {
        // It borrows the deploy identity (DEV-017, ADR 0019); everything it does to Azure is in the reviewed script.
        var lines = JobBlock("restore-test.yml", "restore").Split('\n');

        lines.ShouldContain("    if: vars.CD_DEV_ENABLED == 'true' && github.ref == 'refs/heads/main'");
        lines.ShouldContain("    environment: dev");
        lines.ShouldContain("          persist-credentials: false");
        lines.ShouldContain("      cancel-in-progress: false");
        lines.ShouldNotContain("      group: pulumi-dev");
        lines.Where(line => line.TrimStart().StartsWith("command:", StringComparison.Ordinal)).ShouldBe(["          command: output"]);
        lines.Where(line => line.TrimStart().StartsWith("run:", StringComparison.Ordinal)).ShouldBe(["        run: bash infra/UmbracoSample.Infra/scripts/restore-test.sh"]);
        // No other step can act on Azure: only these actions, in this order.
        lines.Where(line => line.TrimStart().StartsWith("- uses:", StringComparison.Ordinal)).Select(line => line.Trim()[8..line.Trim().IndexOf('@', StringComparison.Ordinal)])
            .ShouldBe(["actions/checkout", "azure/login", "pulumi/auth-actions", "pulumi/actions"]);
        lines.ShouldNotContain(line => line.Contains("inlineScript", StringComparison.Ordinal) || line.Contains("shell:", StringComparison.Ordinal));
    }

    private static string JobBlock(string workflow, string job)
    {
        var lines = File.ReadAllLines(Path.Join(RepositoryRoot.Find().FullName, ".github", "workflows", workflow));
        var start = Array.IndexOf(lines, $"  {job}:");
        start.ShouldBeGreaterThanOrEqualTo(0, $"{workflow} has no job {job}");
        var end = Array.FindIndex(lines, start + 1, line => JobHeader().IsMatch(line));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    [Theory]
    [InlineData("frontend")]
    [InlineData("e2e")]
    public void Npm_dependencies_are_exact_and_locked(string folder)
    {
        var root = RepositoryRoot.Find().FullName;
        using var package = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Join(root, folder, "package.json")));

        var ranges = NpmDependencySections
            .Where(section => package.RootElement.TryGetProperty(section, out _))
            .SelectMany(section => package.RootElement.GetProperty(section).EnumerateObject())
            .Where(dependency => !ExactVersion().IsMatch(dependency.Value.GetString() ?? string.Empty))
            .Select(dependency => $"{dependency.Name}@{dependency.Value.GetString()}")
            .ToList();

        ranges.ShouldBeEmpty("ES-013: npm dependencies are pinned to exact versions.");
        RepositoryRoot.TrackedFiles().ShouldContain($"{folder}/package-lock.json", "ES-013: the npm lock file is committed.");
    }

    [Fact]
    public void The_playwright_image_is_pinned_by_digest_and_matches_the_library()
    {
        var root = RepositoryRoot.Find().FullName;
        var from = File.ReadAllLines(Path.Join(root, "e2e", "Dockerfile")).Single(line => line.StartsWith("FROM ", StringComparison.Ordinal));
        using var package = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Join(root, "e2e", "package.json")));
        var library = package.RootElement.GetProperty("devDependencies").GetProperty("@playwright/test").GetString();

        var match = PlaywrightImage().Match(from);
        match.Success.ShouldBeTrue("ES-013: the Playwright image is pinned by tag and sha256 digest.");
        match.Groups["version"].Value.ShouldBe(library, "the browsers in the image must match @playwright/test; update both together.");
    }

    [Fact]
    public void Every_pulumi_step_pins_one_cli_version_and_the_docs_install_that_version()
    {
        var steps = WorkflowFiles()
            .Select(file => (file.Name, Text: File.ReadAllText(file.FullName)))
            .Select(workflow => (workflow.Name, Steps: PulumiActionStep().Count(workflow.Text), Pins: PulumiVersionInput().Matches(workflow.Text)))
            .ToList();
        steps.Where(workflow => workflow.Steps != workflow.Pins.Count)
            .Select(workflow => $"{workflow.Name}: {workflow.Steps} pulumi/actions steps, {workflow.Pins.Count} pulumi-version inputs")
            .ShouldBeEmpty("ES-013: every pulumi/actions step pins the CLI with pulumi-version, or it installs whatever is latest.");

        var pinned = steps.SelectMany(workflow => workflow.Pins.Select(pin => pin.Groups["version"].Value)).Distinct(StringComparer.Ordinal).ToList();
        pinned.Count.ShouldBe(1, $"every Pulumi job runs the same CLI; found {string.Join(", ", pinned)}");
        var version = pinned[0];
        version.ShouldMatch(@"^\d+\.\d+\.\d+$", "ES-013: an exact release, not a range or latest.");

        var root = RepositoryRoot.Find().FullName;
        string[] installGuides = ["CLAUDE.md", Path.Join("docs", "infra-setup.md")];
        foreach (var doc in installGuides)
        {
            PulumiInstall().IsMatch(File.ReadAllText(Path.Join(root, doc)))
                .ShouldBeTrue($"{doc} tells a contributor how to install the Pulumi CLI at the version CI pins.");
        }

        foreach (var doc in installGuides.Append(Path.Join("docs", "dependencies.md")))
        {
            var named = PulumiVersionNamed().Matches(File.ReadAllText(Path.Join(root, doc))).Select(mention => mention.Value).ToList();
            named.ShouldNotBeEmpty($"{doc} names the Pulumi CLI version.");
            named.Where(mention => !mention.EndsWith(version, StringComparison.Ordinal))
                .ShouldBeEmpty($"{doc} names the Pulumi CLI CI pins, {version}, everywhere; update it with the workflows.");
        }
    }

    [Fact]
    public void Every_host_image_builds_on_the_same_base_images_and_dependabot_updates_each()
    {
        // Dependabot updates only the Dockerfiles it lists. The multi-site host's was not listed, so its base images,
        // and the .NET runtime patches in them, fell behind the flagship's unseen (ES-016, ADR 0024).
        var root = RepositoryRoot.Find().FullName;
        var dockerfiles = RepositoryRoot.TrackedFiles().Where(path => SiteDockerfile().IsMatch(path)).Order(StringComparer.Ordinal).ToList();
        dockerfiles.Count.ShouldBeGreaterThan(1);

        var baseImages = dockerfiles.ToDictionary(
            path => path,
            path => string.Join('\n', File.ReadAllLines(Path.Join(root, path)).Where(line => line.StartsWith("FROM ", StringComparison.Ordinal))));
        baseImages.Values.Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(1, $"every host builds on the same digests; update them together: {string.Join("; ", baseImages.Select(entry => $"{entry.Key}: {entry.Value}"))}");

        var watched = DependabotDirectories("docker");
        RepositoryRoot.TrackedFiles().Where(path => IsContainerBuildFile(Path.GetFileName(path)))
            .Select(path => "/" + Path.GetDirectoryName(path)!.Replace('\\', '/'))
            .Where(directory => !watched.Contains(directory))
            .ShouldBeEmpty("ES-016: Dependabot proposes base image updates for every Dockerfile; add its folder to a docker entry.");

        // One base image bump must reach every host's Dockerfile in one pull request, or each pull request fails the
        // check above. Dependabot opens one per directory unless the group sets group-by: dependency-name, and a group
        // limited by update-types never matches a digest bump on an unchanged tag, which has no semver level.
        var hostDirectories = dockerfiles.Select(path => "/" + Path.GetDirectoryName(path)!.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        var entry = DependabotEntries("docker").Where(lines => DirectoriesOf(lines).SetEquals(hostDirectories)).ToList()
            .ShouldHaveSingleItem("ES-016: one docker entry lists every host's directory and no other, so one pull request can update them all.");
        string[] entryKeys = ["directory:", "directories:", "schedule:", "allow:", "ignore:", "open-pull-requests-limit:"];
        var groups = entry.SkipWhile(line => line != "groups:")
            .TakeWhile(line => !entryKeys.Any(key => line.StartsWith(key, StringComparison.Ordinal)))
            .ToList();
        groups.ShouldContain("group-by: dependency-name", "ES-016: the host images' Dependabot group sets group-by: dependency-name, so one pull request updates every host.");
        groups.Where(line => line.StartsWith("update-types:", StringComparison.Ordinal))
            .ShouldBeEmpty("ES-016: the host images' Dependabot group sets no update-types; digest bumps have no semver level and would never be grouped.");
    }

    [Fact]
    public void The_sql_server_image_is_pinned_to_a_fixed_tag_and_digest_shared_by_the_apphost_and_ci()
    {
        var root = RepositoryRoot.Find().FullName;
        var appHost = File.ReadAllText(Path.Join(root, "src", "UmbracoSample.AppHost", "AppHost.cs"));
        var ci = File.ReadAllText(Path.Join(root, ".github", "workflows", "ci.yml"));

        var appHostImage = AppHostSqlImage().Match(appHost);
        var ciImage = CiSqlImage().Match(ci);
        appHostImage.Success.ShouldBeTrue("ES-013: the AppHost's AddSqlServer(\"sql\") chain pins the image with WithImageTag and WithImageSHA256.");
        ciImage.Success.ShouldBeTrue("ES-013: ci.yml pins SQL_IMAGE as mcr.microsoft.com/mssql/server:<tag>@sha256:<digest>.");

        CumulativeUpdateTag().IsMatch(appHostImage.Groups["tag"].Value)
            .ShouldBeTrue("MCR re-points floating tags such as 2022-latest and drops the old digests; pin a cumulative-update tag (ADR 0028).");
        ciImage.Groups["tag"].Value.ShouldBe(appHostImage.Groups["tag"].Value, "CI and the AppHost run the same SQL Server image.");
        ciImage.Groups["digest"].Value.ShouldBe(appHostImage.Groups["digest"].Value, "CI and the AppHost run the same SQL Server image.");
    }

    [GeneratedRegex(@"AddSqlServer\(""sql""\)\s*\.WithImageTag\(""(?<tag>[^""]+)""\)\s*\.WithImageSHA256\(""(?<digest>[0-9a-f]{64})""\)")]
    private static partial Regex AppHostSqlImage();

    [GeneratedRegex(@"^\d{4}-CU\d+(-GDR\d+)?-ubuntu-\d+\.\d+$")]
    private static partial Regex CumulativeUpdateTag();

    [GeneratedRegex(@"SQL_IMAGE:\s*mcr\.microsoft\.com/mssql/server:(?<tag>[^@\s]+)@sha256:(?<digest>[0-9a-f]{64})\s*$", RegexOptions.Multiline)]
    private static partial Regex CiSqlImage();

    [Fact]
    public void Npm_never_runs_install_scripts_and_enforces_the_node_version()
    {
        var root = RepositoryRoot.Find().FullName;
        var frontend = File.ReadAllLines(Path.Join(root, "frontend", ".npmrc"));
        var e2e = File.ReadAllLines(Path.Join(root, "e2e", ".npmrc"));

        frontend.ShouldContain("ignore-scripts=true", "ES-013: dependency install scripts are arbitrary code; none are needed.");
        frontend.ShouldContain("engine-strict=true");
        frontend.ShouldContain("save-exact=true");
        // e2e runs on the Node inside the pinned Playwright image, so it pins the image rather than the engine.
        e2e.ShouldContain("ignore-scripts=true");
        e2e.ShouldContain("save-exact=true");
    }

    [Fact]
    public void Node_engine_range_matches_the_ci_version()
    {
        var root = RepositoryRoot.Find().FullName;
        var ci = File.ReadAllText(Path.Join(root, ".nvmrc")).Trim();
        using var package = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Join(root, "frontend", "package.json")));
        var engine = package.RootElement.GetProperty("engines").GetProperty("node").GetString() ?? string.Empty;
        using var lockFile = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Join(root, "frontend", "package-lock.json")));
        var lockedEngine = lockFile.RootElement.GetProperty("packages").GetProperty("").GetProperty("engines").GetProperty("node").GetString();

        ReleaseVersion().IsMatch(ci).ShouldBeTrue("ES-013: CI installs an exact, non-prerelease Node version from .nvmrc.");
        var range = NodeEngineRange().Match(engine);
        range.Success.ShouldBeTrue("engines is '>=<first LTS of the major> <<major + 1>.0.0' (ADR 0007).");
        var ciVersion = Version.Parse(ci);
        var lower = Version.Parse(range.Groups["lower"].Value);
        lower.Major.ShouldBe(ciVersion.Major, "engines and .nvmrc are on the same Node major.");
        (lower <= ciVersion).ShouldBeTrue(".nvmrc lies inside the engines range.");
        range.Groups["upper"].Value.ShouldBe((ciVersion.Major + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "the range stops at the next major.");
        lockedEngine.ShouldBe(engine, "package-lock.json records the same engines as package.json; regenerate it.");

        var setupNodeSteps = WorkflowFiles().SelectMany(file => File.ReadAllLines(file.FullName)).Count(line => line.Contains("uses: actions/setup-node@", StringComparison.Ordinal));
        var readNvmrc = WorkflowFiles().SelectMany(file => File.ReadAllLines(file.FullName)).Count(line => line.Trim() == "node-version-file: .nvmrc");
        setupNodeSteps.ShouldBeGreaterThan(0);
        readNvmrc.ShouldBe(setupNodeSteps, "every CI setup-node step installs the exact version in .nvmrc.");
    }

    [Fact]
    public void Vulnerability_scans_run_daily_on_main_and_vendor_advisories_on_every_change()
    {
        // A scan that runs only on pushes misses an advisory published on a quiet day, and some vendors publish only as
        // GitHub repository advisories, which `make vuln` cannot see (ES-016, DEV-027).
        var workflows = Path.Join(RepositoryRoot.Find().FullName, ".github", "workflows");
        var daily = File.ReadAllLines(Path.Join(workflows, "advisories.yml")).Select(line => line.Trim()).ToList();

        daily.ShouldContain(line => DailyCron().IsMatch(line), "advisories.yml runs every day.");
        daily.ShouldContain("workflow_dispatch:");
        daily.Where(line => line.StartsWith("- run:", StringComparison.Ordinal))
            .ShouldBe(["- run: make vuln", "- run: make vendor-advisories", "- run: make frontend-audit"], ignoreOrder: true);

        var ci = File.ReadAllLines(Path.Join(workflows, "ci.yml")).Select(line => line.Trim()).ToList();
        ci.ShouldContain("- run: make vuln");
        ci.ShouldContain("- run: make vendor-advisories");
    }

    [Fact]
    public void Dependabot_discovers_nuget_updates_for_every_solution()
    {
        // Dependabot's NuGet entry for / never reached infra/, which UmbracoSample.slnx does not include (ES-016, DEV-027).
        var nugetDirectories = DependabotDirectories("nuget");

        var solutions = RepositoryRoot.TrackedFiles().Where(path => path.EndsWith(".slnx", StringComparison.Ordinal) || path.EndsWith(".sln", StringComparison.Ordinal)).ToList();
        solutions.Count.ShouldBeGreaterThan(1);
        solutions.Select(path => "/" + (Path.GetDirectoryName(path) ?? string.Empty).Replace('\\', '/'))
            .Where(directory => !nugetDirectories.Contains(directory))
            .ShouldBeEmpty("every solution needs a Dependabot nuget entry for its directory");

        // The /infra entry allows only the packages infra pins itself, so each of them must be allowed.
        var root = RepositoryRoot.Find().FullName;
        var lines = File.ReadAllLines(Path.Join(root, ".github", "dependabot.yml")).Select(line => line.Trim()).ToList();
        var entry = lines.IndexOf("directory: /infra");
        entry.ShouldBeGreaterThan(0);
        var allowed = lines.Skip(lines.IndexOf("allow:", entry) + 1)
            .TakeWhile(line => line.StartsWith("- dependency-name:", StringComparison.Ordinal))
            .Select(line => line["- dependency-name:".Length..].Trim().Trim('"'))
            .ToList();
        var pinned = InfraPackageVersion().Matches(File.ReadAllText(Path.Join(root, "infra", "Directory.Packages.props"))).Select(match => match.Groups["name"].Value).ToList();
        pinned.ShouldNotBeEmpty();
        pinned.Where(name => !allowed.Any(pattern => pattern.EndsWith('*') ? name.StartsWith(pattern.TrimEnd('*'), StringComparison.Ordinal) : name == pattern))
            .ShouldBeEmpty("add each package infra/Directory.Packages.props pins to the allow list of Dependabot's /infra entry");
    }

    [Fact]
    public void Package_versions_are_only_set_centrally()
    {
        var violations = RepositoryRoot.Files("*.csproj")
            .Where(file => InlinePackageVersion().IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => file.Name)
            .ToList();

        violations.ShouldBeEmpty("ES-013: package versions belong in Directory.Packages.props only.");
    }

    [Fact]
    public void Every_project_has_a_committed_lock_file()
    {
        // Checks what Git tracks, not what is on disk: restore recreates a missing lock file, so a disk check could never fail.
        var tracked = RepositoryRoot.TrackedFiles().ToHashSet(StringComparer.Ordinal);
        var root = RepositoryRoot.Find().FullName;

        var missing = RepositoryRoot.Files("*.csproj")
            .Select(file => Path.GetRelativePath(root, Path.Join(file.DirectoryName!, "packages.lock.json")).Replace('\\', '/'))
            .Where(lockFile => !tracked.Contains(lockFile))
            .ToList();

        missing.ShouldBeEmpty("ES-013: every project restores from a lock file committed to Git.");
    }

    [Fact]
    public void No_submodule_or_nested_repository_is_committed()
    {
        // The policy tests' disk walk skips any folder holding its own .git, so that a parallel worktree is not read as part of
        // this checkout (issue #161). A committed submodule would be skipped the same way and escape the rules above.
        RepositoryRoot.Gitlinks().ShouldBeEmpty("ES-013: vendor code as a package with a locked version, not as a submodule or nested repository.");
    }

    [Fact]
    public void Committed_app_settings_hold_no_image_signing_key()
    {
        // Umbraco writes a generated HMACSecretKey into appsettings.json on first install when none is configured.
        // Keys come from user secrets locally and Key Vault in Azure (ES-024).
        var violations = RepositoryRoot.Files("appsettings*.json")
            .Where(file => ImageSigningKeyValue().IsMatch(File.ReadAllText(file.FullName)))
            .Select(file => file.Name)
            .ToList();

        violations.ShouldBeEmpty("ES-024: secrets stay out of committed configuration.");
    }

    [Fact]
    public void Pin_check_rejects_tags_and_branches()
    {
        PinnedUses().IsMatch("uses: actions/checkout@v4").ShouldBeFalse();
        PinnedUses().IsMatch("uses: actions/checkout@main").ShouldBeFalse();
        PinnedUses().IsMatch("uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1").ShouldBeTrue();
    }

    [Fact]
    public void Azure_tenant_and_subscription_ids_reach_workflows_only_as_secrets()
    {
        // Actions logs are public. A variable's value is printed wherever a step echoes its inputs or env, and the tenant
        // ID resolves to the tenant's default domain. Secrets are masked everywhere in the log (ES-025).
        var offenders = WorkflowFiles()
            .SelectMany(file => File.ReadAllLines(file.FullName).Select((line, i) => (file.Name, Line: i + 1, Text: line)))
            .Where(l => ExposesAzureId(l.Text))
            .Select(l => $"{l.Name}:{l.Line}")
            .ToList();

        offenders.ShouldBeEmpty("Every tenant or subscription ID input must come from secrets (not vars, env or a literal), so the public log shows ***.");
    }

    [Theory]
    [InlineData("tenant-id: ${{ vars.AZURE_TENANT_ID }}", true)]
    [InlineData("ARM_SUBSCRIPTION_ID: ${{ vars.AZURE_SUBSCRIPTION_ID }}", true)]
    [InlineData("tenant-id: ${{ vars['AZURE_TENANT_ID'] }}", true)]
    [InlineData("subscription-id: ${{ VARS.azure_subscription_id }}", true)]
    [InlineData("ARM_TENANT_ID: ${{ vars.TENANT }}", true)]
    [InlineData("tenant-id: ${{ env.TENANT }}", true)]
    [InlineData("ARM_TENANT_ID: 00000000-0000-0000-0000-000000000000", true)]
    [InlineData("  AZURE_TENANT_ID: ${{ vars.AZURE_TENANT_ID }}", true)]
    [InlineData("tenant-id: ${{ secrets.AZURE_TENANT_ID }}", false)]
    [InlineData("ARM_SUBSCRIPTION_ID: ${{ Secrets['AZURE_SUBSCRIPTION_ID'] }}", false)]
    [InlineData("client-id: ${{ vars.AZURE_DEPLOY_CLIENT_ID }}", false)]
    [InlineData("# the tenant-id input is read from secrets", false)]
    public void The_azure_id_check_accepts_only_secrets(string line, bool flagged) =>
        ExposesAzureId(line).ShouldBe(flagged);

    // A line that sets a tenant or subscription ID (an action input or an env key), or reads one by name from any
    // context, must take it from secrets. Contexts and names are case-insensitive in Actions.
    private static bool ExposesAzureId(string line)
    {
        var code = line.TrimStart();
        if (code.StartsWith('#'))
        {
            return false;
        }

        return (AzureIdKey().IsMatch(code) || AzureIdName().IsMatch(code)) && !FromSecrets().IsMatch(code);
    }

    [GeneratedRegex(@"^(?:tenant-id|subscription-id|[A-Z_]*(?:TENANT|SUBSCRIPTION)_ID)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex AzureIdKey();

    [GeneratedRegex(@"(?:TENANT|SUBSCRIPTION)_ID", RegexOptions.IgnoreCase)]
    private static partial Regex AzureIdName();

    [GeneratedRegex(@"\$\{\{\s*secrets(?:\.[A-Z_]*(?:TENANT|SUBSCRIPTION)_ID|\[\s*'[A-Z_]*(?:TENANT|SUBSCRIPTION)_ID'\s*\])\s*\}\}\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FromSecrets();

    // The directories of every Dependabot entry for an ecosystem, from `directory:` or `directories: [...]`.
    private static HashSet<string> DependabotDirectories(string ecosystem) =>
        DependabotEntries(ecosystem).SelectMany(DirectoriesOf).ToHashSet(StringComparer.Ordinal);

    // The trimmed, non-comment lines of each Dependabot entry for an ecosystem, from its `- package-ecosystem:` line to the next.
    private static List<List<string>> DependabotEntries(string ecosystem)
    {
        var lines = File.ReadAllLines(Path.Join(RepositoryRoot.Find().FullName, ".github", "dependabot.yml"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));
        var entries = new List<List<string>>();
        List<string>? current = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("- package-ecosystem:", StringComparison.Ordinal))
            {
                current = line["- package-ecosystem:".Length..].Trim() == ecosystem ? [] : null;
                if (current is not null)
                {
                    entries.Add(current);
                }
            }
            else
            {
                current?.Add(line);
            }
        }

        return entries;
    }

    // The directories of one Dependabot entry, from `directory:` or `directories: [...]`.
    private static HashSet<string> DirectoriesOf(List<string> entry)
    {
        var directories = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in entry)
        {
            if (line.StartsWith("directory:", StringComparison.Ordinal))
            {
                directories.Add(line["directory:".Length..].Trim().Trim('"'));
            }
            else if (line.StartsWith("directories:", StringComparison.Ordinal))
            {
                directories.UnionWith(line["directories:".Length..].Trim().Trim('[', ']').Split(',').Select(entry => entry.Trim().Trim('"')));
            }
        }

        return directories;
    }

    private static IEnumerable<FileInfo> WorkflowFiles() =>
        new DirectoryInfo(Path.Join(RepositoryRoot.Find().FullName, ".github", "workflows"))
            .EnumerateFiles("*.y*ml");

    private static IEnumerable<string> UsesLines(FileInfo file) =>
        File.ReadAllLines(file.FullName)
            .Select(line => line.Trim().TrimStart('-').Trim())
            .Where(line => line.StartsWith("uses:", StringComparison.Ordinal));

    // Dockerfile, Dockerfile.ci, web.dockerfile and Containerfile all hold FROM lines that Dependabot updates.
    private static bool IsContainerBuildFile(string name) =>
        name.Contains("dockerfile", StringComparison.OrdinalIgnoreCase)
        || name.Contains("containerfile", StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalAction(string usesLine) => usesLine.Contains("uses: ./", StringComparison.Ordinal);

    [GeneratedRegex(@"^\s*command:\s*(\S+)")]
    private static partial Regex PulumiCommand();

    [GeneratedRegex(@"(?:^|[\s;&|(`$])(?:pulumi|az)\s")]
    private static partial Regex CliInvocation();

    [GeneratedRegex(@"^uses:\s+[\w.-]+/[\w./-]+@[0-9a-f]{40}\s+#\s+\S+")]
    private static partial Regex PinnedUses();

    // A string value, not the JSON schema's object definition of the same property.
    [GeneratedRegex(@"""HMACSecretKey""\s*:\s*""[^""]+""", RegexOptions.IgnoreCase)]
    private static partial Regex ImageSigningKeyValue();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$")]
    private static partial Regex ExactVersion();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex ReleaseVersion();

    [GeneratedRegex(@"^>=(?<lower>\d+\.\d+\.\d+) <(?<upper>\d+)\.0\.0$")]
    private static partial Regex NodeEngineRange();

    [GeneratedRegex(@"^FROM mcr\.microsoft\.com/playwright:v(?<version>\d+\.\d+\.\d+)-noble@sha256:[0-9a-f]{64}$")]
    private static partial Regex PlaywrightImage();

    [GeneratedRegex(@"^\s*-?\s*uses:\s*pulumi/actions@", RegexOptions.Multiline)]
    private static partial Regex PulumiActionStep();

    [GeneratedRegex(@"^\s*pulumi-version:\s*(?<version>\S+)", RegexOptions.Multiline)]
    private static partial Regex PulumiVersionInput();

    [GeneratedRegex(@"get\.pulumi\.com \| sh -s -- --version \d+\.\d+\.\d+")]
    private static partial Regex PulumiInstall();

    /// <summary>Every way the docs name the CLI's version: in prose, in the install command and in its check.</summary>
    [GeneratedRegex(@"(Pulumi CLI \(?|get\.pulumi\.com \| sh -s -- --version |pulumi version\s+#\s*v)\d+\.\d+\.\d+")]
    private static partial Regex PulumiVersionNamed();

    [GeneratedRegex(@"^  ([A-Za-z0-9_-]+):\s*$")]
    private static partial Regex JobHeader();

    [GeneratedRegex(@"uses:\s*([^@\s]+)@")]
    private static partial Regex UsesAction();

    // Where one shell command ends and another begins: a pipe, a list operator, a command substitution or a subshell.
    [GeneratedRegex(@"\|\||&&|[|;&`]|\$\(|\(")]
    private static partial Regex ShellSeparator();

    [GeneratedRegex(@"'[^']*'")]
    private static partial Regex SingleQuoted();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*=")]
    private static partial Regex Assignment();

    [GeneratedRegex(@"^\s+([a-z-]+):\s*write\s*(#.*)?$")]
    private static partial Regex WriteGrant();

    [GeneratedRegex(@"^- cron:\s*""\d{1,2} \d{1,2} \* \* \*""$")]
    private static partial Regex DailyCron();

    [GeneratedRegex(@"<PackageVersion Include=""(?<name>[^""]+)""")]
    private static partial Regex InfraPackageVersion();

    [GeneratedRegex(@"^src/[^/]+/Dockerfile$")]
    private static partial Regex SiteDockerfile();

    [GeneratedRegex(@"permissions:\s*(write-all|read-all)")]
    private static partial Regex BroadPermissions();

    [GeneratedRegex(@"""stack"":""([^""]+)""")]
    private static partial Regex StackName();

    [GeneratedRegex(@"<PackageReference\s[^>]*Version\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex InlinePackageVersion();
}
