using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>Why the list was refused, for the log line, which never names the user (ES-025).</summary>
public enum ExportRefusal
{
    /// <summary>Not refused.</summary>
    None,

    /// <summary>No valid back-office cookie, or one with no user id.</summary>
    NotSignedIn,

    /// <summary>The cookie has expired, or was issued longer ago than the back-office time-out.</summary>
    StaleTicket,

    /// <summary>The cookie was issued before the user last signed out of the back office.</summary>
    SignedOut,

    /// <summary>The cookie was issued before the user's password last changed.</summary>
    PasswordChanged,

    /// <summary>The cookie names a user that does not exist.</summary>
    NoSuchUser,

    /// <summary>The user is disabled or locked out.</summary>
    UserBlocked,

    /// <summary>None of the user's groups gives the Content section.</summary>
    NoContentSection,
}

/// <summary>What the back-office cookie says, as far as the list trusts it: the user's id and the ticket's times.</summary>
/// <param name="UserId">The user id claim, or null when it is missing or not a number.</param>
/// <param name="Issued">When the ticket was issued (or last renewed).</param>
/// <param name="Expires">When the ticket expires.</param>
public sealed record ExportTicket(int? UserId, DateTimeOffset? Issued, DateTimeOffset? Expires);

/// <summary>The answer to one request for the list.</summary>
/// <param name="Refusal">Why it was refused, or <see cref="ExportRefusal.None"/>.</param>
/// <param name="User">The user, loaded for this request, when the list is allowed.</param>
/// <param name="Scope">The pages the user may download; nothing when refused.</param>
public sealed record ExportDecision(ExportRefusal Refusal, IUser? User, ExportScope Scope)
{
    /// <summary>401 when the cookie does not prove who is asking, 403 when it does and that user may not have the list.</summary>
    public int StatusCode => Refusal switch
    {
        ExportRefusal.None => StatusCodes.Status200OK,
        ExportRefusal.NotSignedIn or ExportRefusal.StaleTicket or ExportRefusal.SignedOut or ExportRefusal.PasswordChanged => StatusCodes.Status401Unauthorized,
        _ => StatusCodes.Status403Forbidden,
    };

    public static ExportDecision Refuse(ExportRefusal refusal) => new(refusal, null, ExportScope.Under([]));
}

