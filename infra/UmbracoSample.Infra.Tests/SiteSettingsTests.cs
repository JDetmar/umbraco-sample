using Shouldly;

namespace UmbracoSample.Infra.Tests;

public sealed class SiteSettingsTests
{
    private const string Digest = "ghcr.io/example/umbraco-sample@sha256:1111111111111111111111111111111111111111111111111111111111111111";

    private static readonly string[] OwnerKeys = ["budgetContactEmail", "adminEmail", "sqlAdminGroupName", "sqlAdminGroupObjectId", "umbracoAdminPassword", "imagingHmacKey", "hostnames"];

    private static SiteSettings Valid(string environment = "dev") => new(environment, 0, 1, 20m, Digest, EnableEdge: false);

    [Fact]
    public void Valid_dev_settings_pass() => Should.NotThrow(() => Valid().Validate());

    [Theory]
    [InlineData("spruce")]
    [InlineData("plain")]
    public void A_theme_name_passes(string theme) => Should.NotThrow(() => (Valid() with { Theme = theme }).Validate());

    [Theory]
    [InlineData("Spruce")]
    [InlineData("")]
    [InlineData("../spruce")]
    [InlineData("spruce copper")]
    public void A_malformed_theme_name_is_refused(string theme) =>
        Should.Throw<ArgumentException>(() => (Valid() with { Theme = theme }).Validate()).Message.ShouldContain("theme");

    [Fact]
    public void A_governance_start_date_passes() => Should.NotThrow(() => (Valid() with { GovernanceStartDate = "2026-12-15" }).Validate());

    [Theory]
    [InlineData("")]
    [InlineData("15/12/2026")]
    [InlineData("2026-02-30")]
    [InlineData("2026-12-15T00:00:00Z")]
    public void A_malformed_governance_start_date_is_refused(string date) =>
        Should.Throw<ArgumentException>(() => (Valid() with { GovernanceStartDate = date }).Validate()).Message.ShouldContain("governanceStartDate");

    [Theory]
    [InlineData("Pulumi.dev.yaml")]
    [InlineData("Pulumi.sites-dev.yaml")]
    public void Each_dev_stack_has_a_governance_start_date_and_prod_waits_for_the_owner(string stack)
    {
        // Without it a site reports an error and no due dates (FR-011), so a typo in the key would leave dev unchecked.
        var folder = Path.GetFullPath(Path.Join(AppContext.BaseDirectory, "../../../../UmbracoSample.Infra"));
        File.ReadAllLines(Path.Join(folder, stack)).Select(l => l.Trim())
            .ShouldContain(l => l.StartsWith("umbraco-sample:governanceStartDate: \"", StringComparison.Ordinal));
        File.ReadAllText(Path.Join(folder, "Pulumi.prod.yaml")).ShouldNotContain("governanceStartDate");
    }

    [Fact]
    public void The_map_stub_is_allowed_in_dev_without_an_edge() => Should.NotThrow(() => (Valid() with { MapStub = true }).Validate());

    [Theory]
    [InlineData("staging", false)]
    [InlineData("staging", true)]
    [InlineData("dev", true)]
    public void The_map_stub_is_refused_outside_dev_or_behind_an_edge(string environment, bool edge) =>
        Should.Throw<ArgumentException>(() => (Valid(environment) with { MapStub = true, EnableEdge = edge }).Validate()).Message.ShouldContain("mapStub");

    [Theory]
    [InlineData("ghcr.io/example/umbraco-sample:latest")]
    [InlineData("ghcr.io/example/umbraco-sample:1.0.0")]
    [InlineData("umbraco-sample@sha256:00")]
    [InlineData("ghcr.io/example/umbraco-sample@sha256:ZZ00000000000000000000000000000000000000000000000000000000000000")]
    public void A_mutable_or_malformed_image_reference_is_rejected(string image) =>
        Should.Throw<ArgumentException>(() => (Valid() with { Image = image }).Validate()).Message.ShouldContain("digest");

    [Theory]
    [InlineData("ab")]
    [InlineData("a-site-slug-that-is-too-long")]
    [InlineData("Site")]
    [InlineData("1site")]
    [InlineData("site-")]
    [InlineData("my--site")]
    [InlineData("my_site")]
    public void A_site_slug_must_fit_azure_names(string slug) =>
        Should.Throw<ArgumentException>(() => (Valid() with { SiteSlug = slug }).Validate()).Message.ShouldContain("siteSlug");

