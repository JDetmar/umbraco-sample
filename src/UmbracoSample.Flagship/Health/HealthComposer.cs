using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Umbraco.Cms.Core.Composing;

namespace UmbracoSample.Flagship.Health;

/// <summary>Registers site-specific health checks.</summary>
public sealed class HealthComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) =>
        builder.Services.AddHealthChecks()
            // ES-043: every check has a deadline. Readiness includes the runtime check; drift has its own endpoint.
            .AddCheck<UmbracoRuntimeHealthCheck>("umbraco-runtime", timeout: TimeSpan.FromSeconds(5))
            .AddCheck<SchemaDriftHealthCheck>("schema-drift", tags: [SchemaDriftHealthCheck.Tag], timeout: TimeSpan.FromSeconds(10));
}

/// <summary>Maps the schema drift endpoint.</summary>
public static class HealthEndpoints
{
    public const string SchemaDriftPath = "/health/schema";

    public static WebApplication MapSchemaDriftEndpoint(this WebApplication app)
    {
        app.MapHealthChecks(SchemaDriftPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(SchemaDriftHealthCheck.Tag),
        });

        return app;
    }

    public const string StartupIndexPath = "/health/index";

    /// <summary>
    /// Maps the start-up index rebuild endpoint: 200 once the rebuild has finished (or this instance has none), 503
    /// before. Like readiness it returns only the overall status.
    /// </summary>
    public static WebApplication MapStartupIndexEndpoint(this WebApplication app)
    {
        app.MapHealthChecks(StartupIndexPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(StartupIndexHealthCheck.Tag),
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        });

        return app;
    }
}
