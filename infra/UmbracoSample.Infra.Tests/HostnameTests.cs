using System.Collections.Immutable;
using Pulumi;
using Pulumi.Testing;
using Shouldly;

namespace UmbracoSample.Infra.Tests;

/// <summary>
/// Custom hostnames without an edge (ADR 0024): the order of binding, the host filter and its probes, and that the
/// domain stays out of resource names. Pulumi mocks only: no Azure account, no DNS.
/// </summary>
public sealed class HostnameTests
{
    private const string Digest = "ghcr.io/example/umbraco-sample@sha256:1111111111111111111111111111111111111111111111111111111111111111";
    private const string AppFqdn = "umbraco-sample-dev-web.env.region.example";
    private const string EnvironmentId = "/mock/azure-native:app:ManagedEnvironment/umbraco-sample-dev-env";

    private static readonly string[] Hostnames = ["www.sample.example.org", "site-a.sample.example.org"];

    private static readonly SiteSettings Dev = new("dev", 0, 1, 20m, Digest, EnableEdge: false);

    private static readonly SiteSettings DevWithHostnames = Dev with { Hostnames = Hostnames };

    private static SiteSecrets Secrets() => new(
        Output.CreateSecret("mock-admin-password-value"),
        Output.CreateSecret("mock-imaging-hmac-key-value"),
        Output.CreateSecret("admin@example.invalid"),
        Output.CreateSecret("owner@example.invalid"),
        Output.CreateSecret("owners-sql"),
        Output.CreateSecret("00000000-0000-0000-0000-0000000000aa"));

    /// <summary>Each existing certificate was issued for the configured hostname with its label.</summary>
    private static string IssuedFor(string certificateId) =>
        Hostnames.Single(h => certificateId.EndsWith($"-{SiteSettings.HostnameLabel(h)}", StringComparison.Ordinal));

    private static async Task<RecordingMocks> Declare(SiteSettings settings, string certificateState = "absent", Func<string, string>? subject = null)
    {
        var mocks = new RecordingMocks { CertificateState = certificateState, CertificateSubject = subject ?? IssuedFor };
        await Deployment.TestAsync(mocks, new TestOptions { IsPreview = false, ProjectName = "umbraco-sample", StackName = settings.Environment },
            () => new SiteInfrastructure(settings, Secrets()).Outputs);
        return mocks;
    }

    private static ImmutableDictionary<string, object> Map(object value) => value.ShouldBeAssignableTo<ImmutableDictionary<string, object>>()!;

    private static ImmutableDictionary<string, object> Site(RecordingMocks mocks) =>
        mocks.Resources.Where(r => r.Type == "azure-native:app:ContainerApp" && r.Name == "umbraco-sample-dev-web").ShouldHaveSingleItem().Inputs;

    private static ImmutableDictionary<string, object> Ingress(RecordingMocks mocks) => Map(Map(Site(mocks)["configuration"])["ingress"]);

    private static ImmutableDictionary<string, object> Container(RecordingMocks mocks) =>
        Map(((ImmutableArray<object>)Map(Site(mocks)["template"])["containers"]).ShouldHaveSingleItem());

    private static Dictionary<string, object> Env(RecordingMocks mocks) =>
        ((ImmutableArray<object>)Container(mocks)["env"]).Select(Map).ToDictionary(e => (string)e["name"], e => e.GetValueOrDefault("value")!);

    private static List<ImmutableDictionary<string, object>> Domains(RecordingMocks mocks) =>
        Ingress(mocks).TryGetValue("customDomains", out var domains) ? ((ImmutableArray<object>)domains).Select(Map).ToList() : [];

    private static IEnumerable<ImmutableDictionary<string, object>> ProbeGets(RecordingMocks mocks) =>
        ((ImmutableArray<object>)Container(mocks)["probes"]).Select(p => Map(Map(p)["httpGet"]));

