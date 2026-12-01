namespace UmbracoSample.Security;

/// <summary>
/// A site's name: the first label of its hostname, such as <c>www</c> or <c>site-a</c> (ADR 0026). Per-site settings
/// (the allowlist's scope, the redirect maps and the theme) are keyed by it, so no committed file names the domain, and
/// the same settings apply under <c>make run</c> (<c>site-a.localhost</c>) and in dev (<c>site-a.sample.&lt;domain&gt;</c>).
/// </summary>
public static class SiteName
{
    /// <summary>True for a lower-case DNS label: ASCII letters, digits and inner hyphens, at most 63 characters.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrEmpty(name)
        && name.Length <= 63
        && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')
        && !name.StartsWith('-')
        && !name.EndsWith('-');
}

/// <summary>
/// Maps a request's host to its site's name. Only a hostname this host is configured to serve (<c>Site:Hostnames</c>)
/// names a site; any other host, such as the app's own platform address, gets the settings for every site, so a forged
/// Host header can never select a site's settings. Built once at startup; a hostname that is not a lower-case DNS name,
/// or two hostnames with the same first label, stop the site.
/// </summary>
public sealed class SiteNames
{
    private readonly Dictionary<string, string> _byHostname;

    public SiteNames(IEnumerable<string> hostnames)
    {
        ArgumentNullException.ThrowIfNull(hostnames);

        _byHostname = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var raw in hostnames)
        {
            var hostname = raw?.Trim() ?? string.Empty;
            if (!SiteHost.IsValid(hostname))
            {
                errors.Add($"'{raw}' is not a hostname as browsers send it (lower-case ASCII with a dot, punycode, no port).");
                continue;
            }

            if (_byHostname.ContainsKey(hostname))
            {
                errors.Add($"'{hostname}' is listed twice.");
                continue;
            }

            var name = hostname[..hostname.IndexOf('.', StringComparison.Ordinal)];
            if (_byHostname.ContainsValue(name))
            {
                errors.Add($"'{hostname}' has the same first label as another hostname; each site's hostname needs its own (ADR 0026).");
                continue;
            }

            _byHostname[hostname] = name;
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"Site:Hostnames is invalid:\n{string.Join('\n', errors)}");
        }
    }

    /// <summary>No configured hostnames: every request gets the settings for every site.</summary>
    public static SiteNames None { get; } = new([]);

    /// <summary>The configured hostnames and the site each names.</summary>
    public IReadOnlyDictionary<string, string> Hostnames => _byHostname;

    /// <summary>
    /// Stops the site when a setting is keyed by a site that no configured hostname names, such as a file left behind
    /// after a subdomain was renamed, which would otherwise silently fall back to the shared settings (ES-021). With no
    /// hostnames configured, as in a local run of a host that has none, there is nothing to check against.
    /// </summary>
    public void RequireKnown(IEnumerable<string> keyed, string setting)
    {
        ArgumentNullException.ThrowIfNull(keyed);
        if (_byHostname.Count == 0)
        {
            return;
        }

        var unknown = keyed.Where(site => !_byHostname.ContainsValue(site.ToLowerInvariant())).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"{setting} names site(s) {string.Join(", ", unknown.Select(site => $"'{site}'"))}, but no hostname in Site:Hostnames has that first label (ADR 0026).");
        }
    }

    /// <summary>The site a request host names, or null for a host this site is not configured to serve.</summary>
    public string? For(string? host) => host is not null && _byHostname.TryGetValue(host, out var name) ? name : null;
}
