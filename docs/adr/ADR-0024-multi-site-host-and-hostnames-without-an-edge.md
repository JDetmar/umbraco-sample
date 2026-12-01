# 0024. A multi-site host, and hostnames in dev without an edge (amends 0020)

- Status: Accepted by the owner on 2026-11-30 (project thread, "ADR 24 is accepted as well as Risk 5")
- Date: 2026-11-30
- Decider: owner
- Clauses: ES-006, ES-013, ES-015, ES-018, ES-019, ES-023, ES-024, ES-026, ES-035, ES-038, ES-047, ES-049, ES-052, ES-054; framework ARC-01, ARC-05, ENV-01, TST-08, TST-10

## Context

ADR 0020 shaped this repository as a monorepo for two kinds of host: a standalone site (`UmbracoSample.Web`, which exists) and a shared multi-site instance, to be added when a trigger fires. The owner has asked for a secondary site to prove the reuse model, which is the trigger "a site is planned that would otherwise copy this repository".

Much of the runtime is already scoped to a site root: site chrome, search, and the article, people, office and offering listings all filter by `page.Root()`, and a per-site theme is planned (a second theme selected per root, to be added by the component library work before this host is built). What is missing:

- **A second host.** The shared views live in the Web project, and the schema lives in its uSync folder, so a second host could only copy them.
- **Hostnames.** Umbraco picks a site root by matching the request's host against each root's domains. No root has a domain today, and `AllowedHosts` is not set (DEV-022).
- **A fixed domain in dev.** Dev is reachable only on its Container Apps address, and the owner wants only dev, with no Front Door there.
- **Delivery for two hosts.** CI, the image, Pulumi and CD each assume one host.

## Alternatives considered

**Where the secondary site lives**

1. **A second root in `UmbracoSample.Web`.** This is the least work, and it exercises hostname routing. But it turns the standalone site into a shared instance, which ADR 0020 rejected (alternative 4), and it proves nothing about a second host reusing the shared libraries.
2. **A second standalone host.** This proves library reuse, but it repeats the shape that already exists, and it needs no hostname routing, because each app has its own address.
3. **A multi-site host with two small sites (chosen; owner, 2026-11-30).** This proves both shapes of ADR 0020 from one set of shared libraries, and it forces the seams ADR 0020 deferred to this point.

**How dev routes hostnames**

1. **Azure Front Door.** It routes by host, but routing is not what it is needed for. Its value is the WAF, HSTS and caching that prod needs (DEV-010). Front Door Standard costs about $35 a month before traffic, more than the rest of dev combined.
2. **Container Apps custom domains with managed certificates (chosen).** An app can bind several hostnames. Container Apps issues and renews a certificate for each at no charge, and forwards the original Host header to the container.
3. **No domain: a path on the app's address.** Umbraco accepts a domain with a path, so the second site could sit at `<app address>/site-b/`. This avoids DNS, but it does not exercise the host-keyed seams (the content security policy and the redirect map per host), and its URLs do not look like a real site's.
4. **Other domainless options.** Revision labels give an app extra addresses, but they need several active revisions, which ADR 0015 rules out. Two apps on one database need Umbraco load balancing (DEV-015). Wildcard DNS services that resolve to an IP cannot pass Container Apps' ownership check.

**Who manages the DNS records**

1. **An Azure DNS zone managed by Pulumi.** This is fully automated. But the domain available for dev is hosted outside Azure, so a child zone would still need delegation records added by hand at the parent, and a zone in another subscription would be outside the deploy identity's reach.
2. **The Pulumi Cloudflare provider, with a token limited to one zone.** This automates the records where the owner's domain is hosted, but it is a new dependency (ES-015) and a new credential to hold (ES-024).
3. **Records added by hand in the owner's Cloudflare zone (chosen; owner, 2026-11-30).** There is no new dependency or credential. The cost is a manual step per hostname: two records, added once, that stay valid unless the Container Apps environment is recreated. This is the owner's choice, despite the repository's preference for automating setup.

## Decision

**A multi-site host.** A new project, `src/UmbracoSample.MultiSite`, runs two small fictional sites as two root nodes, of about five pages each. The two sites use different themes, once a second theme exists. It references the same shared libraries as `UmbracoSample.Web`, and neither host references the other; an architecture test enforces both rules (ES-018). `UmbracoSample.Web` stays a standalone single-site host.

