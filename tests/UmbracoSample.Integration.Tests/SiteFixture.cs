using System.Security.Cryptography;

[assembly: AssemblyFixture(typeof(UmbracoSample.Integration.Tests.SiteFixture))]

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Starts the real Aspire AppHost once per test run: a fresh SQL Server container, an unattended Umbraco install
/// and the uSync first-boot import (ES-006: integration tests exercise the infrastructure they claim to verify).
/// </summary>
public sealed class SiteFixture : IAsyncLifetime
{
    // ES-043: every wait has a deadline. Container pull, install and import can take a few minutes on a cold runner.
    private static readonly TimeSpan StartupDeadline = TimeSpan.FromMinutes(8);

    /// <summary>
    /// About a minute after a cold boot Umbraco rebuilds every Examine index, emptying it for a few seconds. Tests start
    /// once the site reports that rebuild finished (<c>/health/index</c>), so no listing, finder or search is read while
    /// its index is empty. ES-043: polled within the start-up deadline.
    /// </summary>
    private static readonly TimeSpan IndexPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The Front Door ID both hosts trust in this run only, so each lead form or search rate-limit test can name its own
    /// client IP through <c>X-Azure-ClientIP</c> and get its own rate-limit window. Deployed environments keep the ID unset
    /// (R2, DEV-010).
    /// </summary>
    public string FrontDoorId { get; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Site search's limit per client per window on both hosts in this run, pinned here so the admission test knows it.
    /// The AppHost raises the decided 30 to this for local runs (SearchRateLimitOptions). The other search tests come from
    /// one client, this machine: their index polls send at most four searches a second, so under 480 in a window.
    /// </summary>
    public const int SearchPermitLimit = 600;

    /// <summary>
    /// Site search's window in this run: twice the decided minute, so the admission test has room to send its searches on a
    /// slow runner, and short enough that the other search tests stay under <see cref="SearchPermitLimit"/> in it.
    /// </summary>
    public static readonly TimeSpan SearchWindow = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The client secret of each multi-site test editor, for this run only, so a test can sign in as one site's editor
    /// (ADR 0027). The host refuses it outside Development.
    /// </summary>
    public string TestEditorSecret { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    /// <summary>The unattended administrator's email, as the AppHost sets it.</summary>
    public const string AdminEmail = "admin@example.com";

    /// <summary>
    /// The unattended administrator's password for this run only, a throwaway generated here; never logged or persisted.
    /// Tests sign in with it through the back office's own flow (<see cref="BackOffice"/>).
    /// </summary>
    public string AdminPassword { get; } = $"It-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}!";

    private DistributedApplication? _app;

    public HttpClient Web { get; private set; } = null!;

    /// <summary>The multi-site host (ADR 0024). Requests name a site with their Host header, such as site-a.localhost.</summary>
    public HttpClient MultiSite { get; private set; } = null!;

    /// <summary>The local MAP stub: stored leads, the outage switch and the OTLP sink for the site's spans.</summary>
    public HttpClient MapStub { get; private set; } = null!;

    public DistributedApplication App => _app ?? throw new InvalidOperationException("The stack has not started.");

    public async ValueTask InitializeAsync()
    {
        using var deadline = new CancellationTokenSource(StartupDeadline);

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.UmbracoSample_AppHost>(
            [$"Parameters:umbraco-admin-password={AdminPassword}"],
            deadline.Token);

        // The site's spans go to the MAP stub's OTLP sink, quickly, so a test can search them (threat model 0001,
        // information disclosure).
        var stub = builder.CreateResourceBuilder<Aspire.Hosting.Dotnet.DotnetProjectResource>("map-stub");
        builder.CreateResourceBuilder<Aspire.Hosting.Dotnet.DotnetProjectResource>("web")
            .WithEnvironment("Leads__Edge__FrontDoorId", FrontDoorId)
            // The decided limit (LeadFormOptions), which the AppHost raises for local runs; the rate-limit test needs it.
            .WithEnvironment("Leads__Form__PermitLimit", "3")
            .WithEnvironment("Search__PermitLimit", SearchPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("Search__Window", SearchWindow.ToString("c", System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", stub.GetEndpoint("http"))
            .WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")
            .WithEnvironment("OTEL_BSP_SCHEDULE_DELAY", "200")
            // The governance tests create, change and move pages; in Development uSync would export each save into the
            // repository's seed content (research R3 of the page owner spec), so the test stack exports nothing.
            .WithEnvironment("uSync__Settings__ExportOnSave", "None");

        builder.CreateResourceBuilder<Aspire.Hosting.Dotnet.DotnetProjectResource>("multisite")
            .WithEnvironment("Site__TestEditors__ClientSecret", TestEditorSecret)
            // So a search rate-limit test is a client of its own here too.
            .WithEnvironment("Leads__Edge__FrontDoorId", FrontDoorId)
            .WithEnvironment("Search__PermitLimit", SearchPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("Search__Window", SearchWindow.ToString("c", System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("uSync__Settings__ExportOnSave", "None");

        _app = await builder.BuildAsync(deadline.Token);
        await _app.StartAsync(deadline.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("web", deadline.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("multisite", deadline.Token);

        Web = _app.CreateHttpClient("web", "http");
        Web.Timeout = TimeSpan.FromSeconds(60);
        IndexWasPendingWhileReady = await WaitForStartupIndexRebuildAsync(Web, deadline.Token);
        MapStub = _app.CreateHttpClient("map-stub", "http");
        MultiSite = _app.CreateHttpClient("multisite", "http");
        MultiSite.Timeout = TimeSpan.FromSeconds(60);
        await WaitForStartupIndexRebuildAsync(MultiSite, deadline.Token);
    }

    /// <summary>
    /// Whether <c>/health/index</c> answered 503 at a moment <c>/health/ready</c> answered 200: readiness must not wait
    /// for the start-up rebuild, or every cold start would stay out of rotation for a minute (ADR 0023).
    /// </summary>
    public bool IndexWasPendingWhileReady { get; private set; }

    /// <summary>Returns whether the index endpoint was seen pending while readiness was already healthy.</summary>
    private static async Task<bool> WaitForStartupIndexRebuildAsync(HttpClient web, CancellationToken cancellationToken)
    {
        var pendingWhileReady = false;
        var last = "no response";
        try
        {
            while (true)
            {
                using (var index = await web.GetAsync(new Uri("/health/index", UriKind.Relative), cancellationToken))
                {
                    last = $"{(int)index.StatusCode}";
                    if (index.IsSuccessStatusCode)
                    {
                        return pendingWhileReady;
                    }
                }

                using (var ready = await web.GetAsync(new Uri("/health/ready", UriKind.Relative), cancellationToken))
                {
                    pendingWhileReady |= ready.IsSuccessStatusCode;
                }

                await Task.Delay(IndexPollInterval, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"/health/index did not report the start-up index rebuild finished (last: {last}).");
        }
    }

    public async ValueTask DisposeAsync()
    {
        Web?.Dispose();
        MapStub?.Dispose();
        MultiSite?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
