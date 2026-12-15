using System.Buffers;
using System.Globalization;
using System.IO.Pipelines;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Api.Management.Configuration;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Web;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The list against ASP.NET Core's real cookie handler, configured by Umbraco's own options for the exposed scheme
/// (sliding expiration) and by the host's sign-out record: a cookie is accepted for its whole life and never renewed on
/// the list's response, whatever address reaches it, so a copied cookie cannot be kept alive through it; signing the
/// scheme out, as Umbraco does on every token revocation, records a sign-out, and a cookie issued before it is refused;
/// a refusal is a status and an empty body, never a redirect to a sign-in page (SC-006) (ADR 0034; threat model 0002, T18). A list that is stopped, by its deadline or by the browser going away, is cut short and
/// never audited (contracts/governance-export.md, "Limits"; ES-043, ES-046). The list's rows and audit entries are
/// proven against the real stack (ExportTests in the integration tests).
/// </summary>
public sealed class GovernanceExportEndpointTests : IDisposable
{
    private const string CookieName = "UMB_UCONTEXT_EXPOSED";
    private static readonly DateTimeOffset SignedIn = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TimeOut = TimeSpan.FromMinutes(20);

    private readonly TestTime _clock = new(SignedIn);
    private readonly MemoryKeyValues _signOuts = new();
    private readonly RecordingLogger<SignOutRecord> _signOutLog = new();
    private readonly ServiceProvider _services;
    private readonly List<IServiceScope> _requests = [];
    private readonly List<Lifetime> _lifetimes = [];

