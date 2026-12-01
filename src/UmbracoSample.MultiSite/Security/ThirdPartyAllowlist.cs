using UmbracoSample.Security;

namespace UmbracoSample.MultiSite.Security;

/// <summary>
/// The only third-party origins that this host's pages may load anything from (TST-10, CMP-02). The content security
/// policy is built from this list per site, so the browser blocks anything else.
/// </summary>
/// <remarks>
/// Adding an origin is a reviewed code change, never configuration. An entry scoped to a site (by site name, ADR 0026)
/// appears only in that site's policy, never another's (ADR 0020).
/// </remarks>
public static class ThirdPartyAllowlist
{
    public static IReadOnlyList<ThirdPartyOrigin> Origins { get; } =
    [
        // A fictional embedded map that only site-a's pages may frame. No page embeds it yet; it is here so the
        // integration tests can show that one site's entry never widens another site's policy.
        new ThirdPartyOrigin(
            "https://maps.example.org",
            "Embedded map of the society's garden (fictional, ADR 0026 isolation test)",
            new HashSet<ResourceKind> { ResourceKind.Frame },
            new HashSet<string> { "site-a" }),
    ];
}
