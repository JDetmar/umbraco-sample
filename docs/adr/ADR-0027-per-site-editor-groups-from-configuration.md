# 0027. Per-site editor groups from configuration (implements 0024)

- Status: Proposed. The owner chose per-site editor groups from configuration with an isolation test (2026-12-01, project thread); this record sets out how, and it changes back-office authorization, so the owner accepts it (ES-040)
- Date: 2026-12-01
- Decider: owner
- Clauses: ES-006, ES-019, ES-021, ES-022, ES-023; framework GOV-02, ARC-03

## Context

The multi-site host serves several sites from one Umbraco instance (ADR 0024). Each site has its own content root and media folder.
Its editors must reach only their own site: a site's editor who could edit or publish another site's pages would turn one site's account compromise or mistake into every site's.
ADR 0024 listed "back-office permissions per root" as needed before real traffic. The owner chose that the groups come from configuration and are covered by an isolation test.

Umbraco's own mechanism is the user group's start nodes: a group with a content start node and a media start node sees and acts on only those subtrees, and the Management API refuses anything outside them (403).

## Alternatives considered

1. **Groups made by hand in the back office.** Nothing to build, but every environment drifts, and nothing shows a group widened by mistake.
2. **Groups in uSync.** uSync 17's free edition has no user group handler; uSync.Complete has one, but it is a new dependency (ES-015), and the groups would hold environment ids.
3. **Granular permissions per node on one shared Editors group.** This works in a single group, but it is easy to get wrong for a new site, and it cannot limit media.
4. **One group per site, created and reconciled at startup from `Site:Roots` (chosen).**

## Decision

- **One group per site**, alias `<site> editors` cleaned by Umbraco (for example `siteAEditors`), created at startup by `SiteBinding`.
- **Its access is Umbraco's built-in Editors group's**: the same sections and default permissions, with no granular permissions, so a site's editors can do on their site what any editor can, and nothing else.
- **Its start nodes are the site's root and media folder**, from the keys in `Site:Roots`.
- **Reconciled on every start.** Start nodes, sections, default and granular permissions and language access are reset to the above when they differ. Adding editors to a group stays a back-office task for administrators; only administrators can change groups.
- **Read back on `/health/sites`**, which reports any group that differs, without taking the site out of rotation.
- **Runs on the server that runs scheduled work** (every instance today, DEV-015), after the uSync import; if a create fails because another start made the group, it reads the group back and reconciles it. A failed binding keeps the replica out of readiness and is retried every 30 seconds.
- **Tested through the real back office.** In Development only, when the integration tests set `Site:TestEditors:ClientSecret` (generated per run), each site gets an API user in its group. The tests sign in with client credentials and show that each editor reads its own root and media folder and gets 403 for the other site's. The setting is refused outside Development.

## Future: membership from the organisation's identity provider

Who is in a site's group is a back-office record today. The intended next step is to take it from an OpenID Connect identity provider, such as Okta, so joining, leaving and reviewing access happen there. The decision above is shaped so that change is additive:

- **The provider decides who; this ADR decides what.** A group's start nodes, sections and permissions stay here, reconciled on every start. The provider only puts a user in or out of a site's group. Two sources of truth for permissions would undo each other on every start or sign-in.
- **The seam is Umbraco's own, not a new interface.** Umbraco's back-office external login (`BackOfficeExternalLoginProviderOptions` with auto-linking) already exposes the hooks a provider needs: one when a user is first linked and one on every sign-in. A provider is a registration in the host's startup, so `SiteBinding`, the groups and the isolation tests do not change. An interface of our own today would have one implementation that does nothing, against the rule that extension points wait for a real need (CLAUDE.md, ADR 0020).
- **One mapping, one place.** The provider's handler finds a site's group with `SiteBinding.GroupAlias`, the same function that names the group, so a claim can never name a group the binding does not manage. Which provider group means which site becomes a setting beside `Site:Roots`, added with the provider.
- **What the switch adds**: the provider registration and its mapping setting; the ASP.NET Core OpenID Connect handler (a new dependency, ES-015); the client id in configuration and its secret in Key Vault; on every sign-in, the user's site groups set to exactly the provider's, so leaving a group in the provider removes access at the next sign-in; local back-office passwords turned off once every editor signs in through the provider; and an integration test that signs in through a stub provider and shows the user lands in only their own site's group.
- **What does not change**: the groups, their reconciliation, `/health/sites` and the Management API isolation tests in this ADR.

## Consequences

- A site's editors cannot see or change another site's content or media. A user put in two groups can edit both sites; that is an administrator's deliberate act.
- Hand-made changes to a site's group do not survive a restart. A site that needs a different role (for example a publisher) needs a change here, not in the back office.
- The built-in Editors group defines what a site editor can do. Changing it changes every site's group on the next start.
- Users, unlike groups, are not managed as code. Who is in which group is a back-office record, and it is not exported, until it moves to the identity provider (above).
- Threat model 0002 gains T14 for back-office access across sites.
