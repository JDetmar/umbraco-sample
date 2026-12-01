# 0026. Per-site settings keyed by site name (amends 0020)

- Status: Accepted by the owner on 2026-12-01 (amends ADR 0020's per-host redirect maps and allowlist entries, and the theme map in `docs/themes.md`). It changes how the client-set Host header selects security settings, so the owner decided (ES-040)
- Date: 2026-12-01
- Decider: owner
- Clauses: ES-019, ES-021, ES-023, ES-024, ES-026; framework ARC-01, TST-09, TST-10

## Context

ADR 0020 keyed three per-site settings by the full hostname:
- an allowlist entry may name the hosts it applies to, and the content security policy is built per host;
- `redirects.<host>.csv` replaces the redirect map for that host;
- `Site:Themes:Hosts` picks a theme per host.

ADR 0024 then kept every hostname out of committed files: in dev they come from a Pulumi config secret, and the app receives them as `Site__Hostnames__<n>`.
The two decisions conflict. A committed allowlist entry or redirect file named by hostname would commit the domain.
The same site also has a different hostname under `make run` (`site-a.localhost`) than in dev, so a hostname-keyed setting would need one copy per environment.

The infrastructure already gives each hostname a first label that is unique in its stack (ADR 0024, revisited 2026-12-01).
That label (`www`, `site-a`, `site-b`) is the same in every environment, and it names nothing outside this repository.

A second concern is the `Host` header.
Keyed by hostname, a forged header could only select a hostname that the app also serves.
Keyed by a label, a forged `site-a.attacker.example` would carry the same label as a real site.

## Alternatives considered

1. **Keep full hostnames, and set the per-site settings in deploy configuration.** The domain stays out of the repository, but the allowlist and redirect maps stop being reviewed code (ADR 0008, ADR 0009), and each environment repeats them.
2. **Key by the first label of whatever `Host` the request carries.** This is the simplest, but a forged header with a site's label would select that site's policy, redirects and theme.
3. **A site name set per hostname in configuration (`Site:Sites:<name>:Hostnames`).** This allows any name, but it adds a second map that must agree with the infrastructure's labels, and the infrastructure would need to emit it.
4. **Key by the first label of a configured hostname (chosen).**

## Decision

A site's name is the first label of its hostname.

- **Only configured hostnames name a site.** `Site:Hostnames` lists the hostnames the app serves: dev sets them from the stack's secret, and the multi-site host's AppHost resource will set its `*.localhost` names under `make run` (the next pull request). It is a list; a single value, such as a comma-separated string, stops the site. `SiteNames` maps each one to its first label at startup. A request whose `Host` is not on the list names no site and gets the settings for every site (the shared policy, the default redirect map and the default theme), so a forged header never selects a site's settings.
- **Startup checks the list.** A hostname that is not lower-case ASCII with a dot (`SiteHost`), a hostname listed twice, or two hostnames with the same first label, stop the site.
- **Startup checks the keys against the list.** While any hostname is configured, an allowlist entry, a redirect map or a theme keyed by a site that no hostname names stops the site, so a file left behind after a rename never silently stops applying. With no hostnames configured there is nothing to check against, and every request gets the shared settings.
- **Site names are DNS labels.** An allowlist entry's `Sites`, a `redirects.<site>.csv` file name and a `Site:Themes:Sites` key must each be a lower-case DNS label (`SiteName`); anything else stops the site. A full hostname there is refused, so an old-style setting fails loudly rather than never matching.
- **What is keyed by site name:**
  - an allowlist entry's scope (`ThirdPartyOrigin.Sites`), and so each site's content security policy;
  - `redirects.<site>.csv`, which still replaces the default map for that site only;
  - `Site:Themes:Sites:<site>`, which still falls back to `Site:Themes:Default`, then `plain`.
- **What stays as it was.** ADR 0020's other rules are unchanged: a null scope applies to every site, an empty one is refused, a site's redirect map replaces the default rather than adding to it, and every map is validated at startup.

## Security

This revises the Host header analysis in ADR 0020's "Security" section (ES-023); the rest of that section stands.
- **A spoofed host still changes only its own response.** Every site's policy and map are public, every redirect target is validated (ADR 0009), and the shared policy is the strictest. With no shared cache in front of dev (ADR 0024), a spoofed response is not served to anyone else. Keying by a configured hostname, not by any request's first label, keeps it that way: `site-a.attacker.example` selects nothing.
- **`Site:Hostnames` is now the list that must hold every name a site answers on**, where ADR 0020 asked for one wherever host rules applied. A name missing from it, such as the app's own platform address, gets the shared policy, the default redirect map and the default theme. For the policy that fails closed; for redirects and the theme it fails to the defaults.
- **A shared cache** in front of a site must still key on the host (ADR 0020, DEV-010).
- Threat model 0002, T12, is updated to match.

## Consequences

- Per-site allowlist entries, redirect maps and themes can be committed without naming the domain, and the same files apply under `make run`, in the integration tests and in dev.
- Two hostnames of one site with different first labels (such as `www.` and an apex alias) would be two sites. The infrastructure allows only subdomains with unique labels per stack, so this cannot happen in dev today. A site that needs aliases needs a change here first.
- A site's name is tied to its hostname's first label. Renaming the subdomain renames the site, and its committed files must be renamed with it. Until they are, the site does not start, because a key names a site that no hostname does.
- A host with no `Site:Hostnames`, such as the flagship before it has a hostname, serves every request with the shared settings, which is what it did before.
- The domain stays out of the repository, which ADR 0024 requires.