**Names that say which shape each host is (owner, 2026-11-30).** `UmbracoSample.Web` is renamed `UmbracoSample.Flagship` in its own pull request, before the views move, so that each host's folder says which shape it demonstrates. The rename is mechanical (projects, solution, AppHost, Dockerfile, CI, tests and docs). It changes no Azure resource name, because those come from `siteSlug` (ADR 0020).

**Shared views.** The component and chrome views, and the theme bundles they link, move into a Razor class library. A host overrides a view by placing one at the same path, and a policy test lists every override, as ADR 0020 set out. The move must leave the flagship's visual baselines unchanged; any change in those images shows that the move altered the rendered page.

**Shared schema.** The document and data types both hosts use live in one schema folder that both hosts import, and each host keeps only its own extra types. The import mechanism, uSync's multi-folder import or a build-time copy, is settled by a short spike before that work starts. Whichever is used, a test fails if the two hosts' copies of a shared type differ.

**Hostnames from configuration.** Each host reads a map of site root to hostnames from configuration. At startup it binds those hostnames to the roots as Umbraco domains, and that step is idempotent. It also sets `AllowedHosts` to those hostnames plus the app's own Container Apps address. No hostname is set by hand in the back office, and none is committed:
- under `make run`, the hosts use `*.localhost` names, which resolve to loopback;
- in dev, the hostnames come from the stack's Pulumi config, set as a secret so that they stay out of committed files. They are not credentials: once the sites are live they are public, so they may appear in CI logs, such as the deploy's DNS check.

**Tests do not depend on DNS.** Integration tests send the Host header directly. They check that each hostname serves its own root, that search and listings never cross sites, that each host gets its own content security policy and redirect map, and that an unknown host is refused. End-to-end, axe and visual tests run against both hosts locally and in CI.

**Infrastructure.** The same Pulumi project gains a second stack, `sites-dev`, with `siteSlug: sites`. The slug already gives it its own resource group, network, Container Apps environment, database, vault, storage, telemetry and budget (ADR 0020), so it shares no blast radius with the flagship. Each stack gains a validated `hostnames` setting. For each hostname, the stack:
- declares a managed certificate, and binds the hostname on the site's ingress;
- adds the hostname to the site's `AllowedHosts`;
- outputs the two DNS records the owner adds by hand: a CNAME to the app's address, and an `asuid` TXT record holding the environment's verification ID.

**Order of binding.** Container Apps issues a managed certificate only for a hostname already on the app, and binds a hostname to a certificate only after that certificate exists. It also checks the `asuid` record when the hostname is first added. So for each hostname:
1. The owner adds the CNAME and the `asuid.<label>` TXT record.
2. A check in the deploy resolves both records, and stops with a message naming any that is missing.
3. Pulumi adds the hostname to the app with binding disabled.
4. Pulumi creates the managed certificate.
5. Pulumi binds the hostname to the certificate (SNI).

Steps 3 to 5 need two passes, or a resource that changes the binding after the certificate. The infrastructure change proves this order on dev before anything depends on it, and its mock tests cover it.

**Health probes and `AllowedHosts`.** The platform's probes call the container without a public hostname, and host filtering would refuse them, so the revision would never become ready. The probes therefore send the app's own Container Apps address as their `Host` header (Container Apps probes accept headers). A mock test checks the header, and an integration test checks that a probe-style request with that host is served while an unknown host is refused.

**Setup is scripted, not written up as a runbook.**
- `make infra-stack-init STACK=sites-dev` creates the stack. It copies the shared encrypted settings from `dev`, and generates the admin password and imaging key as config secrets.
- `make infra-dns-records STACK=<stack>` prints the records to add.
- CI's existing OIDC trust and deploy identity already reach a second stack in the same subscription and GitHub environment, so no new Azure or Pulumi trust needs to be set up.

**What the owner must do before CD deploys the new stack.** The delegation envelope in `CLAUDE.md` and ADR 0013 name only the existing dev stack. CD deploys `sites-dev` only after:
- the owner amends the envelope and ADR 0013 to name it (an agent does not edit the envelope);
- the owner re-checks R4 in threat model 0002, because the deploy identity's subscription-wide rights now reach a second stack;
- the owner gives the go for the first `up`, which creates a new set of Azure resources. The owner runs it, or lets CD run it.

