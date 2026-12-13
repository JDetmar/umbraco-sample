using Microsoft.Extensions.Configuration;
using UmbracoSample.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

// `make run PORT_BASE=44000` (and `make schema`) moves every fixed port of this stack together, so several checkouts can
// each run their own stack (LocalPorts). The dashboard's settings replace the launch profile's here, in the AppHost's own
// configuration, because the Aspire CLI applies the profile again on every start whatever the environment says. Unset,
// the launch profiles decide, as for one checkout, in CI and in the integration tests.
var ports = LocalPorts.FromConfiguration(builder.Configuration[LocalPorts.ConfigurationKey]);
if (ports is not null)
{
    var inUse = ports.InUse();
    if (inUse.Count > 0)
    {
        throw new InvalidOperationException(
            $"PORT_BASE={ports.Flagship} needs ports {ports.Flagship} to {ports.Flagship + LocalPorts.Span - 1}, but something already listens on "
            + string.Join(", ", inUse.Select(entry => $"{entry.Port} ({entry.Name})"))
            + $". Choose another PORT_BASE, at least {LocalPorts.Span} ports away from any other stack's.");
    }

    builder.Configuration.AddInMemoryCollection(ports.DashboardSettings);
}

// The database lives only as long as this run: every start installs Umbraco and imports the uSync schema and
// synthetic seed content from source, so local runs and integration tests always begin from Git (ES-027, ES-053).
// Pinned to a cumulative-update tag and its digest (ES-013); CI's container smoke test uses the same image. MCR
// re-points 2022-latest and drops the digests it leaves behind, so a pin on that tag stops resolving.
var sql = builder.AddSqlServer("sql")
    .WithImageTag("2022-CU27-GDR2-ubuntu-22.04")
    .WithImageSHA256("11927f5edc5122658e90b3a80ee36e8aef779310bf771415c1d89271859c73fd");
var db = sql.AddDatabase("umbracoDbDSN", "umbraco");

var adminPassword = builder.AddParameter("umbraco-admin-password", secret: true);

// Umbraco writes a generated image-URL signing key into appsettings.json on first install if none is configured.
// Supplying one per run keeps secrets out of committed configuration (ES-024); deployed environments read theirs
// from Key Vault.
var imagingKey = builder.AddParameter(
    "umbraco-imaging-hmac-key",
    new GenerateParameterDefault { MinLength = 64, Special = false },
    secret: true);

// A local stand-in for the marketing platform (docs/map-api.md), with a key that lives only for this run. The lead
// form is on locally and in the integration tests; deployed environments keep it off until the edge exists (threat model
// 0001, R2), and outside development it refuses to start without the shared key ring (R3, ADR 0021).
var mapApiKey = builder.AddParameter(
    "map-api-key",
    new GenerateParameterDefault { MinLength = 32, Special = false },
    secret: true);
var mapStub = builder.AddDotnetProject("map-stub", "../../tests/UmbracoSample.MapStub/UmbracoSample.MapStub.csproj")
    .WithHttpEndpoint()
    .WithEnvironment("MapStub__ApiKey", mapApiKey)
    .WithEnvironment("MapStub__TestControls", "true")
    .WithHttpHealthCheck("/stub/health");

var web = builder.AddDotnetProject("web", "../UmbracoSample.Flagship/UmbracoSample.Flagship.csproj")
    .WithReference(db)
    .WaitFor(db)
    .WithEnvironment("ConnectionStrings__umbracoDbDSN_ProviderName", "Microsoft.Data.SqlClient")
    .WithEnvironment("Umbraco__CMS__Unattended__InstallUnattended", "true")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserName", "Local Admin")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserEmail", "admin@example.com")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserPassword", adminPassword)
    .WithEnvironment("Umbraco__CMS__Imaging__HMACSecretKey", imagingKey)
    .WaitFor(mapStub)
    .WithEnvironment("Leads__Enabled", "true")
    // Local runs only: e2e posts the form ten times per run (e2e/tests/form-post.mjs), and the decided 3 posts per client per 10 minutes would refuse a
    // second run against the same `make run`. Deployed environments keep the default (LeadFormOptions); the integration
    // tests set it back to 3 to prove the limit.
    .WithEnvironment("Leads__Form__PermitLimit", "100")
    .WithEnvironment("Leads__Map__BaseAddress", mapStub.GetEndpoint("http"))
    .WithEnvironment("Leads__Map__ApiKey", mapApiKey)
    .WithHttpHealthCheck("/health/ready");

