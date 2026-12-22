var builder = DistributedApplication.CreateBuilder(args);

// The database lives only as long as this run: every start installs Umbraco and imports the uSync schema and
// synthetic seed content from source, so local runs and integration tests always begin from Git (ES-027, ES-053).
// Pinned to a cumulative-update tag and its digest (ES-013); CI's container smoke test uses the same image. MCR
// re-points 2022-latest and drops the digests it leaves behind, so a pin on that tag stops resolving.
var sql = builder.AddSqlServer("sql")
    .WithImageTag("2022-CU27-GDR2-ubuntu-22.04")
    .WithImageSHA256("11927f5edc5122658e90b3a80ee36e8aef779310bf771415c1d89271859c73fd");
var db = sql.AddDatabase("umbracoDbDSN", "umbraco");

// The local back-office sign-in, for both hosts: this email, with the password from the umbraco-admin-password user secret
// (CLAUDE.md). The dashboard names the email in each host's back-office link (LinkBackOffice); the password stays a secret
// parameter and is never shown there (ES-024), since `dotnet user-secrets list` already gives it to whoever set it.
const string AdminEmail = "admin@example.com";
var adminPassword = builder.AddParameter("umbraco-admin-password", secret: true);

// The day content governance began (ADR 0018): never-reviewed pages get first due dates spread across the cycle from the
// later of this date and the page's creation. A fixed past date, so every local run and every integration test run works
// from the same setting; each Azure stack sets its own (infra, governanceStartDate).
const string GovernanceStartDate = "2026-12-01";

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
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserEmail", AdminEmail)
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserPassword", adminPassword)
    .WithEnvironment("Umbraco__CMS__Imaging__HMACSecretKey", imagingKey)
    .WithEnvironment("Governance__StartDate", GovernanceStartDate)
    .WaitFor(mapStub)
    .WithEnvironment("Leads__Enabled", "true")
    // Local runs only: e2e posts the form ten times per run (e2e/tests/form-post.mjs), and the decided 3 posts per client per 10 minutes would refuse a
    // second run against the same `make run`. Deployed environments keep the default (LeadFormOptions); the integration
    // tests set it back to 3 to prove the limit.
    .WithEnvironment("Leads__Form__PermitLimit", "100")
    .WithEnvironment("Leads__Map__BaseAddress", mapStub.GetEndpoint("http"))
    .WithEnvironment("Leads__Map__ApiKey", mapApiKey)
    // Local runs and the test stacks only: the integration and e2e suites search from one address (e2e/global-setup.mjs
    // polls the search page until the index is ready), and the decided 30 searches per client per minute would refuse
    // them. Deployed environments keep the default (SearchRateLimitOptions); the integration tests set their own limit.
    .WithEnvironment("Search__RateLimit__PermitLimit", "1000")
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

LinkBackOffice(web, "localhost");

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
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserEmail", AdminEmail)
    .WithEnvironment("Umbraco__CMS__Unattended__UnattendedUserPassword", adminPassword)
    .WithEnvironment("Umbraco__CMS__Imaging__HMACSecretKey", imagingKey)
    .WithEnvironment("Governance__StartDate", GovernanceStartDate)
    .WithEnvironment("AllowedHosts", string.Join(';', [.. multiSites.Select(LocalHostname), "localhost"]))
    // Local runs and the test stacks only: the integration and e2e suites search from one address (e2e/global-setup.mjs
    // polls the search page until the index is ready), and the decided 30 searches per client per minute would refuse
    // them. Deployed environments keep the default (SearchRateLimitOptions); the integration tests set their own limit.
    .WithEnvironment("Search__RateLimit__PermitLimit", "1000")
    // This callback changes every URL on the http endpoint when it runs, so it is registered before BindLocalSites adds
    // the site links, which must stay in the resource list.
    .WithUrlForEndpoint("http", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
    .WithHttpHealthCheck("/health/ready");
BindLocalSites(multiSite, multiSites, site => site);

// On the first site's hostname rather than localhost: browsers keep cookies per hostname, not per port, so a back-office
// sign-in on localhost here would sign the flagship's back office, also on localhost, out. Registered after the callback
// above, like the site links, so it stays in the resource list.
LinkBackOffice(multiSite, LocalHostname(multiSites[0]));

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

// Links the back office's sign-in page in the dashboard's resource list, on the host given, with the admin email in the
// label, so a developer finds where to sign in and as whom without opening the resource's environment variables.
static void LinkBackOffice<T>(IResourceBuilder<T> resource, string host)
    where T : IResourceWithEndpoints =>
    resource.WithUrlForEndpoint("http", http => new() { Url = $"http://{host}:{http.Port}/umbraco", DisplayText = $"Back office ({AdminEmail})" });

static string LocalHostname(string site) => $"{site}.localhost";