**Cloudflare's proxy stays off for these records (DNS only).** A managed certificate is issued and renewed only while the hostname resolves to the app. Cloudflare's proxy would also be a shared cache in front of the sites, which ADR 0020 requires to key on the host. An edge in front of dev is a separate decision.

**Delivery.**
- A script maps changed paths to the hosts they affect. A change to a shared library, `frontend/`, `infra/` or CI affects every host; a change to a host's folder affects only that host.
- The image, end-to-end and accessibility jobs run per affected host, and one gate job summarises them. That gate is the check to require if required checks are enabled.
- CD deploys each affected stack after its image passes, then runs that host's smoke test. The daily dev check covers both stacks.
- The restore test (ADR 0019) stays on the flagship for now. That will be recorded in the ledger as a gap when the second stack is added.

**Before the multi-site host carries real traffic.** ADR 0020's conditions still apply: more than one replica (DEV-015), back-office permissions per root, and governance findings grouped by site. In dev, with synthetic content, the host runs as a single replica like the flagship.

## Security

Threat model 0002 is updated by this record (T12 and R5).
- **Host header.** It now selects the site, as well as the policy and redirect map. `AllowedHosts` refuses any host that is not bound, which closes DEV-022 for every host with a hostname.
- **Records outside Pulumi.** DNS records that nobody manages can outlive what they point to. A CNAME left behind after a stack is destroyed could let someone else claim the name. Container Apps requires the `asuid` record to match the claiming environment's verification ID. If that ID is scoped to the subscription, as App Service's is (to be checked on dev), this protects only against other subscriptions: a leftover record could still be claimed by another app in this subscription, such as one the deploy identity creates. Removing a hostname's records is part of retiring it, and the daily dev check reports a configured hostname that does not serve its site.
- **Hostnames.** They stay out of committed files. They still become public once the sites are live, through certificate transparency logs and DNS.

## Consequences

