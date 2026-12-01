using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// <c>Site:TestEditors</c>: a client secret that, in Development only, gives each site an API user in its editor group,
/// so the integration tests can sign in as a site's editor and show that the other site is refused (ADR 0027). The
/// secret is generated per test run and set only by the test fixture; any other environment refuses to start with it.
/// </summary>
public sealed class SiteTestEditorsOptions
{
    public const string Section = "Site:TestEditors";

    public string? ClientSecret { get; set; }
}

/// <summary>Refuses test editors outside Development, so a stray setting can never add a back-office user in dev or later.</summary>
public sealed class SiteTestEditorsOptionsValidator(IHostEnvironment environment) : IValidateOptions<SiteTestEditorsOptions>
{
    public ValidateOptionsResult Validate(string? name, SiteTestEditorsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return string.IsNullOrEmpty(options.ClientSecret) || environment.IsDevelopment()
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{SiteTestEditorsOptions.Section} is for the integration tests and is refused outside Development.");
    }
}

/// <summary>Creates each site's test editor when <see cref="SiteTestEditorsOptions.ClientSecret"/> is set.</summary>
public sealed class SiteTestEditors(
    IOptions<SiteTestEditorsOptions> options,
    IHostEnvironment environment,
    IUserService users,
    IBackOfficeUserClientCredentialsManager credentials)
{
    /// <summary>The OAuth client id of a site's test editor; Umbraco requires the <c>umbraco-back-office-</c> prefix.</summary>
    public static string ClientId(string site) => $"umbraco-back-office-{site}-test-editor";

    public async Task EnsureAsync(string site, IUserGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var secret = options.Value.ClientSecret;
        if (string.IsNullOrEmpty(secret) || !environment.IsDevelopment())
        {
            return;
        }

        var key = UserKey(site);
        if (await users.GetAsync(key) is null)
        {
            var created = await users.CreateAsync(Constants.Security.SuperUserKey, new UserCreateModel
            {
                Id = key,
                Kind = UserKind.Api,
                Email = $"{site}-test-editor@example.com",
                UserName = $"{site}-test-editor@example.com",
                Name = $"{site} test editor",
                UserGroupKeys = new HashSet<Guid> { group.Key },
            }, approveUser: true);
            if (!created.Success)
            {
                throw new InvalidOperationException($"Creating the test editor of site '{site}' failed: {created.Status}.");
            }
        }

        if (!(await credentials.GetClientIdsAsync(key)).Contains(ClientId(site)))
        {
            var saved = await credentials.SaveAsync(key, ClientId(site), secret);
            if (!saved.Success)
            {
                throw new InvalidOperationException($"Saving the test editor's client credentials of site '{site}' failed: {saved.Result}.");
            }
        }
    }

    private static Guid UserKey(string site) =>
        new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"umbraco-sample:test-editor:{site}")).AsSpan(0, 16));
}
