using System.Net;
using System.Text;
using UmbracoSample.Tests.Support;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>One answer from <c>/umbraco/governance/pages.csv</c>, as a browser receives it.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Headers">Every response and content header, by name, ignoring case; values joined with ", ".</param>
/// <param name="Body">The body's bytes.</param>
internal sealed record GovernanceDownload(HttpStatusCode Status, IReadOnlyDictionary<string, string> Headers, byte[] Body)
{
    /// <summary>The rows under the heading row, each by column name, read with an RFC 4180 reader after the byte-order mark.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Rows
    {
        get
        {
            var records = Rfc4180.Parse(Encoding.UTF8.GetString(Body.AsSpan(GovernanceList.ByteOrderMark.Length)));
            var heading = records[0];
            return [.. records.Skip(1).Select(record => (IReadOnlyDictionary<string, string>)heading.Zip(record).ToDictionary(pair => pair.First, pair => pair.Second))];
        }
    }

    /// <summary>The heading row.</summary>
    public IReadOnlyList<string> Columns => Rfc4180.Parse(Encoding.UTF8.GetString(Body.AsSpan(GovernanceList.ByteOrderMark.Length)))[0];

    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}

/// <summary>Opens the governance list the way a browser does when an editor follows its address: a GET with cookies only.</summary>
internal static class GovernanceList
{
    public const string Path = "/umbraco/governance/pages.csv";

    public static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>Downloads the list from <paramref name="host"/>, sending only the headers given.</summary>
    /// <param name="host">The host to ask.</param>
    /// <param name="cookie">The <c>Cookie</c> header to send, such as <see cref="BackOffice.ExposedCookie"/>; none when null.</param>
    /// <param name="accept">The <c>Accept</c> header to send, such as a browser's navigation; none when null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public static Task<GovernanceDownload> DownloadAsync(HttpClient host, string? cookie, string? accept, CancellationToken cancellationToken) =>
        DownloadAsync(host, cookie, accept, null, cancellationToken);

    /// <summary>
    /// Downloads the list from <paramref name="host"/>, sending only the headers given. A <paramref name="traceParent"/>
    /// makes the request's trace ID the one the site logs with this request's lines, so a test can wait for them alone.
    /// </summary>
    /// <param name="host">The host to ask.</param>
    /// <param name="cookie">The <c>Cookie</c> header to send, such as <see cref="BackOffice.ExposedCookie"/>; none when null.</param>
    /// <param name="accept">The <c>Accept</c> header to send, such as a browser's navigation; none when null.</param>
    /// <param name="traceParent">The W3C <c>traceparent</c> header to send; none when null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public static async Task<GovernanceDownload> DownloadAsync(HttpClient host, string? cookie, string? accept, string? traceParent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Path, UriKind.Relative));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (accept is not null)
        {
            request.Headers.Add("Accept", accept);
        }

        if (traceParent is not null)
        {
            request.Headers.Add("traceparent", traceParent);
        }

        using var response = await client.SendAsync(request, cancellationToken);
        var headers = response.Headers.Concat(response.Content.Headers)
            .ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);
        return new GovernanceDownload(response.StatusCode, headers, await response.Content.ReadAsByteArrayAsync(cancellationToken));
    }
}
