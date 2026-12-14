using System.Reflection;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Entities;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Models.Membership.Permissions;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// Who may download the list and which pages they get (ADR 0033; research R2; contracts/governance-export.md,
/// "Authentication and authorization" and "Scope"; data-model.md, "Export scope"). The checks run in the contract's order
/// and the first that fails decides. The cookie gives only the user id and the ticket's times; the user, their state,
/// their groups' sections and their start nodes are loaded on each request. The scope comes from Umbraco's own
/// <c>CalculateContentStartNodeIds</c>, run here on Umbraco's real user and group types.
/// </summary>
public sealed class ExportAuthorizationTests
{
    private const int UserId = 7;
    private const int SiteAId = 1001;
    private const int SiteBId = 1002;
    private static readonly Guid SiteAKey = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid SiteBKey = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TimeOut = TimeSpan.FromMinutes(20);

    // The ticket

    [Fact]
    public void No_cookie_is_401() =>
        Authorization(Editor()).Decide(null).ShouldSatisfyAllConditions(
            decision => decision.Refusal.ShouldBe(ExportRefusal.NotSignedIn),
            decision => decision.StatusCode.ShouldBe(401));

    [Fact]
    public void A_cookie_with_no_user_id_is_401() =>
        Authorization(Editor()).Decide(new ExportTicket(null, Now, Now + TimeOut)).StatusCode.ShouldBe(401);

    [Theory]
    [InlineData(0, true)]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    [InlineData(19, false)]
    public void A_ticket_older_than_half_the_time_out_is_401(int minutesOld, bool allowed)
    {
        var issued = Now.AddMinutes(-minutesOld);

        var decision = Authorization(Editor()).Decide(new ExportTicket(UserId, issued, issued + TimeOut));

        decision.StatusCode.ShouldBe(allowed ? 200 : 401);
        decision.Refusal.ShouldBe(allowed ? ExportRefusal.None : ExportRefusal.StaleTicket);
    }

    [Fact]
    public void A_ticket_the_cookie_handler_would_renew_now_is_401_even_within_half_the_time_out()
    {
        // Issued five minutes ago with four left: the handler renews a ticket older than what it has left.
        var decision = Authorization(Editor()).Decide(new ExportTicket(UserId, Now.AddMinutes(-5), Now.AddMinutes(4)));

        decision.Refusal.ShouldBe(ExportRefusal.StaleTicket);
    }

    [Fact]
    public void A_ticket_with_no_issue_time_is_401() =>
        Authorization(Editor()).Decide(new ExportTicket(UserId, null, Now + TimeOut)).Refusal.ShouldBe(ExportRefusal.StaleTicket);

    [Fact]
    public void A_ticket_issued_before_the_last_password_change_is_401()
    {
        var user = Editor();
        user.LastPasswordChangeDate = Now.AddMinutes(-1).UtcDateTime;

        var decision = Authorization(user).Decide(new ExportTicket(UserId, Now.AddMinutes(-2), Now.AddMinutes(18)));

        decision.Refusal.ShouldBe(ExportRefusal.PasswordChanged);
        decision.StatusCode.ShouldBe(401);
    }

    [Fact]
    public void A_ticket_issued_in_the_same_second_as_the_password_change_passes()
    {
        // The cookie stores its issue time in whole seconds (RFC 1123), so a sign-in 300 ms after the password was set
        // reads back as issued before it. A first sign-in right after an account is set up does this.
        var issued = new DateTimeOffset(Now.Year, Now.Month, Now.Day, Now.Hour, Now.Minute, Now.Second, TimeSpan.Zero).AddMinutes(-2);
        var user = Editor();
        user.LastPasswordChangeDate = issued.AddMilliseconds(300).UtcDateTime;

        Authorization(user).Decide(new ExportTicket(UserId, issued, issued + TimeOut)).Refusal.ShouldBe(ExportRefusal.None);
    }

    [Fact]
    public void A_password_change_in_the_second_after_the_ticket_was_issued_is_401()
    {
        var issued = new DateTimeOffset(Now.Year, Now.Month, Now.Day, Now.Hour, Now.Minute, Now.Second, TimeSpan.Zero).AddMinutes(-2);
        var user = Editor();
        user.LastPasswordChangeDate = issued.AddSeconds(1).UtcDateTime;

        Authorization(user).Decide(new ExportTicket(UserId, issued, issued + TimeOut)).Refusal.ShouldBe(ExportRefusal.PasswordChanged);
    }

    [Fact]
    public void A_ticket_issued_after_the_last_password_change_passes()
    {
        var user = Editor();
        user.LastPasswordChangeDate = DateTime.SpecifyKind(Now.AddMinutes(-3).UtcDateTime, DateTimeKind.Unspecified);

        Authorization(user).Decide(Fresh()).Refusal.ShouldBe(ExportRefusal.None);
    }

