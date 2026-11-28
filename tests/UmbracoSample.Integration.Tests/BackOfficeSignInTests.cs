using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The back-office sign-in starts behind a TLS-ending proxy, as on Azure Container Apps: the authorization request the
/// smoke test sends is answered with a redirect to the login page, and the site takes the scheme from
/// X-Forwarded-Proto, so the redirect stays on https.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BackOfficeSignInTests(SiteFixture site)
{
    [Fact]
    public async Task The_sign_in_starts_and_keeps_the_forwarded_https_scheme()
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = site.Web.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        var host = site.Web.BaseAddress!.Authority;
        var query = "client_id=umbraco-back-office"
            + $"&redirect_uri={Uri.EscapeDataString($"https://{host}/umbraco/oauth_complete")}"
            + "&response_type=code&scope=offline_access"
            + "&code_challenge=smoke-test-code-challenge-0123456789abcdefghij&code_challenge_method=S256";
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/umbraco/management/api/v1/security/back-office/authorize?{query}");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).ShouldBe(302, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var location = response.Headers.Location!;
        if (location.IsAbsoluteUri)
        {
            location.Scheme.ShouldBe("https", "the site must take the visitor's scheme from the ingress");
        }

        location.OriginalString.ShouldContain("/umbraco/login", Case.Insensitive);
    }
}
