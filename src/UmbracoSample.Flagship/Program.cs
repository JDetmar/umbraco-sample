using UmbracoSample.Components;
using UmbracoSample.Components.Themes;
using UmbracoSample.Flagship.Leads;
using UmbracoSample.Flagship.Security;
using UmbracoSample.Hosting.Health;
using UmbracoSample.Hosting.Redirects;
using UmbracoSample.Hosting.Storage;
using UmbracoSample.Hosting.Web;
using UmbracoSample.Security;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Do not advertise the server software (TST-09).
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

// TLS ends at the Container Apps ingress; trust its X-Forwarded-Proto so the site sees HTTPS (back-office sign-in needs it).
builder.Services.AddForwardedHttps();

// Compress the stylesheet and script, never pages (BREACH).
builder.Services.AddStaticAssetCompression();

builder.CreateUmbracoBuilder()
    .AddBackOffice()
    .AddWebsite()
    .AddComposers()
    .AddMediaStorage(builder.Configuration)
    .Build();

// One Data Protection key ring for every replica and revision when configured (ADR 0021).
builder.Services.AddKeyRing(builder.Configuration);

builder.Services.AddLeadSite(builder.Configuration, builder.Environment);

// The hostnames this site serves and the site each names (ADR 0026); an invalid list stops the site here.
var sites = SiteNamesConfiguration.From(builder.Configuration);
builder.Services.AddSingleton(sites);

// Each site's theme comes from configuration; an unknown theme stops the site here (docs/themes.md).
builder.Services.AddSiteThemes(builder.Configuration);

// Parse the redirect maps before booting, so an invalid map stops the site (ES-021).
var redirects = RedirectMiddleware.Load(builder.Environment.ContentRootPath);

WebApplication app = builder.Build();

await app.BootUmbracoAsync();

// Before any Umbraco or security middleware, so they see the visitor's scheme.
app.UseForwardedHeaders();

// Before Umbraco, which serves the static files, so their responses pass through it.
app.UseResponseCompression();

app.UseSecurityHeaders(ThirdPartyAllowlist.Origins, sites);
app.UseRedirectMap(redirects, sites);
app.UseFrontEndBodyLimit();

app.MapDefaultEndpoints();
app.MapSchemaDriftEndpoint();
app.MapStartupIndexEndpoint();
app.MapSiteFiles();

app.UseUmbraco()
    .WithMiddleware(u =>
    {
        u.UseBackOffice();
        u.UseWebsite();

        // After routing, so the lead form's endpoint metadata selects the "lead-form" policy; endpoints without a
        // policy are not limited.
        // The limiter's services exist only when the form is on.
        if (builder.Configuration.GetValue<bool>($"{LeadSiteOptions.Section}:{nameof(LeadSiteOptions.Enabled)}"))
        {
            u.AppBuilder.UseRateLimiter();
        }
    })
    .WithEndpoints(u =>
    {
        u.UseBackOfficeEndpoints();
        u.UseWebsiteEndpoints();
    });

await app.RunAsync();