    // The user, loaded now

    [Fact]
    public void A_user_that_does_not_exist_is_403() =>
        Authorization().Decide(Fresh()).ShouldSatisfyAllConditions(
            decision => decision.Refusal.ShouldBe(ExportRefusal.NoSuchUser),
            decision => decision.StatusCode.ShouldBe(403));

    [Fact]
    public void A_disabled_user_is_403_whatever_the_cookie_says()
    {
        var user = Editor();
        user.IsApproved = false;

        Authorization(user).Decide(Fresh()).ShouldSatisfyAllConditions(
            decision => decision.Refusal.ShouldBe(ExportRefusal.UserBlocked),
            decision => decision.StatusCode.ShouldBe(403));
    }

    [Fact]
    public void A_disabled_user_that_Umbraco_reports_as_invited_is_403()
    {
        // Umbraco's UserState reports an unapproved user with an invitation and no recorded sign-in as Invited, not
        // Disabled, so the check reads the approval itself rather than the state worked out from it.
        var user = Editor();
        user.IsApproved = false;
        user.InvitedDate = Now.UtcDateTime.AddDays(-1);
        user.LastLoginDate = null;
        user.UserState.ShouldBe(UserState.Invited);

        Authorization(user).Decide(Fresh()).Refusal.ShouldBe(ExportRefusal.UserBlocked);
    }

    [Fact]
    public void A_locked_out_user_is_403()
    {
        var user = Editor();
        user.IsLockedOut = true;

        Authorization(user).Decide(Fresh()).Refusal.ShouldBe(ExportRefusal.UserBlocked);
    }

    [Fact]
    public void A_user_whose_groups_give_no_content_section_is_403() =>
        Authorization(Editor(Group(SiteAId, sections: [Constants.Applications.Media, Constants.Applications.Settings])))
            .Decide(Fresh()).ShouldSatisfyAllConditions(
                decision => decision.Refusal.ShouldBe(ExportRefusal.NoContentSection),
                decision => decision.StatusCode.ShouldBe(403));

    [Fact]
    public void An_editor_without_the_settings_section_is_allowed() =>
        Authorization(Editor(Group(SiteAId, sections: [Constants.Applications.Content, Constants.Applications.Media]))).Decide(Fresh()).StatusCode.ShouldBe(200);

    [Fact]
    public void A_refusal_carries_no_user_and_no_pages()
    {
        var decision = Authorization().Decide(Fresh());

        decision.User.ShouldBeNull();
        SitesIn(decision.Scope).ShouldBeEmpty();
    }

    // The scope

    [Fact]
    public void A_group_starting_at_the_content_root_gives_every_site() =>
        SitesIn(Allowed(Editor(Group(Constants.System.Root)))).ShouldBe(["Site A", "Site B"]);

    [Fact]
    public void A_group_starting_at_one_site_gives_that_site() =>
        SitesIn(Allowed(Editor(Group(SiteAId)))).ShouldBe(["Site A"]);

    [Fact]
    public void A_user_in_two_sites_groups_gets_both() =>
        SitesIn(Allowed(Editor(Group(SiteAId), Group(SiteBId)))).ShouldBe(["Site A", "Site B"]);

    [Fact]
    public void A_start_node_set_on_the_user_narrows_a_group_s_content_root() =>
        // Umbraco's calculation: a user's own start nodes replace any group start node above or below them.
        SitesIn(Allowed(Editor([SiteBId], Group(Constants.System.Root)))).ShouldBe(["Site B"]);

    [Fact]
    public void A_group_with_no_start_node_beside_one_with_a_start_node_gives_that_one() =>
        SitesIn(Allowed(Editor(Group(null), Group(SiteAId)))).ShouldBe(["Site A"]);

    [Fact]
    public void A_group_with_no_start_node_alone_gives_no_pages() =>
        SitesIn(Allowed(Editor(Group(null)))).ShouldBeEmpty();

    private static ExportScope Allowed(User user)
    {
        var decision = Authorization(user).Decide(Fresh());
        decision.Refusal.ShouldBe(ExportRefusal.None);
        decision.User.ShouldBeSameAs(user);
        return decision.Scope;
    }

