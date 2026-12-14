using System.Globalization;
using System.Text.RegularExpressions;
using Pulumi;

namespace UmbracoSample.Infra;

/// <summary>Per-environment settings, parsed and validated before any resource is declared (ES-021).</summary>
public sealed partial record SiteSettings(
    string Environment,
    int MinReplicas,
    int MaxReplicas,
    decimal MonthlyBudget,
    string Image,
    bool EnableEdge,
    bool UptimeTest = false,
    string SiteSlug = SiteSettings.DefaultSiteSlug,
    bool MapStub = false,
    string? Theme = null,
    IReadOnlyList<string>? Hostnames = null,
    string? GovernanceStartDate = null)
{
    /// <summary>At most this many custom hostnames per app: each needs two DNS records added by hand (ADR 0024, R5).</summary>
    public const int MaxHostnames = 5;

    /// <summary>The custom hostnames bound to the site's app, or none (ADR 0024).</summary>
    public IReadOnlyList<string> HostnameList => Hostnames ?? [];

    /// <summary>The slug of this repository's site; with it, every resource keeps the name it had before slugs (ADR 0020).</summary>
    public const string DefaultSiteSlug = "umbraco-sample";

    public static SiteSettings From(Config config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var settings = new SiteSettings(
            Environment: config.Require("environment"),
            MinReplicas: int.Parse(config.Get("minReplicas") ?? "0", CultureInfo.InvariantCulture),
            MaxReplicas: int.Parse(config.Get("maxReplicas") ?? "1", CultureInfo.InvariantCulture),
            MonthlyBudget: decimal.Parse(config.Require("monthlyBudget"), CultureInfo.InvariantCulture),
            Image: ResolveImage(config.Get("image"), System.Environment.GetEnvironmentVariable("SITE_IMAGE")),
            EnableEdge: bool.Parse(config.Get("enableEdge") ?? "false"),
            UptimeTest: bool.Parse(config.Get("uptimeTest") ?? "false"),
            SiteSlug: config.Get("siteSlug") ?? DefaultSiteSlug,
            MapStub: bool.Parse(config.Get("mapStub") ?? "false"),
            Theme: config.Get("theme"),
            Hostnames: ParseHostnames(config.Get("hostnames")),
            GovernanceStartDate: config.Get("governanceStartDate"));

        settings.Validate();
        return settings;
    }

    /// <summary>
    /// The stack's <c>hostnames</c> setting: a comma-separated list, set as a config secret so the domain stays out of
    /// committed files (ADR 0024). The hostnames are not credentials, and they decide how many resources are declared,
    /// so they are read as plain text; Pulumi warns about that on every run.
    /// </summary>
    public static IReadOnlyList<string> ParseHostnames(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// The first label of a hostname, such as <c>www</c> or <c>site-a</c>. It names the hostname's resources, so the
    /// domain never appears in resource names or in the deploy's public log.
    /// </summary>
    public static string HostnameLabel(string hostname) => hostname[..hostname.IndexOf('.', StringComparison.Ordinal)];

    /// <summary>
    /// The image comes from stack config when pinned there (prod), otherwise from SITE_IMAGE, which CD sets to the
    /// digest main just published (ADR 0013). Dev's committed stack file holds no image, so a stale local file can
    /// never roll the site back.
    /// </summary>
    public static string ResolveImage(string? configured, string? fromEnvironment) =>
        !string.IsNullOrWhiteSpace(configured) ? configured
        : !string.IsNullOrWhiteSpace(fromEnvironment) ? fromEnvironment
        : throw new ArgumentException("image is not set: CD passes SITE_IMAGE (ADR 0013); for a local preview run `make infra-preview STACK=dev`, which looks up the image main last published.");

    /// <summary>Rejects settings that would break the hosting decisions in ADR 0004 and ADR 0010.</summary>
    public void Validate()
    {
        // The slug names the site's resources (ADR 0020). The longest name built from it, "<slug>-staging-db-user",
        // must fit the 32-character limit on Container Apps jobs.
        if (!SiteSlugFormat().IsMatch(SiteSlug))
        {
            throw new ArgumentException($"siteSlug must be 3 to 16 lower-case letters, digits and single hyphens, starting with a letter and not ending with a hyphen, not '{SiteSlug}'.");
        }

        if (Environment is not ("dev" or "staging" or "prod"))
        {
            throw new ArgumentException($"environment must be dev, staging or prod, not '{Environment}'.");
        }

        if (MinReplicas < 0 || MaxReplicas < 1 || MinReplicas > MaxReplicas)
        {
            throw new ArgumentException("replicas must satisfy 0 <= minReplicas <= maxReplicas and maxReplicas >= 1.");
        }

        // Umbraco needs a shared data-protection key ring and explicit server roles before it can scale out (DEV-015).
        if (MaxReplicas > 1)
        {
            throw new ArgumentException("maxReplicas must be 1 until data protection keys are shared and server roles are set (DEV-015).");
        }

        if (Environment == "prod" && MinReplicas < 1)
        {
            throw new ArgumentException("prod keeps at least one warm replica; Umbraco cold starts are slow (ADR 0004).");
        }

        if (Environment == "prod" && !EnableEdge)
        {
            throw new ArgumentException("prod must sit behind the edge (Front Door with WAF, HSTS); see ADR 0010 and DEV-010.");
        }

        // Three regions every 15 minutes probe about every 5 minutes, inside the 300-second scale-in cooldown, so a
        // scale-to-zero app would never sleep: more than the dev budget. Such stacks rely on the daily smoke test (OPS-03).
        if (UptimeTest && MinReplicas < 1)
        {
            throw new ArgumentException("uptimeTest needs minReplicas >= 1: probing a scale-to-zero app keeps it awake and wakes it cold.");
        }

        // The MAP stand-in has unauthenticated test controls and is no real marketing platform: dev only, with no edge
        // (ADR 0022; threat model 0001, R2 accepted for dev only by the owner on 2026-11-30).
        if (MapStub && (Environment != "dev" || EnableEdge))
        {
            throw new ArgumentException("mapStub is for dev without an edge only (ADR 0022).");
        }

        // The site refuses to start on a theme it does not build (docs/themes.md); this only rejects a malformed name early.
        if (Theme is not null && !ThemeFormat().IsMatch(Theme))
        {
            throw new ArgumentException($"theme must be a lower-case theme name such as spruce, not '{Theme}'.");
        }

        ValidateHostnames();

        // The site refuses to start on a start date that is not an ISO date (research R9 of the page owner spec); this
        // refuses it before anything is deployed. Unset is allowed: the site then reports the missing decision itself.
        if (GovernanceStartDate is not null
            && !DateOnly.TryParseExact(GovernanceStartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new ArgumentException($"governanceStartDate must be a date in the form yyyy-MM-dd, not '{GovernanceStartDate}'.");
        }

        if (MonthlyBudget <= 0)
        {
            throw new ArgumentException("monthlyBudget must be positive (ES-047).");
        }



        if (Image.EndsWith("@sha256:" + new string('0', 64), StringComparison.Ordinal))
        {
            throw new ArgumentException("image is still the placeholder digest; set the digest CI published from main.");
        }

        // ES-049: releases are promoted by digest, never by a mutable tag.
        if (!ImageByDigest().IsMatch(Image))
        {
            throw new ArgumentException($"image must be pinned by sha256 digest, not '{Image}'.");
        }
    }

    private void ValidateHostnames()
    {
        var hostnames = HostnameList;
        if (hostnames.Count == 0)
        {
            return;
        }

        // DNS records kept by hand are accepted for dev only (threat model 0002, R5).
        if (Environment != "dev")
        {
            throw new ArgumentException("hostnames are for dev only: their DNS records are kept by hand, an accepted risk for dev only (ADR 0024, R5).");
        }

        // With an edge, Front Door owns the public hostnames and the app keeps only its own address (ADR 0010).
        if (EnableEdge)
        {
            throw new ArgumentException("hostnames bind to the app only while there is no edge (ADR 0024); with an edge they belong to Front Door.");
        }

        if (hostnames.Count > MaxHostnames)
        {
            throw new ArgumentException($"hostnames holds {hostnames.Count} names; at most {MaxHostnames}, as each needs two DNS records kept by hand (ADR 0024, R5).");
        }

        foreach (var hostname in hostnames)
        {
            // A subdomain only: an apex needs an A record and HTTP validation, which this stack does not support.
            if (!HostnameFormat().IsMatch(hostname))
            {
                throw new ArgumentException($"hostnames must be lower-case subdomains such as www.example.org (at least three labels, no wildcard), not '{hostname}'.");
            }
        }

        if (hostnames.Distinct(StringComparer.Ordinal).Count() != hostnames.Count)
        {
            throw new ArgumentException("hostnames lists a name twice.");
        }

        if (hostnames.Select(HostnameLabel).Distinct(StringComparer.Ordinal).Count() != hostnames.Count)
        {
            throw new ArgumentException("each hostname needs its own first label (such as www or site-a): the label names its certificate.");
        }
    }

    // Each label 1 to 63 characters, letters, digits and inner hyphens; at least three labels; 253 characters at most.
    [GeneratedRegex("^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\\.){2,}[a-z]([a-z0-9-]{0,61}[a-z0-9])?$")]
    private static partial Regex HostnameFormat();

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}$")]
    private static partial Regex ThemeFormat();

    [GeneratedRegex("^[a-z](?!.*--)[a-z0-9-]{1,14}[a-z0-9]$")]
    private static partial Regex SiteSlugFormat();

    [GeneratedRegex("^[a-z0-9.-]+(/[a-z0-9._-]+)+@sha256:[0-9a-f]{64}$")]
    private static partial Regex ImageByDigest();
}