    [Theory]
    [InlineData("umbraco-sample")]
    [InlineData("abc")]
    [InlineData("site-sixteen-chr")]
    public void A_short_lower_case_site_slug_is_accepted(string slug) =>
        Should.NotThrow(() => (Valid() with { SiteSlug = slug }).Validate());

    [Theory]
    [InlineData("test")]
    [InlineData("")]
    [InlineData("Prod")]
    public void Only_known_environments_are_accepted(string environment) =>
        Should.Throw<ArgumentException>(() => Valid(environment).Validate());

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(4, 3)]
    [InlineData(0, 0)]
    public void Replica_bounds_must_be_consistent(int min, int max) =>
        Should.Throw<ArgumentException>(() => (Valid() with { MinReplicas = min, MaxReplicas = max }).Validate());

    [Fact]
    public void An_uptime_test_needs_a_warm_replica()
    {
        Should.Throw<ArgumentException>(() => (Valid() with { UptimeTest = true }).Validate()).Message.ShouldContain("uptimeTest");
        Should.NotThrow(() => (Valid() with { UptimeTest = true, MinReplicas = 1 }).Validate());
    }

    [Fact]
    public void Prod_keeps_a_warm_replica() =>
        Should.Throw<ArgumentException>(() => (Valid("prod") with { MinReplicas = 0, EnableEdge = true }).Validate()).Message.ShouldContain("warm");

    [Fact]
    public void Prod_must_sit_behind_the_edge() =>
        Should.Throw<ArgumentException>(() => (Valid("prod") with { MinReplicas = 1 }).Validate()).Message.ShouldContain("edge");

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void A_budget_must_be_positive(int amount) =>
        Should.Throw<ArgumentException>(() => (Valid() with { MonthlyBudget = amount }).Validate());


    [Fact]
    public void Scaling_out_is_refused_until_umbraco_can_share_state() =>
        Should.Throw<ArgumentException>(() => (Valid() with { MaxReplicas = 2 }).Validate()).Message.ShouldContain("DEV-015");

    [Fact]
    public void The_placeholder_digest_is_refused() =>
        Should.Throw<ArgumentException>(() => (Valid() with { Image = "ghcr.io/example/umbraco-sample@sha256:0000000000000000000000000000000000000000000000000000000000000000" }).Validate()).Message.ShouldContain("placeholder");


    [Theory]
    [InlineData("")]
    [InlineData("admin")]
    [InlineData("Admin <admin@example.invalid>")]
    public void Owner_emails_must_be_plain_addresses(string email) =>
        Should.Throw<ArgumentException>(() => SiteSecrets.Email("adminEmail", email)).Message.ShouldContain("adminEmail");

    [Fact]
    public void The_sql_admin_group_needs_a_name_and_an_object_id()
    {
        Should.Throw<ArgumentException>(() => SiteSecrets.NotBlank("sqlAdminGroupName", " "));
        Should.Throw<ArgumentException>(() => SiteSecrets.ObjectId("sqlAdminGroupObjectId", "not-a-guid"));
        SiteSecrets.ObjectId("sqlAdminGroupObjectId", "00000000-0000-0000-0000-0000000000aa").ShouldNotBeEmpty();
    }

    [Fact]
    public void The_image_comes_from_stack_config_first_then_from_cd()
    {
        SiteSettings.ResolveImage("ghcr.io/o/a@sha256:1", "ghcr.io/o/a@sha256:2").ShouldBe("ghcr.io/o/a@sha256:1");
        SiteSettings.ResolveImage(null, "ghcr.io/o/a@sha256:2").ShouldBe("ghcr.io/o/a@sha256:2");
        Should.Throw<ArgumentException>(() => SiteSettings.ResolveImage(" ", "")).Message.ShouldContain("SITE_IMAGE");
    }

    [Fact]
    public void Dev_takes_its_image_from_cd_so_a_stale_stack_file_cannot_roll_it_back()
    {
        var folder = Path.GetFullPath(Path.Join(AppContext.BaseDirectory, "../../../../UmbracoSample.Infra"));
        File.ReadAllText(Path.Join(folder, "Pulumi.dev.yaml")).ShouldNotContain("umbraco-sample:image:");
    }

    [Fact]
    public void Dev_wears_the_spruce_theme_so_a_misspelled_key_cannot_leave_it_plain()
    {
        // The site falls back to plain for an unset theme (docs/themes.md), so a typo in the key would pass silently.
        var folder = Path.GetFullPath(Path.Join(AppContext.BaseDirectory, "../../../../UmbracoSample.Infra"));
        File.ReadAllLines(Path.Join(folder, "Pulumi.dev.yaml")).Select(l => l.Trim()).ShouldContain("umbraco-sample:theme: spruce");
    }

    [Fact]
    public void Committed_stack_files_hold_no_owner_identifying_plain_values()
    {
        var folder = Path.GetFullPath(Path.Join(AppContext.BaseDirectory, "../../../../UmbracoSample.Infra"));
        foreach (var file in Directory.GetFiles(folder, "Pulumi.*.yaml"))
        {
            var lines = File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith('#')).ToArray();
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                System.Text.RegularExpressions.Regex.IsMatch(line, @"[\w.+-]+@[\w-]+\.[\w.]+").ShouldBeFalse($"{Path.GetFileName(file)}: emails are set with --secret (public repository).");
                foreach (var key in OwnerKeys.Where(k => line.Contains($":{k}:", StringComparison.Ordinal)))
                {
                    // Pulumi writes secrets either inline or, as `pulumi config set --secret` does, on the next line.
                    var value = line.Contains("secure:", StringComparison.Ordinal) ? line : i + 1 < lines.Length ? lines[i + 1] : "";
                    value.TrimStart().ShouldStartWith("secure:", customMessage: $"{Path.GetFileName(file)}: {key} must be set with --secret.");
                }
            }
        }
    }

    [Fact]
    public void Hostnames_are_parsed_from_a_comma_separated_setting()
    {
        SiteSettings.ParseHostnames(null).ShouldBeEmpty();
        SiteSettings.ParseHostnames(" ").ShouldBeEmpty();
        SiteSettings.ParseHostnames("www.sample.example.org, site-a.sample.example.org,").ShouldBe(["www.sample.example.org", "site-a.sample.example.org"]);
    }

    [Fact]
    public void Valid_hostnames_pass() =>
        Should.NotThrow(() => (Valid() with { Hostnames = ["www.sample.example.org", "site-a.sample.example.org", "site-b.sample.example.org"] }).Validate());

    [Theory]
    [InlineData("example.org")]
    [InlineData("WWW.sample.example.org")]
    [InlineData("*.sample.example.org")]
    [InlineData("www.sample.example.org.")]
    [InlineData("-www.sample.example.org")]
    [InlineData("www..example.org")]
    [InlineData("www.sample.example.org/path")]
    [InlineData("https://www.sample.example.org")]
    public void A_hostname_that_is_not_a_lower_case_subdomain_is_refused(string hostname) =>
        Should.Throw<ArgumentException>(() => (Valid() with { Hostnames = [hostname] }).Validate()).Message.ShouldContain("hostnames");

    [Fact]
    public void A_hostname_listed_twice_is_refused() =>
        Should.Throw<ArgumentException>(() => (Valid() with { Hostnames = ["www.sample.example.org", "www.sample.example.org"] }).Validate()).Message.ShouldContain("twice");

    [Fact]
    public void Two_hostnames_with_the_same_first_label_are_refused() =>
        Should.Throw<ArgumentException>(() => (Valid() with { Hostnames = ["www.sample.example.org", "www.other.example.org"] }).Validate()).Message.ShouldContain("label");

    [Fact]
    public void More_hostnames_than_the_cap_are_refused() =>
        Should.Throw<ArgumentException>(() => (Valid() with { Hostnames = [.. Enumerable.Range(1, SiteSettings.MaxHostnames + 1).Select(i => $"site{i}.sample.example.org")] }).Validate())
            .Message.ShouldContain("at most");

    [Fact]
    public void Hostnames_are_refused_behind_an_edge() =>
        Should.Throw<ArgumentException>(() => (Valid() with { Hostnames = ["www.sample.example.org"], EnableEdge = true }).Validate()).Message.ShouldContain("edge");

    [Fact]
    public void Hostnames_are_refused_outside_dev() =>
        Should.Throw<ArgumentException>(() => (Valid("staging") with { Hostnames = ["www.sample.example.org"] }).Validate()).Message.ShouldContain("dev only");

    [Fact]
    public void A_hostnames_label_is_its_first_label() => SiteSettings.HostnameLabel("site-a.sample.example.org").ShouldBe("site-a");
}