    /// <summary>The sites whose pages <paramref name="scope"/> gives, over two one-page sites.</summary>
    private static List<string> SitesIn(ExportScope scope)
    {
        List<GovernanceNode> nodes =
        [
            new(SiteAKey, null, "Site A", NodeKind.Page, new DateOnly(2026, 1, 1), "https://a.test/", null, null, null),
            new(SiteBKey, null, "Site B", NodeKind.Page, new DateOnly(2026, 1, 1), "https://b.test/", null, null, null),
        ];
        var rows = GovernanceEvaluation.Evaluate(nodes, new Dictionary<OwnerId, Owner>(), new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 14)).Rows;
        return [.. scope.Select(nodes, rows).Select(row => row.Site.Name)];
    }

    private static ExportTicket Fresh() => new(UserId, Now.AddMinutes(-1), Now.AddMinutes(19));

    private static ExportAuthorization Authorization(User? user = null) =>
        new(FakeUserService.Create(user), FakeEntityService.Create(), new FixedOptions<GlobalSettings>(new GlobalSettings { TimeOut = TimeOut }), new TestTime(Now));

    /// <summary>An enabled user with the given groups, or with one group that gives Content from the content root.</summary>
    internal static User Editor(params IReadOnlyUserGroup[] groups) => Editor([], groups);

    private static User Editor(int[] userStartNodes, params IReadOnlyUserGroup[] groups) =>
        new(new GlobalSettings(), UserId, "Ada Example", "ada@example.test", "ada@example.test", string.Empty, null,
            groups.Length == 0 ? [Group(Constants.System.Root)] : groups, userStartNodes, []);

    // A user's groups are a set that tells groups apart by alias, so each test group has its own.
    private static int _groupIds;

    private static ReadOnlyUserGroup Group(int? startNode, string[]? sections = null)
    {
        var id = Interlocked.Increment(ref _groupIds);
        return new(id, Guid.NewGuid(), $"Editors {id}", null, null, startNode, null, $"editors{id}", [],
            sections ?? [Constants.Applications.Content, Constants.Applications.Media], new HashSet<string>(), new HashSet<IGranularPermission>(), hasAccessToAllLanguages: true);
    }

    /// <summary>A behavioural fake of the one user service call the authorization makes (ES-004). Any other call fails the test.</summary>
    public class FakeUserService : DispatchProxy
    {
        private IUser? _user;

        public static IUserService Create(IUser? user)
        {
            var service = Create<IUserService, FakeUserService>();
            ((FakeUserService)service)._user = user;
            return service;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IUserService.GetUserById)
                ? (_user is { } user && user.Id == (int)args![0]! ? user : null)
                : throw new NotSupportedException($"The authorization is not expected to call {targetMethod?.Name}.");
    }

    /// <summary>
    /// A behavioural fake of the entity service calls Umbraco's start node calculation and the authorization make: the
    /// paths of two site roots under the content root, and their keys (ES-004). Any other call fails the test.
    /// </summary>
    public class FakeEntityService : DispatchProxy
    {
        private static readonly Dictionary<int, (string Path, Guid Key)> Sites = new()
        {
            [SiteAId] = ("-1,1001", SiteAKey),
            [SiteBId] = ("-1,1002", SiteBKey),
        };

        public static IEntityService Create() => Create<IEntityService, FakeEntityService>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            ArgumentNullException.ThrowIfNull(args);

            switch (targetMethod.Name)
            {
                case nameof(IEntityService.GetAllPaths) when args[0] is UmbracoObjectTypes.Document && args[1] is int[] ids:
                    return ids.Where(Sites.ContainsKey).Select(id => new TreeEntityPath { Id = id, Path = Sites[id].Path, Key = Sites[id].Key }).ToList();
                case nameof(IEntityService.GetKey) when args[0] is int id && args[1] is UmbracoObjectTypes.Document:
                    return Sites.TryGetValue(id, out var site) ? Attempt.Succeed(site.Key) : Attempt<Guid>.Fail();
                default:
                    throw new NotSupportedException($"The authorization is not expected to call {targetMethod.Name}.");
            }
        }
    }
}

/// <summary>A clock the test sets by hand; its timers fire when <see cref="Advance"/> reaches them.</summary>
internal sealed class TestTime(DateTimeOffset start) : TimeProvider
{
    private readonly List<Timer> _timers = [];

    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by)
    {
        Now += by;
        foreach (var timer in _timers.ToList())
        {
            timer.FireIfDue(Now);
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(this, callback, state);
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    private sealed class Timer(TestTime clock, TimerCallback callback, object? state) : ITimer
    {
        private DateTimeOffset? _due;
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.Now + dueTime;
            _period = period;
            return true;
        }

        public void FireIfDue(DateTimeOffset now)
        {
            while (_due is { } due && due <= now)
            {
                _due = _period == Timeout.InfiniteTimeSpan || _period == TimeSpan.Zero ? null : due + _period;
                callback(state);
            }
        }

        public void Dispose()
        {
            _due = null;
            clock._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Options that never change.</summary>
internal sealed class FixedOptions<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