    [Fact]
    public async Task Without_hostnames_the_app_is_unchanged()
    {
        var mocks = await Declare(Dev);

        Domains(mocks).ShouldBeEmpty();
        Env(mocks).Keys.ShouldNotContain("AllowedHosts", customMessage: "no host filter until the site has a hostname");
        Env(mocks).Keys.ShouldNotContain(k => k.StartsWith("Site__Hostnames", StringComparison.Ordinal));
        ProbeGets(mocks).ShouldAllBe(g => !g.ContainsKey("httpHeaders"));
        mocks.Resources.ShouldNotContain(r => r.Type == "azure-native:app:ManagedCertificate");
        mocks.Resources.ShouldNotContain(r => r.Name == "check-dns-records" || r.Name.StartsWith("bind-", StringComparison.Ordinal));
        mocks.Runs.ShouldBeEmpty("no certificate to look up");
    }

    [Fact]
    public async Task Before_a_certificate_is_issued_each_hostname_is_added_with_binding_disabled()
    {
        var domains = Domains(await Declare(DevWithHostnames));

        domains.Select(d => (string)d["name"]).ShouldBe(Hostnames);
        domains.ShouldAllBe(d => (string)d["bindingType"] == "Disabled");
        domains.ShouldAllBe(d => !d.ContainsKey("certificateId") || d["certificateId"] == null);
    }

    [Fact]
    public async Task Once_a_certificate_is_issued_the_app_declares_the_binding_itself()
    {
        var domains = Domains(await Declare(DevWithHostnames, certificateState: "Succeeded"));

        domains.ShouldAllBe(d => (string)d["bindingType"] == "SniEnabled");
        domains.Select(d => (string)d["certificateId"]).ShouldBe([
            $"{EnvironmentId}/managedCertificates/umbraco-sample-dev-www",
            $"{EnvironmentId}/managedCertificates/umbraco-sample-dev-site-a",
        ]);
    }

    [Fact]
    public async Task A_certificate_left_from_an_earlier_hostname_with_the_same_label_is_not_bound()
    {
        var domains = Domains(await Declare(DevWithHostnames, "Succeeded", subject: id => IssuedFor(id).Replace(".sample.", ".old.", StringComparison.Ordinal)));

        domains.ShouldAllBe(d => (string)d["bindingType"] == "Disabled");
    }

    [Theory]
    [InlineData("Succeeded", "www.sample.example.org", true)]
    [InlineData("Succeeded", "www.old.example.org", false)]
    [InlineData("Pending", "www.sample.example.org", false)]
    [InlineData("absent", "", false)]
    [InlineData("WARNING: upgrade az\nSucceeded", "www.sample.example.org", false)]
    public void Only_a_certificate_issued_for_the_hostname_counts(string state, string subject, bool issued) =>
        SiteInfrastructure.IsIssuedFor(state == "absent" ? "absent\n" : $"{state}\t{subject}\n", "www.sample.example.org").ShouldBe(issued);

