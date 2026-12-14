using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>
/// <c>GET /umbraco/governance/pages.csv</c>: the governance list (FR-015, FR-016, FR-023; ADR 0033;
/// contracts/governance-export.md). A signed-in back-office user with the Content section opens it by address and gets
/// one row per published page of their sites. Anyone else gets 401 or 403 with an empty body, written here, so no
/// cookie handler challenges with a redirect to a sign-in page, whatever the request accepts (SC-006).
/// </summary>
public sealed partial class GovernanceExportEndpoint(
    ExportAuthorization authorization,
    GovernanceEvaluator evaluator,
    IAuditService audit,
    IEntityService entities,
    TimeProvider clock,
    ILogger<GovernanceExportEndpoint> logger)
{
    /// <summary>The list's fixed address, which the editor guide gives (FR-023).</summary>
    public const string Path = "/umbraco/governance/pages.csv";

    /// <summary>The longest the walk and the writing may take (contracts/governance-export.md, "Limits"; ES-043).</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    /// <summary>The length of the audit trail's comment column (Umbraco's <c>umbracoLog.logComment</c>).</summary>
    private const int AuditCommentLength = 4000;

    private static readonly UTF8Encoding Utf8WithoutPreamble = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>How much of the file is sent at a time.</summary>
    private const int FlushSize = 16 * 1024;

    /// <summary>Maps the list's address on <paramref name="endpoints"/>.</summary>
    public static IEndpointConventionBuilder Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        return endpoints.MapGet(Path, (HttpContext context) => context.RequestServices.GetRequiredService<GovernanceExportEndpoint>().HandleAsync(context));
    }

    /// <summary>Authorizes, then writes the list, its audit entries and one log line; or refuses with an empty body.</summary>
    public async Task HandleAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.Headers.CacheControl = "no-store";

        var decision = await authorization.AuthorizeAsync(context);
        if (decision.User is not { } user)
        {
            await RefuseAsync(context, decision);
            return;
        }

        using var timeout = new CancellationTokenSource(Deadline, clock);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, context.RequestAborted);
        IReadOnlyList<PageRow>? rows;
        try
        {
            rows = await WriteAsync(context, decision.Scope, stop.Token);
        }
        catch (Exception exception) when (stop.IsCancellationRequested && exception is OperationCanceledException or IOException)
        {
            Stop(context, timeout.IsCancellationRequested ? "timed out" : "cancelled");
            return;
        }

        if (rows is null)
        {
            Stop(context, "cancelled");
            return;
        }

        await AuditAsync(user, rows);
        LogSent(logger, rows.Count);
    }

    /// <summary>Cuts the response short, so the browser shows a failed download rather than a partial file as complete.</summary>
    private void Stop(HttpContext context, string outcome)
    {
        LogStopped(logger, outcome);
        context.Abort();
    }

    private async Task RefuseAsync(HttpContext context, ExportDecision decision)
    {
        // A cookie that authenticated but is refused is signed out, which also stops the cookie handler renewing it on
        // this response: a stale or superseded cookie must not come back fresh (threat model 0002, T18).
        if (decision.Refusal is ExportRefusal.StaleTicket or ExportRefusal.PasswordChanged)
        {
            await context.SignOutAsync(ExportAuthorization.Scheme);
        }

        context.Response.StatusCode = decision.StatusCode;
        context.Response.Headers.CacheControl = "no-store";
        if (decision.Refusal is ExportRefusal.NotSignedIn)
        {
            // Anyone can send these, scanners included, so they are not worth a line each in production (ES-048).
            LogAnonymous(logger);
        }
        else
        {
            LogRefused(logger, decision.StatusCode, decision.Refusal);
        }
    }

    /// <summary>Writes the list and returns its rows, or null when the response reports the client gone.</summary>
    private async Task<IReadOnlyList<PageRow>?> WriteAsync(HttpContext context, ExportScope scope, CancellationToken cancellationToken)
    {
        var snapshot = evaluator.Evaluate(cancellationToken);
        var rows = scope.Select(snapshot.Nodes, snapshot.Result.Rows);

        var response = context.Response;
        response.ContentType = "text/csv; charset=utf-8";
        response.Headers.ContentDisposition = $"attachment; filename=\"governance-pages-{clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv\"";

        // The domain leads the first piece with the byte-order mark, so the encoding adds none of its own. Every flush
        // takes the stop token: a StreamWriter would flush again without it when disposed, and a browser that stopped
        // reading would then hold the list past its deadline. A flush that reports the response completed means the
        // client has gone: the server completes the response at once and cancels RequestAborted only later, so the
        // flush can say so before the token does.
        var body = response.BodyWriter;
        var unflushed = 0;
        foreach (var line in GovernanceCsv.Lines(rows))
        {
            unflushed += (int)Utf8WithoutPreamble.GetBytes(line, body);
            if (unflushed >= FlushSize)
            {
                if (Gone(await body.FlushAsync(cancellationToken)))
                {
                    return null;
                }

                unflushed = 0;
            }
        }

        return Gone(await body.FlushAsync(cancellationToken)) ? null : rows;

        static bool Gone(FlushResult flushed) => flushed.IsCompleted || flushed.IsCanceled;
    }

    /// <summary>
    /// The download in Umbraco's audit trail (ES-026): one entry per site in the file, on that site's home page, with
    /// the user and the number of its pages, so an administrator finds it in the home page's history; one entry on the
    /// content root when the file holds no page. The response has been sent by now, so a failure here is logged as an
    /// error rather than turned into a failed download.
    /// </summary>
    private async Task AuditAsync(Umbraco.Cms.Core.Models.Membership.IUser user, IReadOnlyList<PageRow> rows)
    {
        var sites = rows.GroupBy(row => row.Site).Select(site => (Site: site.Key, Pages: site.Count())).ToList();
        var entries = sites.Count == 0
            ? [(Umbraco.Cms.Core.Constants.System.Root, AuditComment(null, 0, 0, 0))]
            : sites.Select(site => (Id(site.Site.Key), AuditComment(site.Site.Name, site.Pages, rows.Count, sites.Count))).ToList();
        try
        {
            foreach (var (objectId, comment) in entries)
            {
                // The 17.9.0 history shows a Custom entry's parameters, not its comment, so the text goes in both.
                var added = await audit.AddAsync(AuditType.Custom, user.Key, objectId, nameof(UmbracoObjectTypes.Document), comment, comment);
                if (!added.Success)
                {
                    LogAuditFailed(logger, added.Result.ToString(), null);
                }
            }
        }
#pragma warning disable CA1031 // The list has been sent; the failure is surfaced in the log, not to the user.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogAuditFailed(logger, exception.GetType().Name, exception);
        }

        int Id(Guid key) =>
            entities.GetId(key, UmbracoObjectTypes.Document) is { Success: true } id ? id.Result : Umbraco.Cms.Core.Constants.System.Root;
    }

    /// <summary>An audit entry's text, within the audit trail's comment column.</summary>
    /// <param name="site">The site the entry is for, or null when the file holds no page.</param>
    /// <param name="pages">The number of that site's pages in the file.</param>
    /// <param name="total">The number of pages in the file.</param>
    /// <param name="sites">The number of sites in the file.</param>
    public static string AuditComment(string? site, int pages, int total, int sites)
    {
        var comment = site is null
            ? "Governance list downloaded: no pages."
            : sites == 1
                ? $"Governance list downloaded: {Pages(pages)} of {site}."
                : $"Governance list downloaded: {Pages(pages)} of {site}, in a file of {Pages(total)} from {sites.ToString(CultureInfo.InvariantCulture)} sites.";
        return comment.Length <= AuditCommentLength ? comment : string.Concat(comment.AsSpan(0, AuditCommentLength - 1), "…");

        static string Pages(int count) => count == 1 ? "1 page" : $"{count.ToString(CultureInfo.InvariantCulture)} pages";
    }

    // ES-025: the log names neither the user nor any page or owner; the audit trail holds who downloaded it.
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Governance list sent: {Rows} rows")]
    private static partial void LogSent(ILogger logger, int rows);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Governance list refused with {Status}: {Refusal}")]
    private static partial void LogRefused(ILogger logger, int status, ExportRefusal refusal);

    [LoggerMessage(EventId = 5, Level = LogLevel.Debug, Message = "Governance list refused with 401: not signed in")]
    private static partial void LogAnonymous(ILogger logger);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Governance list stopped: {Outcome}")]
    private static partial void LogStopped(ILogger logger, string outcome);

    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Governance list sent, but its audit entry was not written: {Reason}")]
    private static partial void LogAuditFailed(ILogger logger, string reason, Exception? exception);
}
