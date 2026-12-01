using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Exceptions;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Semver;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Sync;
using Umbraco.Cms.Infrastructure.Examine;
using Umbraco.Cms.Infrastructure.Models;
using UmbracoSample.Flagship.Health;

namespace UmbracoSample.Flagship.Tests.Health;

public sealed class StartupIndexRebuildTests
{
    private static readonly Type StartedHandler = typeof(INotificationAsyncHandler<UmbracoApplicationStartedNotification>);

    [Theory]
    [InlineData(StartupIndexPhase.Complete, HealthStatus.Healthy)]
    [InlineData(StartupIndexPhase.Skipped, HealthStatus.Healthy)]
    [InlineData(StartupIndexPhase.Waiting, HealthStatus.Degraded)]
    [InlineData(StartupIndexPhase.Rebuilding, HealthStatus.Degraded)]
    [InlineData(StartupIndexPhase.Failed, HealthStatus.Unhealthy)]
    public void Only_a_finished_or_absent_rebuild_is_healthy_and_expected_waits_are_degraded(StartupIndexPhase phase, HealthStatus expected) =>
        StartupIndexHealthCheck.Evaluate(phase).Status.ShouldBe(expected);

    [Fact]
    public void An_unknown_phase_is_refused() =>
        Should.Throw<ArgumentOutOfRangeException>(() => StartupIndexHealthCheck.Evaluate((StartupIndexPhase)99));

