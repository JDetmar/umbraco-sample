using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The record of each user's last back-office sign-out, which the list checks a cookie against (ADR 0034; threat model
/// 0002, T18). Umbraco names the user in the notification by integer id, or by key after an external sign-in; the time
/// comes from the site's clock and is kept in Umbraco's key-value store.
/// </summary>
public sealed class SignOutRecordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 30, 15, 250, TimeSpan.Zero);
    private static readonly Guid ExternalKey = new("cccccccc-0000-0000-0000-000000000003");

    private readonly MemoryKeyValues _store = new();
    private readonly TestTime _clock = new(Now);

    [Fact]
    public async Task A_sign_out_is_recorded_under_the_user_s_id_at_the_site_s_time()
    {
        var record = Record();

        await record.HandleAsync(SignOut("7"), TestContext.Current.CancellationToken);

        _store.Values.Keys.ShouldBe(["UmbracoSample.Governance.SignedOut.7"]);
        record.LastSignOut(7).ShouldBe(Now);
    }

    [Fact]
    public async Task A_later_sign_out_replaces_the_earlier_one()
    {
        var record = Record();
        await record.HandleAsync(SignOut("7"), TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMinutes(30));

        await record.HandleAsync(SignOut("7"), TestContext.Current.CancellationToken);

        _store.Values.Count.ShouldBe(1);
        record.LastSignOut(7).ShouldBe(Now.AddMinutes(30));
    }

    [Fact]
    public async Task A_user_named_by_key_after_an_external_sign_in_is_recorded_under_their_id()
    {
        var record = Record();

        await record.HandleAsync(SignOut(ExternalKey.ToString()), TestContext.Current.CancellationToken);

        record.LastSignOut(42).ShouldBe(Now);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dddddddd-0000-0000-0000-000000000004")]
    [InlineData("not a user")]
    public async Task A_sign_out_that_names_no_known_user_records_nothing(string? affected)
    {
        await Record().HandleAsync(SignOut(affected), TestContext.Current.CancellationToken);

        _store.Values.ShouldBeEmpty();
    }

    [Fact]
    public void A_user_who_never_signed_out_has_no_sign_out() =>
        Record().LastSignOut(7).ShouldBeNull();

    [Fact]
    public void A_value_that_cannot_be_read_counts_as_a_sign_out_at_the_end_of_time()
    {
        _store.SetValue(SignOutRecord.KeyPrefix + "7", "yesterday");

        Record().LastSignOut(7).ShouldBe(DateTimeOffset.MaxValue);
    }

    [Fact]
    public async Task A_sign_out_that_cannot_be_written_is_logged_and_does_not_fail_the_sign_out()
    {
        // Umbraco revokes the user's tokens in its own handler of the same notification; failing this one would fail the
        // sign-out, so the record is best effort and the error is logged.
        _store.Unavailable = true;
        var log = new ListLogger();

        await Record(log).HandleAsync(SignOut("7"), TestContext.Current.CancellationToken);

        _store.Values.ShouldBeEmpty();
        log.Levels.ShouldBe([LogLevel.Error]);
    }

    private SignOutRecord Record(ILogger<SignOutRecord>? log = null) =>
        new(_store, FakeUsers.Create(), new FixedOptions<GlobalSettings>(new GlobalSettings()), _clock, log ?? NullLogger<SignOutRecord>.Instance);

    /// <summary>A log that keeps the level of each entry.</summary>
    private sealed class ListLogger : ILogger<SignOutRecord>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }

    private static UserLogoutSuccessNotification SignOut(string? affected) => new("127.0.0.1", affected, affected ?? "0");

    /// <summary>A behavioural fake of the one user service call the record makes: one external user, by key (ES-004).</summary>
    public class FakeUsers : DispatchProxy
    {
        public static IUserService Create() => Create<IUserService, FakeUsers>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IUserService.GetAsync) && args is [Guid key]
                ? Task.FromResult<IUser?>(key == ExternalKey
                    ? new User(new GlobalSettings(), 42, "Ext Example", "ext@example.test", "ext@example.test", string.Empty, null, [], [], [])
                    : null)
                : throw new NotSupportedException($"The record is not expected to call {targetMethod?.Name}.");
    }
}
