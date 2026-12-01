using Microsoft.Extensions.Diagnostics.HealthChecks;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Sync;
using Umbraco.Cms.Infrastructure.Examine;

namespace UmbracoSample.Flagship.Health;

/// <summary>Where this instance is in the Examine rebuild that Umbraco runs once after start-up.</summary>
public enum StartupIndexPhase
{
    /// <summary>Umbraco has not finished starting, or the rebuild is still in its start-up delay.</summary>
    Waiting,

    /// <summary>The indexes are being cleared and filled; listings, finders and search may be empty or partial.</summary>
    Rebuilding,

    /// <summary>The rebuild has finished.</summary>
    Complete,

    /// <summary>This instance does not rebuild (it is not Umbraco's main domain), so there is nothing to wait for.</summary>
    Skipped,

    /// <summary>The rebuild threw; the indexes may be incomplete until the next rebuild.</summary>
    Failed,
}

/// <summary>
/// Tracks the start-up index rebuild so it can be observed (<c>/health/index</c>): tests wait for it instead of a fixed
/// sleep, and an operator can see when listings and search are complete after a deploy. One per process.
/// </summary>
public sealed class StartupIndexRebuildState
{
    private int _phase = (int)StartupIndexPhase.Waiting;
    private int _started;

    public StartupIndexPhase Phase => (StartupIndexPhase)Volatile.Read(ref _phase);

    /// <summary>The running rebuild, for tests; completed before it starts.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Claims the one start-up rebuild of this process; false if it was already claimed.</summary>
    public bool TryStart() => Interlocked.CompareExchange(ref _started, 1, 0) == 0;

    public void Set(StartupIndexPhase phase) => Volatile.Write(ref _phase, (int)phase);

    internal void Track(Task rebuild) => Completion = rebuild;
}

/// <summary>The delay before the start-up rebuild. Umbraco's own handler waits one minute, and this keeps it.</summary>
public sealed record StartupIndexRebuildSchedule(TimeSpan Delay)
{
    public static readonly StartupIndexRebuildSchedule Default = new(TimeSpan.FromMinutes(1));
}

