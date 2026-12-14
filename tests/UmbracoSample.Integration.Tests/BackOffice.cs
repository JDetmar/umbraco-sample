using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// A back-office session for tests: signs in as a user through the back office's own flow (sign-in, authorize with PKCE,
/// token), as the browser does, and calls the Management API with the token. Adds no test-only user or client to the site.
/// </summary>
internal sealed class BackOffice : IDisposable
{
    private const string ClientId = "umbraco-back-office";
    private const string Api = "/umbraco/management/api/v1";

    /// <summary>Umbraco's cookie for back-office users outside the back office, which the token step sets (ADR 0033).</summary>
    private const string ExposedCookieName = "UMB_UCONTEXT_EXPOSED";

    private readonly HttpClient _client;

    private BackOffice(HttpClient client, string exposedCookie)
    {
        _client = client;
        ExposedCookie = exposedCookie;
    }

    /// <summary>
    /// The exposed back-office cookie as a browser sends it in a <c>Cookie</c> header. It is <c>Secure</c>, which a
    /// browser accepts on localhost and the cookie container does not over plain HTTP, so it is read from the token
    /// response itself.
    /// </summary>
    public string ExposedCookie { get; }

    public static async Task<BackOffice> SignInAsync(HttpClient site, string email, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(site);

#pragma warning disable CA2000 // The client owns the handler and disposes it.
        var handler = new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() };
#pragma warning restore CA2000
        var client = new HttpClient(handler, disposeHandler: true) { BaseAddress = site.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        try
        {
            using (var login = await client.PostAsJsonAsync(new Uri($"{Api}/security/back-office/login", UriKind.Relative), new { username = email, password }, cancellationToken))
            {
                await EnsureAsync(login, "sign-in", cancellationToken);
            }

            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var redirect = new Uri(site.BaseAddress!, "/umbraco/oauth_complete").ToString();
            var query = $"client_id={ClientId}&redirect_uri={Uri.EscapeDataString(redirect)}&response_type=code&scope=offline_access"
                + $"&code_challenge={challenge}&code_challenge_method=S256&state=test";

            string code;
            using (var authorize = await client.GetAsync(new Uri($"{Api}/security/back-office/authorize?{query}", UriKind.Relative), cancellationToken))
            {
                var location = authorize.Headers.Location ?? throw new InvalidOperationException($"authorize answered {(int)authorize.StatusCode} with no redirect.");
                var absolute = location.IsAbsoluteUri ? location : new Uri(site.BaseAddress!, location);
                code = System.Web.HttpUtility.ParseQueryString(absolute.Query)["code"]
                    ?? throw new InvalidOperationException($"authorize redirected with no code: {absolute.GetLeftPart(UriPartial.Path)}");
            }

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirect,
                ["client_id"] = ClientId,
                ["code_verifier"] = verifier,
            });
            using var token = await client.PostAsync(new Uri($"{Api}/security/back-office/token", UriKind.Relative), form, cancellationToken);
            await EnsureAsync(token, "token", cancellationToken);
            using var json = JsonDocument.Parse(await token.Content.ReadAsStringAsync(cancellationToken));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("access_token").GetString());
            return new BackOffice(client, Exposed(token));
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>A Management API request with a JSON body, or none; the caller checks the status.</summary>
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri($"{Api}{path}", UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, cancellationToken);
    }

    /// <summary>A Management API request that must succeed; returns the JSON body, or null when there is none.</summary>
    public async Task<JsonNode?> CallAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, path, body, cancellationToken);
        await EnsureAsync(response, $"{method} {path}", cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text);
    }

    public void Dispose() => _client.Dispose();

    private static async Task EnsureAsync(HttpResponseMessage response, string step, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{step} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    // Every part of the cookie, in case the cookie manager splits a large one into chunks.
    private static string Exposed(HttpResponseMessage token) =>
        string.Join("; ", (token.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [])
            .Where(cookie => cookie.StartsWith(ExposedCookieName, StringComparison.Ordinal))
            .Select(cookie => cookie[..cookie.IndexOf(';', StringComparison.Ordinal)]));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