    public GovernanceExportEndpointTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions<SecuritySettings>();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication().AddCookie(ExportAuthorization.Scheme, options => options.TimeProvider = _clock);
        services.ConfigureOptions<ConfigureBackOfficeExposedCookieOptions>();
        services.AddSingleton(new SignOutRecord(
            _signOuts, EmptyContent.Proxy<IUserService>(), new FixedOptions<GlobalSettings>(new GlobalSettings { TimeOut = TimeOut }), _clock, _signOutLog));
        SignOutRecord.RecordExposedSignOuts(services);
        _services = services.BuildServiceProvider();
    }

    [Fact]
    public void The_scheme_is_configured_as_Umbraco_configures_it()
    {
        // The sign-out record wraps the scheme's events, which relies on Umbraco setting no events type of its own; this
        // version sets the name, the flags and a sliding expiry.
        var options = _services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(ExportAuthorization.Scheme);

        options.Cookie.Name.ShouldBe(CookieName);
        options.SlidingExpiration.ShouldBeTrue();
        options.EventsType.ShouldBeNull();
    }

    [Fact]
    public async Task A_request_with_no_cookie_is_401_with_an_empty_body_and_no_redirect_even_from_a_browser()
    {
        var (context, response) = Request(cookie: null);
        context.Request.Headers.Accept = "text/html,application/xhtml+xml";
        var log = new RecordingLogger<GovernanceExportEndpoint>();

        await Endpoint(disabled: false, log).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(401);
        context.Response.Headers.Location.ShouldBeEmpty();
        context.Response.Headers.CacheControl.ToString().ShouldContain("no-store");
        context.Response.ContentType.ShouldBeNull();
        // Anyone can send these, so they are logged below the production level (ES-048).
        log.Entries.ShouldBe([(LogLevel.Debug, "Governance list refused with 401: not signed in")]);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(19)]
    public async Task A_cookie_past_half_its_life_gets_the_list_and_is_not_renewed(int minutesOld)
    {
        // An open back office left idle asks for no new token, so its cookie ages for as long as the session lasts
        // (ADR 0034). The handler renews a sliding ticket past half its life on any request that authenticates it; the
        // list reads the ticket instead and never runs the handler, so no address that routes here can renew it.
        var (context, _, list) = await ListRequestAsync(new MemoryStream(), age: TimeSpan.FromMinutes(minutesOld));

        await list.Endpoint.HandleAsync(context);
        await ((StartingResponse)context.Features.Get<IHttpResponseFeature>()!).StartAsync();

        context.Response.StatusCode.ShouldBe(200);
        Renewed(context).ShouldBeFalse("the list must not give a cookie a fresh ticket");
        context.Response.Headers.SetCookie.ShouldBeEmpty();
    }

    [Fact]
    public async Task Authenticating_the_scheme_would_renew_that_cookie()
    {
        // The control for the test above: the same request, authenticated through the cookie handler as Umbraco's own
        // uses of the scheme do, renews the ticket.
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(11));
        var (context, response) = Request(cookie);

        (await context.AuthenticateAsync(ExportAuthorization.Scheme)).Succeeded.ShouldBeTrue();
        await response.StartAsync();

        Renewed(context).ShouldBeTrue();
    }

    [Fact]
    public async Task A_cookie_past_the_time_out_is_401_and_left_alone()
    {
        var cookie = await SignInAsync();
        _clock.Advance(TimeOut + TimeSpan.FromMinutes(1));
        var (context, response) = Request(cookie);
        var log = new RecordingLogger<GovernanceExportEndpoint>();

        await Endpoint(disabled: false, log).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(401);
        context.Response.Headers.SetCookie.ShouldBeEmpty();
        log.Entries.ShouldBe([(LogLevel.Information, "Governance list refused with 401: StaleTicket")]);
    }

    [Fact]
    public async Task Signing_the_scheme_out_as_Umbraco_does_on_a_token_revocation_refuses_an_earlier_copy_of_the_cookie()
    {
        // The back office revokes its token first when signing out, and Umbraco signs the exposed scheme out in that
        // request, which carries the cookie. A copy taken before then, sent from another browser, is refused after it.
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(3));
        var (revocation, revoked) = Revocation(cookie);
        await revocation.SignOutAsync(ExportAuthorization.Scheme);
        await revoked.StartAsync();
        _clock.Advance(TimeSpan.FromMinutes(1));
        var (context, response) = Request(cookie);
        var log = new RecordingLogger<GovernanceExportEndpoint>();

        await Endpoint(disabled: false, log).HandleAsync(context);
        await response.StartAsync();

        _signOuts.Values.Keys.ShouldBe([SignOutRecord.KeyPrefix + "7"]);
        context.Response.StatusCode.ShouldBe(401);
        log.Entries.ShouldBe([(LogLevel.Information, "Governance list refused with 401: SignedOut")]);
        // Refused cookies are left in the browser: signing one out would record a sign-out of its user.
        context.Response.Headers.SetCookie.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cookie_issued_after_the_sign_out_gets_the_list()
    {
        // The user signed out and in again: the new session's cookie works.
        var earlier = await SignInAsync();
        var (revocation, _) = Revocation(earlier);
        await revocation.SignOutAsync(ExportAuthorization.Scheme);
        _signOuts.Values.ShouldNotBeEmpty();
        _clock.Advance(TimeSpan.FromMinutes(1));

        var (context, _, list) = await ListRequestAsync(new MemoryStream());
        await list.Endpoint.HandleAsync(context);

        context.Response.StatusCode.ShouldBe(200);
    }

    [Fact]
    public async Task Signing_the_scheme_out_with_no_cookie_records_nothing()
    {
        var (revocation, _) = Revocation(cookie: null);

        await revocation.SignOutAsync(ExportAuthorization.Scheme);

        _signOuts.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task Signing_the_scheme_out_on_a_GET_records_nothing_and_still_deletes_the_cookie()
    {
        // Umbraco signs the scheme out on every answer from the revocation endpoint, errors included, and a link from
        // another site sends the cookie with a GET. Only the back office's form post records a sign-out.
        var cookie = await SignInAsync();
        var (opened, response) = Revocation(cookie);
        opened.Request.Method = "GET";

        await opened.SignOutAsync(ExportAuthorization.Scheme);
        await response.StartAsync();

        _signOuts.Values.ShouldBeEmpty();
        Deleted(opened).ShouldBeTrue();
        var (context, _, list) = await ListRequestAsync(new MemoryStream());
        await list.Endpoint.HandleAsync(context);
        context.Response.StatusCode.ShouldBe(200);
    }

    [Theory]
    [InlineData(21)]
    [InlineData(90)]
    public async Task Signing_the_scheme_out_with_a_cookie_the_list_would_refuse_records_nothing(int minutesOld)
    {
        // An old copy of a cookie, still unprotected by the key ring, cannot end the user's later cookies.
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(minutesOld));
        var (revocation, _) = Revocation(cookie);

        await revocation.SignOutAsync(ExportAuthorization.Scheme);

        _signOuts.Values.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sign_out_that_cannot_be_recorded_is_logged_and_still_deletes_the_cookie()
    {
        // Failing the revocation would leave the cookie in the browser that signed out; the record is best effort and an
        // error that says what it costs.
        var cookie = await SignInAsync();
        _signOuts.Unavailable = true;
        var (revocation, response) = Revocation(cookie);

        await revocation.SignOutAsync(ExportAuthorization.Scheme);
        await response.StartAsync();

        Deleted(revocation).ShouldBeTrue();
        _signOutLog.Entries.ShouldBe([(LogLevel.Error, "Governance list: a back-office sign-out was not recorded, so a copy of that user's exposed cookie stays valid until it expires")]);
    }

    [Fact]
    public async Task A_fresh_cookie_of_a_disabled_user_is_403_and_the_cookie_is_left_alone()
    {
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(9));
        var (context, response) = Request(cookie);

        await Endpoint(disabled: true).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(403);
        context.Response.Headers.SetCookie.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sent_list_is_audited_and_logged()
    {
        // The control for the stopped lists below: the same endpoint, with a client that reads, audits and logs.
        var (context, body, list) = await ListRequestAsync(new MemoryStream());

        await list.Endpoint.HandleAsync(context);

        context.Response.StatusCode.ShouldBe(200);
        Encoding.UTF8.GetString(((MemoryStream)body).ToArray()).ShouldBe(string.Concat(GovernanceCsv.Lines([])));
        list.Audit.Comments.ShouldBe(["Governance list downloaded: no pages."]);
        list.Log.Messages.ShouldBe(["Governance list sent: 0 rows"]);
        list.Lifetime.Aborted.ShouldBeFalse();
    }

    [Fact]
    public async Task A_list_the_browser_stops_reading_is_cut_short_at_the_deadline_and_not_audited()
    {
        var (context, _, list) = await ListRequestAsync(new StalledStream());

        var handling = list.Endpoint.HandleAsync(context);
        _clock.Advance(GovernanceExportEndpoint.Deadline - TimeSpan.FromSeconds(1));
        handling.IsCompleted.ShouldBeFalse("the list has a second left");
        _clock.Advance(TimeSpan.FromSeconds(1));
        await handling.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        list.Lifetime.Aborted.ShouldBeTrue();
        list.Audit.Comments.ShouldBeEmpty();
        list.Log.Messages.ShouldBe(["Governance list stopped: timed out"]);
    }

    [Fact]
    public async Task A_list_the_browser_has_gone_away_from_is_cut_short_and_not_audited()
    {
        var (context, _, list) = await ListRequestAsync(new MemoryStream());
        list.Lifetime.GoAway();

        await list.Endpoint.HandleAsync(context);

        list.Lifetime.Aborted.ShouldBeTrue();
        list.Audit.Comments.ShouldBeEmpty();
        list.Log.Messages.ShouldBe(["Governance list stopped: cancelled"]);
    }

    [Fact]
    public async Task A_list_whose_response_reports_the_browser_gone_is_cut_short_and_not_audited()
    {
        // As Kestrel does when the connection drops: the response is completed at once, so a flush reports it without
        // throwing, and RequestAborted is cancelled only later.
        var (context, _, list) = await ListRequestAsync(new MemoryStream());
        context.Features.Set<IHttpResponseBodyFeature>(new GoneResponse());

        await list.Endpoint.HandleAsync(context);

        list.Lifetime.Aborted.ShouldBeTrue();
        list.Audit.Comments.ShouldBeEmpty();
        list.Log.Messages.ShouldBe(["Governance list stopped: cancelled"]);
    }

    [Fact]
    public async Task A_write_that_fails_because_the_browser_went_away_is_cut_short_and_not_audited()
    {
        // As a stream-based server does when the connection drops: the request is aborted and the write fails.
        var lifetime = new Lifetime();
        _lifetimes.Add(lifetime);
        var (context, _, list) = await ListRequestAsync(new DroppedStream(lifetime), lifetime);

        await list.Endpoint.HandleAsync(context);

        list.Lifetime.Aborted.ShouldBeTrue();
        list.Audit.Comments.ShouldBeEmpty();
        list.Log.Messages.ShouldBe(["Governance list stopped: cancelled"]);
    }

    [Theory]
    [InlineData("Home", 1, 1, 1, "Governance list downloaded: 1 page of Home.")]
    [InlineData("Home", 152, 152, 1, "Governance list downloaded: 152 pages of Home.")]
    [InlineData("Sample Cycling Club", 5, 9, 2, "Governance list downloaded: 5 pages of Sample Cycling Club, in a file of 9 pages from 2 sites.")]
    [InlineData(null, 0, 0, 0, "Governance list downloaded: no pages.")]
    public void An_audit_entry_names_the_site_and_how_many_of_its_pages_were_downloaded(string? site, int pages, int total, int sites, string comment) =>
        GovernanceExportEndpoint.AuditComment(site, pages, total, sites).ShouldBe(comment);

    [Fact]
    public void An_audit_entry_fits_the_audit_trail_s_comment_column() =>
        GovernanceExportEndpoint.AuditComment(new string('x', 5000), 9, 9, 1).Length.ShouldBe(4000);

    /// <summary>A fresh request for the list from an enabled user with the Content section, writing to <paramref name="body"/>.</summary>
    private async Task<(HttpContext Context, Stream Body, Listing List)> ListRequestAsync(Stream body, Lifetime? lifetime = null, TimeSpan age = default)
    {
        var cookie = await SignInAsync();
        _clock.Advance(age);
        var (context, _) = Request(cookie);
        if (lifetime is null)
        {
            lifetime = new Lifetime();
            _lifetimes.Add(lifetime);
        }

        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        context.Response.Body = body;
        return (context, body, ListOver(lifetime));
    }

    /// <summary>
    /// The list over an empty published tree, with an audit trail and a log that record what they are given. An empty
    /// tree still writes the heading row and still writes an audit entry, so a stopped list's missing entry is meaningful.
    /// </summary>
    private Listing ListOver(Lifetime lifetime)
    {
        var authorization = new ExportAuthorization(
            ExportAuthorizationTests.FakeUserService.Create(ExportAuthorizationTests.Editor()),
            ExportAuthorizationTests.FakeEntityService.Create(),
            _services.GetRequiredService<SignOutRecord>(),
            _services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>(),
            new FixedOptions<GlobalSettings>(new GlobalSettings { TimeOut = TimeOut }),
            _clock);
        var reader = new PublishedTreeReader(EmptyContent.Contexts(), EmptyContent.Proxy<IDocumentNavigationQueryService>(), EmptyContent.Proxy<IPublishedUrlProvider>());
        var evaluator = new GovernanceEvaluator(reader, new OwnerDirectory(EmptyContent.Proxy<IUserService>()), new FixedOptions<GovernanceOptions>(new GovernanceOptions()), _clock);
        var audit = RecordingAudit.Create();
        var log = new RecordingLogger<GovernanceExportEndpoint>();
        var endpoint = new GovernanceExportEndpoint(authorization, evaluator, audit, EmptyContent.Proxy<IEntityService>(), _clock, log);
        return new Listing(endpoint, (RecordingAudit)(object)audit, log, lifetime);
    }

    public void Dispose()
    {
        _requests.ForEach(scope => scope.Dispose());
        _lifetimes.ForEach(lifetime => lifetime.Dispose());
        _services.Dispose();
    }

    /// <summary>A scope of its own for each request, as the server gives one; authentication handlers are per request.</summary>
    private IServiceProvider RequestServices()
    {
        var scope = _services.CreateScope();
        _requests.Add(scope);
        return scope.ServiceProvider;
    }

    /// <summary>Signs in to the exposed scheme as Umbraco does on each access token, and returns the cookie as a browser sends it.</summary>
    private async Task<string> SignInAsync()
    {
        var context = new DefaultHttpContext { RequestServices = RequestServices() };
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], ExportAuthorization.Scheme));
        await context.SignInAsync(ExportAuthorization.Scheme, principal, new AuthenticationProperties
        {
            IsPersistent = true,
            IssuedUtc = _clock.GetUtcNow(),
            ExpiresUtc = _clock.GetUtcNow() + TimeOut,
        });
        var header = context.Response.Headers.SetCookie.ToString();
        return header[..header.IndexOf(';', StringComparison.Ordinal)];
    }

    /// <summary>A token revocation as the back office sends it: a form post to Umbraco's revocation endpoint, with the browser's cookie.</summary>
    private (HttpContext Context, StartingResponse Response) Revocation(string? cookie)
    {
        var (context, response) = Request(cookie);
        context.Request.Method = "POST";
        context.Request.Path = "/umbraco/management/api/v1/security/back-office/revoke";
        return (context, response);
    }

    private (HttpContext Context, StartingResponse Response) Request(string? cookie)
    {
        var response = new StartingResponse();
        var context = new DefaultHttpContext { RequestServices = RequestServices() };
        context.Features.Set<IHttpResponseFeature>(response);
        context.Request.Method = "GET";
        context.Request.Path = GovernanceExportEndpoint.Path;
        if (cookie is not null)
        {
            context.Request.Headers.Cookie = cookie;
        }

        return (context, response);
    }

    private static bool Deleted(HttpContext context) =>
        context.Response.Headers.SetCookie.Any(header => header != null && header.StartsWith($"{CookieName}=;", StringComparison.Ordinal));

    private static bool Renewed(HttpContext context) =>
        context.Response.Headers.SetCookie.Any(header => header != null && header.StartsWith($"{CookieName}=", StringComparison.Ordinal) && !header.StartsWith($"{CookieName}=;", StringComparison.Ordinal));

    /// <summary>
    /// The list with a user that exists, enabled or not. A refused request never reaches the evaluator, the audit trail
    /// or the entity service, so this test leaves them out.
    /// </summary>
    private GovernanceExportEndpoint Endpoint(bool disabled, ILogger<GovernanceExportEndpoint>? log = null)
    {
        var user = new User(new GlobalSettings(), 7, "Ada Example", "ada@example.test", "ada@example.test", string.Empty, null, [], [], []) { IsApproved = !disabled };
        var authorization = new ExportAuthorization(
            ExportAuthorizationTests.FakeUserService.Create(user),
            ExportAuthorizationTests.FakeEntityService.Create(),
            _services.GetRequiredService<SignOutRecord>(),
            _services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>(),
            new FixedOptions<GlobalSettings>(new GlobalSettings { TimeOut = TimeOut }),
            _clock);
        return new GovernanceExportEndpoint(authorization, evaluator: null!, audit: null!, entities: null!, _clock, log ?? NullLogger<GovernanceExportEndpoint>.Instance);
    }

    private sealed record Listing(GovernanceExportEndpoint Endpoint, RecordingAudit Audit, RecordingLogger<GovernanceExportEndpoint> Log, Lifetime Lifetime);

    /// <summary>The request's lifetime, as the server gives it: aborted by the endpoint, or ended by the browser.</summary>
    private sealed class Lifetime : IHttpRequestLifetimeFeature, IDisposable
    {
        private readonly CancellationTokenSource _browser = new();

        public CancellationToken RequestAborted { get => _browser.Token; set => throw new NotSupportedException(); }

        public bool Aborted { get; private set; }

        public void Abort() => Aborted = true;

        public void GoAway() => _browser.Cancel();

        public void Dispose() => _browser.Dispose();
    }

    /// <summary>A browser that stops reading: every write waits until it is cancelled, and one never cancelled waits for ever.</summary>
    private sealed class StalledStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            new(Task.Delay(Timeout.Infinite, cancellationToken));

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken);
    }

    /// <summary>A connection that drops on the first write: the request is aborted and the write fails, as the server does.</summary>
    private sealed class DroppedStream(Lifetime lifetime) : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            lifetime.GoAway();
            throw new IOException("The client went away.");
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <summary>A response whose client has gone: every flush reports the response completed, as Kestrel's does.</summary>
    private sealed class GoneResponse : IHttpResponseBodyFeature
    {
        public Stream Stream => Stream.Null;

        public PipeWriter Writer { get; } = new GoneWriter();

        public void DisableBuffering()
        {
        }

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task CompleteAsync() => Task.CompletedTask;

        private sealed class GoneWriter : PipeWriter
        {
            private readonly ArrayBufferWriter<byte> _buffer = new();

            public override void Advance(int bytes) => _buffer.Advance(bytes);

            public override Memory<byte> GetMemory(int sizeHint = 0) => _buffer.GetMemory(sizeHint);

            public override Span<byte> GetSpan(int sizeHint = 0) => _buffer.GetSpan(sizeHint);

            public override ValueTask<FlushResult> FlushAsync(CancellationToken cancellationToken = default) =>
                new(new FlushResult(isCanceled: false, isCompleted: true));

            public override void CancelPendingFlush()
            {
            }

            public override void Complete(Exception? exception = null)
            {
            }
        }
    }

    /// <summary>The audit trail, recording each entry's text (ES-004). Any call other than adding an entry fails the test.</summary>
    public class RecordingAudit : DispatchProxy
    {
        public List<string> Comments { get; } = [];

        public static IAuditService Create() => Create<IAuditService, RecordingAudit>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IAuditService.AddAsync) || args is null)
            {
                throw new NotSupportedException($"The list is not expected to call {targetMethod?.Name}.");
            }

            Comments.Add((string)args[4]!);
            return Task.FromResult(Attempt.Succeed(AuditLogOperationStatus.Success));
        }
    }

    /// <summary>A log that records each entry's level and formatted message.</summary>
    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IEnumerable<string> Messages => Entries.Select(entry => entry.Message);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    /// <summary>
    /// An Umbraco with a published cache and no content: the navigation has no roots, so the walk reads nothing. Any other
    /// call to these fakes fails the test (ES-004).
    /// </summary>
    public class EmptyContent : DispatchProxy
    {
        private object? _content;

        public static T Proxy<T>() where T : class => Create<T, EmptyContent>();

        public static IUmbracoContextFactory Contexts()
        {
            var context = Proxy<IUmbracoContext>();
            ((EmptyContent)(object)context)._content = Proxy<IPublishedContentCache>();
            var factory = Proxy<IUmbracoContextFactory>();
            ((EmptyContent)(object)factory)._content = new UmbracoContextReference(context, false, Proxy<IUmbracoContextAccessor>());
            return factory;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IUmbracoContextFactory.EnsureUmbracoContext) or "get_Content" => _content,
            nameof(IDocumentNavigationQueryService.TryGetRootKeys) => Empty(args!),
            _ => throw new NotSupportedException($"An empty site is not expected to be asked {targetMethod?.Name}."),
        };

        private static bool Empty(object?[] args)
        {
            args[0] = Array.Empty<Guid>();
            return true;
        }
    }

    /// <summary>
    /// A response that runs its "on starting" callbacks when the test says the response starts, as the server does
    /// before sending headers; the cookie handler renews a sliding cookie in one of them.
    /// </summary>
    private sealed class StartingResponse : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];

        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));

        public async Task StartAsync()
        {
            for (var i = _starting.Count - 1; i >= 0; i--)
            {
                await _starting[i].Callback(_starting[i].State);
            }
        }
    }
}
