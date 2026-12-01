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

    private static async Task<RecordingMocks> Declare(SiteSettings settings, string certificateState = "absent")
    {
        var mocks = new RecordingMocks { CertificateState = certificateState };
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
    public async Task The_deploy_checks_both_records_of_every_hostname_before_the_app_changes()
    {
        var check = (await Declare(DevWithHostnames)).Resources.Where(r => r.Name == "check-dns-records").ShouldHaveSingleItem().Inputs;
        var environment = Map(check["environment"]);

        check["create"].ShouldBe("bash scripts/check-dns-records.sh");
        environment["HOSTNAMES"].ShouldBe("www.sample.example.org site-a.sample.example.org");
        environment["CNAME_TARGET"].ShouldBe(AppFqdn);
        environment["VERIFICATION_ID"].ShouldBe(RecordingMocks.VerificationId);
    }

    [Fact]
    public async Task Each_certificate_is_bound_once_on_its_first_deploy()
    {
        var binds = (await Declare(DevWithHostnames)).Resources.Where(r => r.Type == "command:local:Command" && r.Name.StartsWith("bind-", StringComparison.Ordinal)).ToList();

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