- Both hosting shapes from ADR 0020 exist and share one set of libraries. A shared change is reviewed and tested against both hosts in one pull request.
- Views and schema gain a shared home. Overriding either one per host becomes a deliberate act that a test lists.
- **Cost.** Dev costs about $3 to $8 a month more: the second stack is mostly idle, and certificates and custom domains are free. The new stack has its own budget alert (ES-047).
- **CI.** A shared change runs two image and end-to-end legs in parallel, at about today's elapsed time. A change to one host runs only that host's legs.
- **Manual DNS steps.** Each new hostname needs two records added by hand, and recreating a Container Apps environment changes the CNAME target (and the verification ID too, if that is scoped to the environment). If hostnames start to churn, move the records into Pulumi (alternative 2, which needs the owner's approval of the new dependency).
- **Schema coupling.** The flagship now imports the shared document and data types, so a shared schema change reaches it. It reaches the flagship only through the flagship's own release gate, as ADR 0020 requires for shared code.
- **ADR 0020 is amended in two places.** `AllowedHosts` is set with the custom domains in dev, without waiting for the edge. And the standalone host no longer holds all of its schema itself. The change that moves views and schema also updates `CLAUDE.md`'s layout table and its rules about views, which still say views stay in the host.
- **Flagship hostname.** The flagship can take a hostname the same way, which closes DEV-022 for it.
- Revisit this record when the edge is built (DEV-010), when an environment beyond dev is planned, or when the multi-site host needs a schema of its own (ADR 0020: that site then gets a standalone host).

## Revisited 2026-12-01 (shared views)

The shared views have moved into `src/UmbracoSample.Views`. Three details differ from the decision above or add to it:

- **The theme bundles move later.** `wwwroot/dist` (the theme stylesheets and `site.js`) stays in the flagship host until the multi-site host is added. Only then do two hosts need the same bundles, and moving them changes their URLs, which touches the smoke tests, e2e and Lighthouse.
- **The form view stays in each host.** `Components/Form` posts to the host's own lead form controller, and a shared library may not reference a host. The shared page view renders it by name, so every host must provide `Views/Partials/Components/Form.cshtml`, and a policy test checks that it does.
- **The override list is capped at five per host.** This guards against a host forking by copying shared views, which is how sites drifted apart in a production instance running 14 sites. Raising the cap is a reviewed change, with the reason given in the pull request. The policy test counts a host view as an override wherever Umbraco or MVC would find it first by partial name (`Views/`, `Views/Shared/`, `Views/Partials/` and controller folders), and it ignores case.

## Revisited 2026-12-01 (hostnames in the infrastructure)

The infrastructure side is built in `infra/UmbracoSample.Infra`, ahead of the multi-site host. It follows the decision above, with these details:

- **One deploy, not two passes.** A program cannot read its last deployment, so on every preview and deploy it asks Azure whether each hostname's managed certificate is issued (`scripts/certificate-state.sh`; an error other than "not found" stops the run, so an outage never unbinds a hostname). Before issue, the app declares the hostname with binding disabled; after it, the app declares the SNI binding itself. Only a certificate issued for the configured hostname counts, so one left from an earlier hostname with the same label is replaced, not bound. On a hostname's first deploy, a command waits up to eight minutes for the new certificate and binds it (`scripts/bind-hostname.sh`; the binds run one at a time), so HTTPS usually works without waiting for the next deploy, which declares what it set.
- **The DNS check** (`scripts/check-dns-records.sh`) asks a public resolver, runs before the app changes, and runs again whenever a hostname, the app's address or the verification ID changes.
- **Configuration.** `hostnames` is one comma-separated config secret per stack: at most five subdomains, each with its own first label. The label names the hostname's certificate and its bind command, so the domain stays out of resource names and the deploy's summary of operations. A deploy that stops on missing records names them in full, as this record allows. The app gets `AllowedHosts` (the hostnames and its own address) and `Site__Hostnames__<n>`, and its probes send its own address as `Host`. Without hostnames nothing changes.
- **`make infra-stack-init`** gives a new dev stack a $10 budget, no MAP stub and no theme; the owner can change any of these before its first `up`.
- **Dev only.** A stack outside dev refuses `hostnames`, as R5 is accepted for dev only.
- **Still to prove on dev**, tracked under DEV-022: the binding order, the probe header with the host filter, and the scope of the verification ID (T12).

## Revisited 2026-12-01 (shared host plumbing)

Before the multi-site host is added, the flagship's code and views that are not about its own site move into shared libraries, so the second host reuses them instead of copying them:

- **`src/UmbracoSample.Hosting`** (new) holds the health checks, media and key storage, the redirect middleware, forwarded headers, compression and the site file endpoints. Each host still passes its own values, such as its allowlist and its redirect maps.
- **`src/UmbracoSample.Components`** also takes the theme resolver and the page structured data, which the shared views use, so the views library does not depend on the hosting packages.
- **`src/UmbracoSample.Views`** now also holds the page templates (one per shared uSync template), the layout, the view start that applies the layout, and the theme bundles. A template's markup is edited there, in code, not in the back office: a template saved in the back office would be written into the host's `Views` folder, where the override policy test reports it. The bundles are static web assets served at the site root (`/dist/...`), so their URLs, the content security policy, the smoke test and the end-to-end tests do not change. `make frontend` writes them to `src/UmbracoSample.Views/wwwroot/dist`.
- The override policy now counts a host's copy of a page template or of the layout as an override, as it already did for partials.
- The lead form (its controller, options and view) stays in the flagship: it posts to that host's controller, and only that host offers a form so far.
- **uSync must be told the templates' views are compiled.** uSync creates a template only when its view is a file in the host's `Views` folder. With the views in the class library, every template was skipped ("the local file is missing") and every page answered 404. Each host therefore sets the template handler's `UsingRazorViews` setting, and a policy test checks it.

## Revisited 2026-12-01 (delivery for the multi-site host)

The delivery work for the multi-site host differs from the decision above in three details:

- **One package, two tag prefixes.** The host's image is published to the same GHCR package as the flagship's, as `multisite-sha-<revision>` and `multisite-main`, rather than to a new package, so both share the package's visibility and pull rights. Each is still deployed by its own digest.
- **Both hosts' legs always run.** The image and e2e jobs run for both hosts on every change; the script that maps changed paths to hosts is not written yet. CI's elapsed time is about the same, because the legs run in parallel.
- **CD joins sites-dev on a variable.** The deploy and the daily dev check are a matrix over the dev stacks, and `sites-dev` is in it only once the owner sets the repository variable `CD_SITES_DEV_ENABLED=true`, after giving the go for its first `up`. Until then nothing deploys the new stack.
