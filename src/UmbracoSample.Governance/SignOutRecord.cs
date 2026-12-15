using System.Globalization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;

namespace UmbracoSample.Governance;

/// <summary>
/// When each back-office user last signed out, so the list can refuse a cookie issued before it (ADR 0034; threat model
/// 0002, T18). Umbraco's exposed cookie carries no session or token id, and signing out clears it only in the browser that
/// signed out, so a copy taken earlier would otherwise keep working until it expires. The back office signs out in two
/// steps, and each is recorded:
/// <list type="number">
/// <item>It revokes its token, and Umbraco answers every revocation by signing the exposed scheme out in that request,
/// which carries the exposed cookie and so names the user (<see cref="RecordExposedSignOuts"/>).</item>
/// <item>It opens the end-session endpoint, which raises <see cref="UserLogoutSuccessNotification"/>, the event Umbraco
/// uses itself to revoke all the user's tokens. That endpoint finds the user from the back-office sign-in cookie, which
/// lasts one time-out from signing in and is not renewed while the back office works through tokens, so after that the
/// notification names no user and only the first step records the sign-out.</item>
/// </list>
/// The time is kept in Umbraco's key-value store, in the site database, so every instance of the site reads it. One row
/// per user who has signed out, holding only the time, replaced on each sign-out. A write that fails is logged as an
/// error and does not fail the sign-out: failing it would stop Umbraco deleting the browser's cookie, or revoking the
/// user's tokens, and the user would still be signed out of the back office everywhere else.
/// </summary>
public sealed partial class SignOutRecord(
    IKeyValueService store,
    IUserService users,
    IOptionsMonitor<GlobalSettings> global,
    TimeProvider clock,
    ILogger<SignOutRecord> log)
    : INotificationAsyncHandler<UserLogoutSuccessNotification>
{
    /// <summary>The start of every key this record writes; the rest is the user's id.</summary>
    public const string KeyPrefix = "UmbracoSample.Governance.SignedOut.";

    /// <summary>Records the sign-out of the user it names, by their integer id or, after an external sign-in, their key.</summary>
    public async Task HandleAsync(UserLogoutSuccessNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (await UserIdAsync(notification.AffectedUserId) is { } userId)
        {
            Record(userId);
        }
    }

    /// <summary>
    /// Records a sign-out of the exposed scheme for the user its cookie names, when the request is a form post and the
    /// cookie is one the list would still accept on its age (<see cref="ExportAuthorization.Fresh"/>). Umbraco signs the
    /// scheme out on every answer from the revocation endpoint, errors included, and a link from another site makes the
    /// browser send the cookie (SameSite=Lax) with a GET; the back office revokes with a post, which the browser sends
    /// with the cookie only from the site itself. So a page elsewhere cannot stop an editor's list, and an old copy of a
    /// cookie, which the list refuses anyway, records nothing. A request with no cookie, or one that does not unprotect,
    /// records nothing either.
    /// </summary>
    public void Record(CookieSigningOutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (HttpMethods.IsPost(context.HttpContext.Request.Method)
            && ExportAuthorization.ReadTicket(context.HttpContext, context.Options) is { } read
            && ExportAuthorization.Ticket(read.Principal, read.Properties) is { UserId: { } userId } ticket
            && ExportAuthorization.Fresh(ticket, clock.GetUtcNow(), global.CurrentValue.TimeOut))
        {
            Record(userId);
        }
    }

    /// <summary>
    /// Records every sign-out of the exposed scheme (<see cref="Record(CookieSigningOutContext)"/>), by wrapping the
    /// scheme's <c>OnSigningOut</c> event after Umbraco configures it; Umbraco sets no events on this scheme. An
    /// integration test revokes a token on the real host and checks the earlier cookie is refused, so a change that
    /// replaced the scheme's events would fail it.
    /// </summary>
    public static IServiceCollection RecordExposedSignOuts(IServiceCollection services)
    {
        services.AddOptions<CookieAuthenticationOptions>(ExportAuthorization.Scheme).PostConfigure<SignOutRecord>((options, record) =>
        {
            var signingOut = options.Events.OnSigningOut;
            options.Events.OnSigningOut = context =>
            {
                record.Record(context);
                return signingOut(context);
            };
        });
        return services;
    }

    private void Record(int userId)
    {
        try
        {
            store.SetValue(Key(userId), clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        }
#pragma warning disable CA1031 // Any failure to write is logged, and the sign-out it records goes on (see the class summary).
        catch (Exception exception) when (exception is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            LogNotRecorded(log, exception);
        }
    }

    // Like the list's own log lines, it never names the user (ES-025).
    [LoggerMessage(Level = LogLevel.Error, Message = "Governance list: a back-office sign-out was not recorded, so a copy of that user's exposed cookie stays valid until it expires")]
    private static partial void LogNotRecorded(ILogger logger, Exception exception);

    /// <summary>
    /// When the user last signed out, or null if they never have since this record began. A value that cannot be read
    /// counts as a sign-out at the end of time, so every cookie of that user is refused until they sign out again and the
    /// value is rewritten: the list fails closed rather than trusting a cookie it cannot check.
    /// </summary>
    public DateTimeOffset? LastSignOut(int userId) =>
        store.GetValue(Key(userId)) is not { } value
            ? null
            : DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var signedOut)
                ? signedOut
                : DateTimeOffset.MaxValue;

    private static string Key(int userId) => KeyPrefix + userId.ToString(CultureInfo.InvariantCulture);

    // As Umbraco reads the same notification: an integer id, or a key when the user signed in with an external login.
    private async Task<int?> UserIdAsync(string? affected)
    {
        if (int.TryParse(affected, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return id;
        }

        return Guid.TryParse(affected, out var key) && await users.GetAsync(key) is { } user ? user.Id : null;
    }
}