/// <summary>
/// Who may download the governance list, and which pages they get (ADR 0033 as amended by ADR 0034; research R2; contracts/governance-export.md,
/// "Authentication and authorization" and "Scope"; threat model 0002, T18). The request authenticates with Umbraco's
/// "exposed" back-office cookie, which a browser sends when an editor opens the address directly. The cookie is trusted
/// for the user's id and the ticket's times only: its section claims are a snapshot that outlives a disabled account, so
/// the user, their state, their groups' sections and their start nodes are loaded again on every request.
/// </summary>
public sealed class ExportAuthorization(
    IUserService users,
    IEntityService entities,
    SignOutRecord signOuts,
    IOptionsMonitor<CookieAuthenticationOptions> cookies,
    IOptionsMonitor<GlobalSettings> global,
    TimeProvider clock)
{
    /// <summary>Umbraco's cookie scheme for back-office users outside the back office (<c>UmbracoBackOfficeExposed</c>).</summary>
    public const string Scheme = Constants.Security.BackOfficeExposedAuthenticationType;

    /// <summary>Reads the request's exposed cookie (<see cref="ReadTicket"/>) and decides.</summary>
    public ExportDecision Authorize(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Decide(ReadTicket(context, cookies.Get(Scheme)) is { } ticket ? Ticket(ticket.Principal, ticket.Properties) : null);
    }

    /// <summary>
    /// The ticket in the request's exposed cookie, read with the scheme's own cookie name, cookie manager and data protection, or null
    /// when there is none or it does not unprotect (ADR 0034). The list reads it rather than authenticating the scheme,
    /// because the cookie handler renews a sliding ticket past half its life on any request that authenticates it; read
    /// here, nothing on the list's request can renew the cookie, whatever address routes to it and however the scheme's
    /// events are configured, so a copied cookie cannot be kept alive by downloading the list. Expiry is checked by
    /// <see cref="Fresh"/>. A scheme that kept its tickets in a session store would give a ticket with no user id, which
    /// is refused.
    /// </summary>
    public static AuthenticationTicket? ReadTicket(HttpContext context, CookieAuthenticationOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        var cookie = options.CookieManager.GetRequestCookie(context, options.Cookie.Name!);
        return string.IsNullOrEmpty(cookie) ? null : options.TicketDataFormat.Unprotect(cookie);
    }

    /// <summary>The ticket the list relies on: the user id claim and the issue and expiry times.</summary>
    public static ExportTicket Ticket(ClaimsPrincipal principal, AuthenticationProperties properties)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(properties);

        var id = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return new ExportTicket(
            int.TryParse(id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var userId) ? userId : null,
            properties.IssuedUtc,
            properties.ExpiresUtc);
    }

    /// <summary>
    /// Checks, the first failure deciding: a ticket at all; its age; the ticket is newer than the user's last sign-out
    /// (ADR 0034); the user it names exists; the ticket is newer than the user's last password change; the user is neither disabled nor locked out; a group
    /// gives the Content section. Then works out the scope from the user's start nodes.
    /// </summary>
    public ExportDecision Decide(ExportTicket? ticket)
    {
        if (ticket?.UserId is not { } userId)
        {
            return ExportDecision.Refuse(ExportRefusal.NotSignedIn);
        }

        if (!Fresh(ticket, clock.GetUtcNow(), global.CurrentValue.TimeOut))
        {
            return ExportDecision.Refuse(ExportRefusal.StaleTicket);
        }

        // In whole seconds, as the cookie keeps its issue time, and a sign-out in the second the ticket was issued counts
        // as after it: a sign-in that follows a sign-out within the same second is not something a person does.
        if (signOuts.LastSignOut(userId) is { } signedOut && WholeSeconds(ticket.Issued!.Value) <= WholeSeconds(signedOut))
        {
            return ExportDecision.Refuse(ExportRefusal.SignedOut);
        }

        if (users.GetUserById(userId) is not { } user)
        {
            return ExportDecision.Refuse(ExportRefusal.NoSuchUser);
        }

        if (user.LastPasswordChangeDate is { } changed && WholeSeconds(AsUtc(changed)) > WholeSeconds(ticket.Issued!.Value))
        {
            return ExportDecision.Refuse(ExportRefusal.PasswordChanged);
        }

        // The flags themselves, not UserState: it reports an unapproved user with an invitation and no recorded sign-in
        // as Invited rather than Disabled.
        if (!user.IsApproved || user.IsLockedOut)
        {
            return ExportDecision.Refuse(ExportRefusal.UserBlocked);
        }

        if (!user.AllowedSections.Contains(Constants.Applications.Content, StringComparer.Ordinal))
        {
            return ExportDecision.Refuse(ExportRefusal.NoContentSection);
        }

        return new ExportDecision(ExportRefusal.None, user, Scope(user));
    }

    /// <summary>
    /// A ticket is fresh while it has not expired and is no older than the back-office time-out (ADR 0034). The back
    /// office signs in to the scheme again with every new access token, and an idle back office asks for none, so its
    /// cookie keeps the issue time of the last token for as long as the session lasts: the whole time-out after the last
    /// refresh. The list reads the ticket itself (<see cref="ReadTicket"/>), so this is where an expired one is refused,
    /// and it never renews the cookie, so a copied cookie stops working within the time-out of the last refresh, and
    /// sooner when the user signs out (<see cref="SignOutRecord"/>).
    /// </summary>
    public static bool Fresh(ExportTicket ticket, DateTimeOffset now, TimeSpan timeOut)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (ticket.Issued is not { } issued)
        {
            return false;
        }

        return now - issued <= timeOut && (ticket.Expires is not { } expires || now < expires);
    }

    /// <summary>
    /// The pages under the user's content start nodes, from Umbraco's own calculation, which combines the user's start
    /// nodes with their groups' and drops any in the recycle bin; every site when one is the content root. Computed with
    /// no cache, so a change to the user or a group applies to the next request.
    /// </summary>
    private ExportScope Scope(IUser user)
    {
        var ids = user.CalculateContentStartNodeIds(entities, AppCaches.NoCache) ?? [];
        if (ids.Contains(Constants.System.Root))
        {
            return ExportScope.AllSites;
        }

        return ExportScope.Under(ids
            .Select(id => entities.GetKey(id, UmbracoObjectTypes.Document))
            .Where(attempt => attempt.Success)
            .Select(attempt => attempt.Result));
    }

    // Umbraco stores the last password change in UTC and may read it back unspecified.
    // The cookie keeps its issue time in whole seconds (RFC 1123), so a change in the second the ticket was issued
    // cannot be told apart from one just before it; it counts as before, or a first sign-in right after an account's
    // password is set would be refused.
    private static DateTimeOffset WholeSeconds(DateTimeOffset value) =>
        value.AddTicks(-(value.UtcTicks % TimeSpan.TicksPerSecond));

    private static DateTimeOffset AsUtc(DateTime value) =>
        new(value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
