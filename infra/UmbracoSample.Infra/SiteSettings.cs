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
    string? Theme = null)
{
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
            Theme: config.Get("theme"));

        settings.Validate();
        return settings;
    }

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

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}$")]
    private static partial Regex ThemeFormat();

    [GeneratedRegex("^[a-z](?!.*--)[a-z0-9-]{1,14}[a-z0-9]$")]
    private static partial Regex SiteSlugFormat();

    [GeneratedRegex("^[a-z0-9.-]+(/[a-z0-9._-]+)+@sha256:[0-9a-f]{64}$")]
    private static partial Regex ImageByDigest();
}