    [Fact]
    public void The_composer_replaces_umbracos_startup_rebuild_handler_and_adds_the_check_outside_readiness()
    {
        // Umbraco's Examine composer registers its handler before this composer runs (ComposeAfter).
        var builder = new ServicesOnlyUmbracoBuilder();
        builder.Services.AddTransient(StartedHandler, typeof(RebuildOnStartedHandler));

        new StartupIndexComposer().Compose(builder);

        var handler = builder.Services.Where(d => d.ServiceType == StartedHandler).ShouldHaveSingleItem();
        handler.ImplementationType.ShouldBe(typeof(TrackedStartupIndexRebuildHandler));
        builder.Services.ShouldContain(d => d.ServiceType == typeof(StartupIndexRebuildState) && d.Lifetime == ServiceLifetime.Singleton);

        using var provider = builder.Services.BuildServiceProvider();
        var check = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.ShouldHaveSingleItem();
        check.Tags.ShouldContain(StartupIndexHealthCheck.Tag);
        check.Tags.ShouldContain(HealthCheckTags.NotForReadiness);
        check.Timeout.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void Without_umbracos_handler_the_replacement_refuses_to_start() =>
        Should.Throw<InvalidOperationException>(() => new ServiceCollection().ReplaceStartupIndexRebuild())
            .Message.ShouldContain(nameof(RebuildOnStartedHandler));

    [Theory]
    [InlineData(SyncBootState.ColdBoot, false)]
    [InlineData(SyncBootState.WarmBoot, true)]
    public async Task It_rebuilds_like_umbraco_and_records_completion(SyncBootState boot, bool onlyEmpty)
    {
        var rebuilder = new FakeIndexRebuilder();
        var (handler, state) = Create(rebuilder, boot: boot);

        state.Phase.ShouldBe(StartupIndexPhase.Waiting);
        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await state.Completion;

        rebuilder.Calls.ShouldBe([(onlyEmpty, false)]);
        state.Phase.ShouldBe(StartupIndexPhase.Complete);
    }

    [Fact]
    public async Task Reports_rebuilding_while_the_rebuild_runs()
    {
        var release = new TaskCompletionSource();
        var rebuilder = new FakeIndexRebuilder { Gate = release.Task };
        var (handler, state) = Create(rebuilder);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await rebuilder.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        state.Phase.ShouldBe(StartupIndexPhase.Rebuilding);
        release.SetResult();
        await state.Completion;
        state.Phase.ShouldBe(StartupIndexPhase.Complete);
    }

    [Fact]
    public async Task Shutting_down_during_the_rebuild_lets_it_finish()
    {
        // The rebuilder takes no token on this path (ADR 0023): stopping does not interrupt a rebuild under way.
        var release = new TaskCompletionSource();
        var rebuilder = new FakeIndexRebuilder { Gate = release.Task };
        using var lifetime = new FakeLifetime();
        var (handler, state) = Create(rebuilder, lifetime: lifetime);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await rebuilder.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await lifetime.StopAsync();
        release.SetResult();
        await state.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        state.Phase.ShouldBe(StartupIndexPhase.Complete);
    }

    [Fact]
    public async Task Runs_once_per_process_even_when_started_again()
    {
        var rebuilder = new FakeIndexRebuilder();
        var (handler, state) = Create(rebuilder);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await state.Completion;
        await handler.HandleAsync(new UmbracoApplicationStartedNotification(true), CancellationToken.None);
        await state.Completion;

        rebuilder.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_site_that_is_not_running_does_not_rebuild()
    {
        var rebuilder = new FakeIndexRebuilder();
        var (handler, state) = Create(rebuilder, level: RuntimeLevel.Install);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await state.Completion;

        rebuilder.Calls.ShouldBeEmpty();
        state.Phase.ShouldBe(StartupIndexPhase.Waiting);
    }

    [Fact]
    public async Task An_instance_that_may_not_rebuild_reports_skipped()
    {
        var rebuilder = new FakeIndexRebuilder { Result = Attempt.Fail(IndexRebuildResult.NotAllowedToRun) };
        var (handler, state) = Create(rebuilder);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await state.Completion;

        state.Phase.ShouldBe(StartupIndexPhase.Skipped);
    }

    [Fact]
    public async Task A_rebuild_that_throws_reports_failed()
    {
        var rebuilder = new FakeIndexRebuilder { Throw = new InvalidOperationException("index locked") };
        var (handler, state) = Create(rebuilder);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await state.Completion;

        state.Phase.ShouldBe(StartupIndexPhase.Failed);
    }

    [Fact]
    public async Task Shutting_down_during_the_delay_stops_without_rebuilding()
    {
        var rebuilder = new FakeIndexRebuilder();
        using var lifetime = new FakeLifetime();
        var (handler, state) = Create(rebuilder, delay: TimeSpan.FromMinutes(5), lifetime: lifetime);

        await handler.HandleAsync(new UmbracoApplicationStartedNotification(false), CancellationToken.None);
        await lifetime.StopAsync();
        await state.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        rebuilder.Calls.ShouldBeEmpty();
        state.Phase.ShouldBe(StartupIndexPhase.Waiting);
    }

    private static (TrackedStartupIndexRebuildHandler Handler, StartupIndexRebuildState State) Create(
        FakeIndexRebuilder rebuilder,
        SyncBootState boot = SyncBootState.ColdBoot,
        RuntimeLevel level = RuntimeLevel.Run,
        TimeSpan? delay = null,
        FakeLifetime? lifetime = null)
    {
        var state = new StartupIndexRebuildState();
        var handler = new TrackedStartupIndexRebuildHandler(
            state,
            new StartupIndexRebuildSchedule(delay ?? TimeSpan.Zero),
            new FakeBootState(boot),
            rebuilder,
            new FakeRuntimeState(level),
            lifetime ?? new FakeLifetime(),
            NullLogger<TrackedStartupIndexRebuildHandler>.Instance);
        return (handler, state);
    }

    private sealed class FakeIndexRebuilder : IIndexRebuilder
    {
        public List<(bool OnlyEmpty, bool Background)> Calls { get; } = [];

        public Task Gate { get; init; } = Task.CompletedTask;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Attempt<IndexRebuildResult> Result { get; init; } = Attempt.Succeed(IndexRebuildResult.Success);

        public Exception? Throw { get; init; }

        public async Task<Attempt<IndexRebuildResult>> RebuildIndexesAsync(bool onlyEmptyIndexes, TimeSpan? delay = null, bool useBackgroundThread = true)
        {
            Calls.Add((onlyEmptyIndexes, useBackgroundThread));
            Entered.TrySetResult();
            await Gate;
            return Throw is null ? Result : throw Throw;
        }

        public bool CanRebuild(string indexName) => true;

        [Obsolete("Not used by the handler.")]
        public void RebuildIndex(string indexName, TimeSpan? delay = null, bool useBackgroundThread = true) => throw new NotSupportedException();

        [Obsolete("Not used by the handler.")]
        public void RebuildIndexes(bool onlyEmptyIndexes, TimeSpan? delay = null, bool useBackgroundThread = true) => throw new NotSupportedException();

        public Task<bool> IsRebuildingAsync(string indexName) => Task.FromResult(false);
    }

    private sealed class FakeBootState(SyncBootState state) : ISyncBootStateAccessor
    {
        public SyncBootState GetSyncBootState() => state;
    }

    private sealed class FakeLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => _stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public Task StopAsync() => _stopping.CancelAsync();

        public void StopApplication() => _stopping.Cancel();

        public void Dispose() => _stopping.Dispose();
    }

    private sealed class FakeRuntimeState(RuntimeLevel level) : IRuntimeState
    {
        public RuntimeLevel Level => level;

        public Version Version => throw new NotSupportedException();

        public string VersionComment => throw new NotSupportedException();

        public SemVersion SemanticVersion => throw new NotSupportedException();

        public RuntimeLevelReason Reason => throw new NotSupportedException();

        public string? CurrentMigrationState => null;

        public string? FinalMigrationState => null;

        public BootFailedException? BootFailedException => null;

        public IReadOnlyDictionary<string, object> StartupState => new Dictionary<string, object>();

        public void DetermineRuntimeLevel() => throw new NotSupportedException();

        public void Configure(RuntimeLevel level, RuntimeLevelReason reason, Exception? bootFailedException = null) =>
            throw new NotSupportedException();
    }
}