/// <summary>
/// Does what Umbraco's <see cref="RebuildOnStartedHandler"/> does, and records when it has finished: once the
/// application has started, after the same one-minute delay, it rebuilds every index on a cold boot and only empty ones
/// otherwise. Umbraco's handler queues the rebuild and returns, so nothing outside it can tell when the indexes are full
/// again; this one runs the same rebuild on its own background task and records each phase.
/// </summary>
public sealed partial class TrackedStartupIndexRebuildHandler(
    StartupIndexRebuildState state,
    StartupIndexRebuildSchedule schedule,
    ISyncBootStateAccessor syncBootStateAccessor,
    IIndexRebuilder indexRebuilder,
    IRuntimeState runtimeState,
    IHostApplicationLifetime lifetime,
    ILogger<TrackedStartupIndexRebuildHandler> logger) : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        // Same guards as Umbraco's handler: only a running site rebuilds, and only once per process (the notification
        // is published again on restart).
        if (runtimeState.Level != RuntimeLevel.Run || !state.TryStart())
        {
            return Task.CompletedTask;
        }

        // Not on the notification's own context: the rebuild must not carry a request or scope into a background thread.
        using (ExecutionContext.SuppressFlow())
        {
            state.Track(Task.Run(() => RebuildAsync(lifetime.ApplicationStopping), CancellationToken.None));
        }

        return Task.CompletedTask;
    }

    private async Task RebuildAsync(CancellationToken stopping)
    {
        try
        {
            await Task.Delay(schedule.Delay, stopping);

            // If it's not a cold boot, only rebuild empty ones (as Umbraco does).
            var onlyEmptyIndexes = syncBootStateAccessor.GetSyncBootState() != SyncBootState.ColdBoot;
            state.Set(StartupIndexPhase.Rebuilding);
            // Umbraco's own handler queues the rebuild on its background queue, which hands the populators the host's
            // stopping token. Running it inline here (so its end can be observed) gives the rebuilder no token: stopping
            // cancels the delay above, but a rebuild already under way runs until the process exits. The outcome is the
            // same as Umbraco cancelling between populators, a partial index; an exception from disposed services lands
            // as Failed (ADR 0023, Consequences).
            var result = await indexRebuilder.RebuildIndexesAsync(onlyEmptyIndexes, TimeSpan.Zero, useBackgroundThread: false);

            // A failed attempt here means the rebuilder may not run on this instance (it is not the main domain).
            state.Set(result.Success ? StartupIndexPhase.Complete : StartupIndexPhase.Skipped);
            LogFinished(logger, state.Phase);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Shutting down before the rebuild ran; nothing to report.
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Any other failure is reported through the health check; out of memory is left to the runtime.
            state.Set(StartupIndexPhase.Failed);
            LogFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Start-up index rebuild finished: {Phase}.")]
    private static partial void LogFinished(ILogger logger, StartupIndexPhase phase);

    [LoggerMessage(Level = LogLevel.Error, Message = "Start-up index rebuild failed; listings and search may be incomplete.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>
/// Reports the start-up index rebuild on <c>/health/index</c>. It is not part of readiness: an instance serves pages
/// while its indexes rebuild, as it always has, and taking it out of rotation for that minute would turn every cold
/// start into an outage.
/// </summary>
public sealed class StartupIndexHealthCheck(StartupIndexRebuildState state) : IHealthCheck
{
    public const string Tag = "index";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(Evaluate(state.Phase));

    /// <summary>
    /// Pure, so every phase is unit-tested. Waiting and rebuilding are Degraded, not Unhealthy: they are expected for a
    /// minute after every start, and the health check service logs every Unhealthy result as an error. The endpoint maps
    /// Degraded to 503 as well.
    /// </summary>
    /// <remarks>
    /// Complete means the rebuild ran, not that every document indexed: Umbraco logs and swallows a populator's error,
    /// and returns success without rebuilding when another full rebuild (for example one started in the back office) is
    /// already running. Skipped means this instance is not Umbraco's main domain and keeps no indexes of its own to wait
    /// for; the site runs as a single server (ServerRoleComposer), so that does not happen in this repository today.
    /// </remarks>
    public static HealthCheckResult Evaluate(StartupIndexPhase phase) => phase switch
    {
        StartupIndexPhase.Complete => HealthCheckResult.Healthy("The start-up index rebuild has finished."),
        StartupIndexPhase.Skipped => HealthCheckResult.Healthy("This instance does not rebuild indexes at start-up."),
        StartupIndexPhase.Waiting => HealthCheckResult.Degraded("The start-up index rebuild has not run yet."),
        StartupIndexPhase.Rebuilding => HealthCheckResult.Degraded("The indexes are rebuilding; listings and search may be incomplete."),
        StartupIndexPhase.Failed => HealthCheckResult.Unhealthy("The start-up index rebuild failed; listings and search may be incomplete."),
        _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, "Unknown start-up index phase."),
    };
}

/// <summary>
/// Swaps Umbraco's start-up rebuild handler for <see cref="TrackedStartupIndexRebuildHandler"/>. It runs after
/// Umbraco's Examine composer, which registers the handler it replaces.
/// </summary>
[ComposeAfter(typeof(AddExamineComposer))]
public sealed class StartupIndexComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.ReplaceStartupIndexRebuild();
        builder.Services.AddHealthChecks()
            .AddCheck<StartupIndexHealthCheck>(
                "startup-index-rebuild",
                tags: [StartupIndexHealthCheck.Tag, HealthCheckTags.NotForReadiness],
                timeout: TimeSpan.FromSeconds(5));
    }
}

public static class StartupIndexServiceCollectionExtensions
{
    /// <summary>
    /// Removes Umbraco's <see cref="RebuildOnStartedHandler"/> and registers the tracked one. Throws if Umbraco's handler
    /// is not registered, so an Umbraco upgrade that renames or moves it stops the site at start-up rather than running
    /// two rebuilds or none.
    /// </summary>
    public static IServiceCollection ReplaceStartupIndexRebuild(this IServiceCollection services)
    {
        var handlerType = typeof(INotificationAsyncHandler<UmbracoApplicationStartedNotification>);
        var umbracos = services
            .Where(d => d.ServiceType == handlerType && d.ImplementationType == typeof(RebuildOnStartedHandler))
            .ToList();
        if (umbracos.Count == 0)
        {
            throw new InvalidOperationException(
                $"Umbraco's {nameof(RebuildOnStartedHandler)} is not registered, so {nameof(TrackedStartupIndexRebuildHandler)} cannot replace it. Check the start-up rebuild after an Umbraco upgrade.");
        }

        foreach (var descriptor in umbracos)
        {
            services.Remove(descriptor);
        }

        services.AddSingleton<StartupIndexRebuildState>();
        services.AddSingleton(StartupIndexRebuildSchedule.Default);
        services.AddTransient(handlerType, typeof(TrackedStartupIndexRebuildHandler));
        return services;
    }
}