// Every other theme (docs/themes.md) on a *.localhost hostname of its own, such as harbour.localhost, so the e2e suite
// renders every component in every theme (e2e/tests/pages.mjs). Each hostname names a site whose theme is the one it is
// named after; localhost keeps the flagship's own theme. Local runs and CI only: deployed sites set their hostnames in
// infra. A fast test (SiteThemeTests) keeps this list, the e2e suite's and SiteTheme.Known the same. With these, the
// flagship runs here with Site:Hostnames set, so a per-site setting it gains must name one of these sites (ADR 0026).
// The dashboard links each of them as "<theme> theme" next to the flagship's own localhost link, which wears its default
// theme; the label says it is the flagship in another theme, not another site (site-a and site-b also wear heather and
// harbour).
string[] otherThemes = ["plain", "heather", "harbour"];
BindLocalSites(web, otherThemes, theme => $"{theme} theme");
foreach (var theme in otherThemes)
{
    web.WithEnvironment($"Site__Themes__Sites__{theme}", theme);
}

// The multi-site host (ADR 0024): site-a and site-b in one Umbraco instance, with its own database on the same server.
// Each site answers on a *.localhost hostname, which browsers resolve to this machine; Site:Hostnames binds each to its
// root (by its first label, ADR 0026) and AllowedHosts refuses any other host, as in dev. localhost stays allowed for the
// health checks, which Aspire sends to the endpoint's own address. localhost names no site, so it shows site-a's pages
// without site-a's theme; the dashboard lists a link per site instead and keeps the localhost one, which still reaches
// the back office, in the resource's details only.
string[] multiSites = ["site-a", "site-b"];
var multiSiteDb = sql.AddDatabase("multisite-db", "multisite");
var multiSite = builder.AddDotnetProject("multisite", "../UmbracoSample.MultiSite/UmbracoSample.MultiSite.csproj")
    .WithReference(multiSiteDb, "umbracoDbDSN")
    .WaitFor(multiSiteDb)
    .WithEnvironment("ConnectionStrings__umbracoDbDSN_ProviderName", "Microsoft.Data.SqlClient")
    .WithEnvironment("Umbraco__CMS__Unattended__InstallUnattended", "true")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserName", "Local Admin")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserEmail", "admin@example.com")
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserPassword", adminPassword)
    .WithEnvironment("Umbraco__CMS__Imaging__HMACSecretKey", imagingKey)
    .WithEnvironment("AllowedHosts", string.Join(';', [.. multiSites.Select(LocalHostname), "localhost"]))
    // This callback changes every URL on the http endpoint when it runs, so it is registered before BindLocalSites adds
    // the site links, which must stay in the resource list.
    .WithUrlForEndpoint("http", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
    .WithHttpHealthCheck("/health/ready");
BindLocalSites(multiSite, multiSites, site => site);

// The sites' proxied ports, which their launch profiles set otherwise (LocalPorts).
if (ports is not null)
{
    web.WithEndpoint("http", endpoint => endpoint.Port = ports.Flagship);
    multiSite.WithEndpoint("http", endpoint => endpoint.Port = ports.MultiSite);
}

// `make schema` edits the shared schema (ADR 0025). uSync's Root folder mode reads and writes only the first folder,
// src/UmbracoSample.Schema, with the lock on shared items lifted, so a back-office save rewrites the shared file instead
// of adding a host override. That mode never reads the host folder, so the site starts without seed content, and only
// settings are exported, so no content is written into the shared folder.
if (string.Equals(builder.Configuration["UMBRACO_SAMPLE_SCHEMA_MODE"], "edit", StringComparison.Ordinal))
{
    web.WithEnvironment("uSync__Settings__FolderMode", "Root")
        .WithEnvironment("uSync__Settings__LockRoot", "false")
        .WithEnvironment("uSync__Settings__ExportOnSave", "Settings");
}

builder.Build().Run();

// Binds each site to its own *.localhost hostname (Site:Hostnames, by its first label, ADR 0026) and links that hostname
// in the dashboard, with the label given for the site, on the resource's allocated http port. One list drives both, so the
// hostnames a host answers on and the links the dashboard shows cannot drift apart.
static void BindLocalSites<T>(IResourceBuilder<T> resource, string[] sites, Func<string, string> label)
    where T : IResourceWithEnvironment, IResourceWithEndpoints
{
    for (var i = 0; i < sites.Length; i++)
    {
        var site = sites[i];
        resource.WithEnvironment($"Site__Hostnames__{i}", LocalHostname(site))
            .WithUrlForEndpoint("http", http => new() { Url = $"http://{LocalHostname(site)}:{http.Port}", DisplayText = label(site) });
    }
}

static string LocalHostname(string site) => $"{site}.localhost";
