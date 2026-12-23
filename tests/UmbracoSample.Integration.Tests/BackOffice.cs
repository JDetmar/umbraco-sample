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

    /// <summary>Umbraco's back-office sign-in cookie, set by the sign-in step; it lasts one time-out and is not renewed by tokens.</summary>
    private const string SignInCookieName = "UMB_UCONTEXT";

    private readonly HttpClient _client;
    private readonly CookieContainer _cookies;

    // The access token as the token response gives it. For the back-office client Umbraco 17 answers with a placeholder
    // and keeps the real token in a cookie, which it swaps in for the placeholder on each request, as for a browser.
    private readonly string _tokenAsReturned;

    private BackOffice(HttpClient client, CookieContainer cookies, string tokenAsReturned, string exposedCookie)
    {
        _client = client;
        _cookies = cookies;
        _tokenAsReturned = tokenAsReturned;
        ExposedCookie = exposedCookie;
    }

    /// <summary>
    /// The exposed back-office cookie as a browser sends it in a <c>Cookie</c> header. It is <c>Secure</c>, which a
    /// browser accepts on localhost and the cookie container does not over plain HTTP, so it is read from the token
    /// response itself.
    /// </summary>
    public string ExposedCookie { get; }

    /// <summary>
    /// Signs in to the back office on <paramref name="site"/>'s host as the back-office client does: the login, then
    /// the authorization code flow with PKCE. The sites refuse concurrent logins, so this ends any other session the same
    /// user has on that host; tests that sign in as the admin run in the governance collection.
    /// </summary>
    /// <param name="handler">
    /// Makes the session's handler around its cookie container, such as one that reaches a <c>*.localhost</c> host as a
    /// browser does; it must not follow redirects. By default, an ordinary handler.
    /// </param>
    public static async Task<BackOffice> SignInAsync(
        HttpClient site,
        string email,
        string password,
        CancellationToken cancellationToken,
        Func<CookieContainer, HttpMessageHandler>? handler = null)
    {
        ArgumentNullException.ThrowIfNull(site);

#pragma warning disable CA2000 // The client owns the handler and disposes it.
        var cookies = new CookieContainer();
        var sessionHandler = handler?.Invoke(cookies) ?? new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = cookies };
#pragma warning restore CA2000
        var client = new HttpClient(sessionHandler, disposeHandler: true) { BaseAddress = site.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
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
            var accessToken = json.RootElement.GetProperty("access_token").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return new BackOffice(client, cookies, accessToken, Exposed(token));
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

    /// <summary>
    /// Uploads a file as the back office does, before any media item uses it; the caller checks the status. Returns the
    /// upload's key, which a property names to take the file.
    /// </summary>
    public async Task<(Guid Upload, HttpResponseMessage Response)> UploadAsync(string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var upload = Guid.NewGuid();
        using var key = new StringContent(upload.ToString());
        using var file = new ByteArrayContent(content);
        using var form = new MultipartFormDataContent { { key, "Id" }, { file, "File", fileName } };
        return (upload, await _client.PostAsync(new Uri($"{Api}/temporary-file", UriKind.Relative), form, cancellationToken));
    }

    /// <summary>
    /// Signs out as the back office does, at the end-session endpoint with the sign-in cookie, which raises Umbraco's
    /// sign-out notification. Like a browser that signed out, the session keeps <see cref="ExposedCookie"/> as it was,
    /// so a test can send it afterwards as a copy would be sent.
    /// </summary>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        var redirect = new Uri(_client.BaseAddress!, "/umbraco/oauth_complete").ToString();
        using var response = await _client.GetAsync(
            new Uri($"{Api}/security/back-office/signout?post_logout_redirect_uri={Uri.EscapeDataString(redirect)}", UriKind.Relative), cancellationToken);
        if ((int)response.StatusCode is not (>= 200 and < 400))
        {
            throw new InvalidOperationException($"sign-out answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    /// <summary>
    /// Revokes the access token as the back office does first when it signs out, a form post with the browser's cookies,
    /// but without the back-office sign-in cookie, as after that cookie has expired: it lasts one time-out from signing in
    /// and the back office does not renew it while it works through tokens. Umbraco signs the exposed scheme out in the
    /// revocation's response.
    /// </summary>
    public async Task RevokeWithoutTheSignInCookieAsync(CancellationToken cancellationToken)
    {
        var cookies = _cookies.GetCookies(_client.BaseAddress!)
            .Where(cookie => cookie.Name is not SignInCookieName and not ExposedCookieName)
            .Select(cookie => $"{cookie.Name}={cookie.Value}")
            .Append(ExposedCookie);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _client.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Api}/security/back-office/revoke", UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = ClientId,
                ["token"] = _tokenAsReturned,
                ["token_type_hint"] = "access_token",
            }),
        };
        request.Headers.Add("Cookie", string.Join("; ", cookies));
        using var response = await client.SendAsync(request, cancellationToken);
        await EnsureAsync(response, "revoke", cancellationToken);
    }

    /// <summary>
    /// Opens the revocation address with a GET that carries only the exposed cookie, as a link or redirect from another
    /// site would make the browser send it (the cookie is SameSite=Lax), and returns the status. It is not a revocation:
    /// the endpoint takes only a form post, and answers this with an error.
    /// </summary>
    public async Task<HttpStatusCode> OpenTheRevocationAddressAsync(CancellationToken cancellationToken)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _client.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{Api}/security/back-office/revoke", UriKind.Relative));
        request.Headers.Add("Cookie", ExposedCookie);
        using var response = await client.SendAsync(request, cancellationToken);
        return response.StatusCode;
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