    [Fact]
    public async Task A_certificate_whose_hostname_changes_is_replaced_and_rebound()
    {
        var mocks = await Declare(DevWithHostnames);
        var bind = mocks.Resources.Where(r => r.Name == "bind-www").ShouldHaveSingleItem().Inputs;

        ((ImmutableArray<object>)bind["triggers"]).ShouldContain("www.sample.example.org", "a new hostname under the same label binds again");
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Failed")]
    public async Task A_certificate_that_is_not_issued_is_not_bound(string state) =>
        Domains(await Declare(DevWithHostnames, state)).ShouldAllBe(d => (string)d["bindingType"] == "Disabled");

    [Fact]
    public async Task The_program_asks_azure_for_each_certificate_by_its_id()
    {
        var runs = (await Declare(DevWithHostnames)).Runs.ToList();

        runs.ShouldAllBe(r => r.Command == "bash scripts/certificate-state.sh");
        runs.Select(r => (string)r.Environment["CERTIFICATE_ID"]).Order(StringComparer.Ordinal).ShouldBe([
            $"{EnvironmentId}/managedCertificates/umbraco-sample-dev-site-a",
            $"{EnvironmentId}/managedCertificates/umbraco-sample-dev-www",
        ]);
    }

    [Fact]
    public async Task Each_hostname_gets_a_managed_certificate_validated_by_its_cname_and_named_by_its_label()
    {
        var certificates = (await Declare(DevWithHostnames)).Resources.Where(r => r.Type == "azure-native:app:ManagedCertificate").ToList();

        certificates.Select(c => c.Name).Order(StringComparer.Ordinal).ShouldBe(["umbraco-sample-dev-site-a", "umbraco-sample-dev-www"]);
        foreach (var (_, name, inputs) in certificates)
        {
            inputs["managedCertificateName"].ShouldBe(name);
            Map(inputs["properties"])["domainControlValidation"].ShouldBe("CNAME");
        }

        certificates.Select(c => (string)Map(c.Inputs["properties"])["subjectName"]).Order(StringComparer.Ordinal).ShouldBe(["site-a.sample.example.org", "www.sample.example.org"]);
    }

    [Fact]
    public async Task The_dns_check_is_given_every_hostname_the_apps_address_and_the_verification_id()
    {
        var check = (await Declare(DevWithHostnames)).Resources.Where(r => r.Name == "check-dns-records").ShouldHaveSingleItem().Inputs;
        var environment = Map(check["environment"]);

        check["create"].ShouldBe("bash scripts/check-dns-records.sh");
        environment["HOSTNAMES"].ShouldBe("www.sample.example.org site-a.sample.example.org");
        environment["CNAME_TARGET"].ShouldBe(AppFqdn);
        environment["VERIFICATION_ID"].ShouldBe(RecordingMocks.VerificationId);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("Succeeded")]
    public async Task Each_certificate_has_a_bind_command_whatever_its_state(string state)
    {
        var binds = (await Declare(DevWithHostnames, state)).Resources.Where(r => r.Type == "command:local:Command" && r.Name.StartsWith("bind-", StringComparison.Ordinal)).ToList();

        binds.Select(b => b.Name).Order(StringComparer.Ordinal).ShouldBe(["bind-site-a", "bind-www"]);
        foreach (var (_, _, inputs) in binds)
        {
            inputs["create"].ShouldBe("bash scripts/bind-hostname.sh");
            var environment = Map(inputs["environment"]);
            environment["APP_NAME"].ShouldBe("umbraco-sample-dev-web");
            ((string)environment["CERTIFICATE_ID"]).ShouldStartWith("/mock/azure-native:app:ManagedCertificate/umbraco-sample-dev-");
        }
    }

    [Fact]
    public async Task The_host_filter_admits_the_hostnames_and_the_apps_own_address_and_the_host_reads_the_hostnames()
    {
        var env = Env(await Declare(DevWithHostnames));

        env["AllowedHosts"].ShouldBe($"www.sample.example.org;site-a.sample.example.org;{AppFqdn}");
        env["Site__Hostnames__0"].ShouldBe("www.sample.example.org");
        env["Site__Hostnames__1"].ShouldBe("site-a.sample.example.org");
        env["Umbraco__CMS__WebRouting__UmbracoApplicationUrl"].ShouldBe($"https://{AppFqdn}/", "the application URL is an address the filter admits");
    }

    [Fact]
    public async Task With_hostnames_every_probe_names_the_apps_own_address_as_its_host()
    {
        foreach (var get in ProbeGets(await Declare(DevWithHostnames)))
        {
            var header = Map(((ImmutableArray<object>)get["httpHeaders"]).ShouldHaveSingleItem());
            header["name"].ShouldBe("Host");
            header["value"].ShouldBe(AppFqdn);
        }
    }

    [Fact]
    public async Task The_domain_never_appears_in_a_resource_name()
    {
        var mocks = await Declare(DevWithHostnames);

        mocks.Resources.ShouldAllBe(r => !r.Name.Contains("example.org", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_stack_outputs_the_verification_id_for_the_asuid_records()
    {
        SiteInfrastructure? infrastructure = null;
        await Deployment.TestAsync(new RecordingMocks(), new TestOptions { IsPreview = false, ProjectName = "umbraco-sample", StackName = "dev" },
            () =>
            {
                infrastructure = new SiteInfrastructure(Dev, Secrets());
                return infrastructure.Outputs;
            });

        var id = await Pulumi.Utilities.OutputUtilities.GetValueAsync((Output<string>)infrastructure!.Outputs["customDomainVerificationId"]!);
        id.ShouldBe(RecordingMocks.VerificationId);
    }
}
