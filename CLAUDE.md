# Repository instructions

These instructions apply to every contributor, human or agent (ES-053). `AGENTS.md` points here.

## What this repository is

A public, purely technical reference implementation of a component-based CMS site on Umbraco 17 LTS and .NET 10. It demonstrates the requirements in `docs/engineering-rigor-framework.md` and the owner's engineering standard (v6.2, clauses ES-001 to ES-061).

Keep it technical. Do not add organisation names, business background, vendor-selection material or anything not needed to understand the code.

## Commands

Use the Makefile targets; CI runs the same ones (ES-052).

| Task | Command |
|---|---|
| First-time setup | `make bootstrap` |
| Build the stylesheet from design tokens | `make frontend` |
| Build | `make build` |
| Fast tests (runs every project and the Node tests, then lists those that failed) | `make test` |
| Fast validation before handoff (runs every step, skipping only those that need a failed one, then lists each as passed, failed or not run; non-zero if any did not pass) | `make validate` |
| Integration tests (starts the Aspire stack; needs Docker; reports the sites' coverage under these tests, views included; on a platform where the profiler does not attach to the sites it measures nothing and says so, which fails the job in CI and only warns elsewhere) | `make test-integration` |
| End-to-end, accessibility (axe) and visual tests against a running site (`make run` first; needs Docker or Podman, `CONTAINER_RUNTIME=podman`; it waits for a stack that is still starting, then for `/health/index`, so a warm site starts at once; afterwards it reports the site module's coverage with Node on the host, from the source map `make frontend` writes; it tests the stack this checkout runs, found through the Aspire CLI, and prints it first) | `make e2e` |
| Re-approve visual baselines and type records after an intended visual change (against this checkout's stack, as `make e2e`) | `make e2e-update-snapshots` |
| Lighthouse performance budgets against a running site (same image and stack as `make e2e`) | `make lighthouse` |
| Check every pinned NuGet version against vendors' GitHub repository advisories, which `make vuln` cannot see (needs network; runs in CI and daily on `main` with `make vuln` and `make frontend-audit`, `.github/workflows/advisories.yml`) | `make vendor-advisories` |
| Mutation testing of the domain and the component mapping (Stryker.NET; weekly in CI; `make mutation-domain` or `make mutation-components` runs one) | `make mutation` |
| Build a host's container image (`HOST=multisite` for the multi-site host) | `make image` |
| Upgrade check: start the image main last published before this change on a new database, then a local image on the same one, and require its import to leave the schema matching (needs Docker or Podman, and network; CI runs it on every pull request; after `make image`; `IMAGE=` tests another image and `FROM=` starts from another) | `make upgrade-check` |
| Smoke-test a running site (`scripts/smoke-sites.sh <port>` adds the multi-site host's per-site checks; `make smoke` without `URL` runs both against the stack this checkout runs) | `make smoke URL=<base url>` |
| Run locally (Aspire: both hosts and SQL Server; the multi-site host answers on `site-a.localhost` and `site-b.localhost`, and the flagship also on `plain.localhost`, `heather.localhost` and `harbour.localhost` in those themes, docs/themes.md; `ISOLATED=1` runs it beside another checkout's stack, see below) | `make run` |
| Edit the shared schema (saves go to `src/UmbracoSample.Schema`; no seed content; takes `ISOLATED=1` like `make run`) | `make schema` |
| Apply formatting | `make format` |
| Infrastructure build and Pulumi mock tests (no cloud account) | `make infra-test` |
| Preview a stack (owner sign-in to Pulumi Cloud and Azure; never `up`) | `make infra-preview STACK=dev` |
| Print the DNS records to add by hand for a stack's custom hostnames (ADR 0024) | `make infra-dns-records STACK=dev` |
| Create another dev stack for a second host (owner sign-in to Pulumi Cloud; never `up`) | `make infra-stack-init STACK=sites-dev` |
| Regenerate the Spec Kit files from the locked CLI after a version change in `tools/spec-kit/pyproject.toml` (needs `uv`; `make spec-kit-lock` re-resolves the lock first, and `make spec-kit-audit`, which this runs, fails on a known advisory; ADR 0029) | `make spec-kit-refresh` |

Prerequisites: GNU Make, the exact .NET SDK in `global.json` (`make bootstrap` restores the pinned local tools, including the Aspire CLI that the AppHost build needs), Node.js 26 LTS (for `make frontend`; any 26.x works locally, CI uses the exact version in `.nvmrc`), Docker or Podman, and gitleaks 8.30.1 (for `make secrets` and `make validate`). The three `spec-kit-*` targets alone also need `uv`; nothing else does.
The infra targets other than `make infra-test` (`make infra-preview`, `make infra-dns-records` and `make infra-stack-init`) also need the Pulumi CLI 3.275.0, the version every Pulumi job in CI pins with `pulumi-version`: `curl -fsSL https://get.pulumi.com | sh -s -- --version 3.275.0` (a policy test keeps the two in step); `make infra-preview` also needs the Azure CLI, signed in with `az login`.

`make run` needs one local secret, the admin password for the unattended install:

```sh
dotnet user-secrets --project src/UmbracoSample.AppHost set "Parameters:umbraco-admin-password" "<a strong local password>"
```

The local back-office sign-in, on both hosts, is `admin@example.com` with that password.
The Aspire dashboard links each host's back office, labelled with that email, next to the host's site links.

Under `make run` and `make schema` the admin password comes only from that secret, for every stack and every checkout; never pass it to them on the command line or in the environment, which would override it and lock the owner out of that back office.
CI and the integration tests are the exception: each passes a throwaway password of its own.

Several checkouts, such as git worktrees, can each run their own stack at once.
Start every stack after the first with `ISOLATED=1` (ADR 0032):

```sh
make run ISOLATED=1
make e2e
```

`ISOLATED=1` runs the stack in the Aspire CLI's isolated mode (`aspire run --isolated`): every port, the sites' and the dashboard's, is random and changes on each start, and the AppHost reads a copy of its user secrets, so the admin password is still the one you set.
The CLI prints the dashboard's URL, and the dashboard lists the sites' URLs, `*.localhost` hostnames included.
`make schema` takes the same argument.
Without it, the stack takes fixed ports: the sites on 43835 and 43836, and the dashboard on 17059; a second stack started that way fails on those ports.
`make e2e`, `make e2e-update-snapshots`, `make lighthouse` and `make smoke` find the stack this checkout runs, whichever way it started, by asking the Aspire CLI about this checkout's AppHost (`scripts/local-stack.mjs`); they fail at once when this checkout runs none, so wait until `make run` has printed the dashboard's URL.
From then on they wait up to five minutes for the sites to start, and fail at once when a site, or something it waits for, has stopped.
They test another stack only when told to: `make smoke URL=<base url>`, or `E2E_BASE_URL` and `E2E_MULTISITE_PORT` together for the e2e and Lighthouse targets, and each run prints the stack it tests first.
One checkout runs one stack: a second `make run` in the same checkout stops the first, isolated or not.
Browsers keep cookies per hostname, not per port, so signing in to two stacks' back offices in one browser profile signs one of them out; use a private window or another profile for the second.

Agents MUST run `make validate` before handing off a change, or record why it could not complete (ES-053).

## Layout

| Path | Contents |
|---|---|
| `src/UmbracoSample.Flagship` | The Umbraco site |
| `src/UmbracoSample.MultiSite` | The multi-site host: site-a and site-b in one instance, each bound to its own hostnames, editors, policy, redirects and theme (ADR 0024, `docs/multi-site.md`); its seed content is generated by `scripts/multisite-content.mjs` from one module per site in `scripts/sites/` |
| `src/UmbracoSample.AppHost` | Aspire orchestration for local development and integration tests |
| `src/UmbracoSample.ServiceDefaults` | Telemetry, health checks and resilience shared by services |
| `src/UmbracoSample.Domain` | Pure domain logic with no framework or package references (ADR 0009), such as the redirect map parser |
| `src/UmbracoSample.Flagship/SeedMedia` | Seed images drawn by `scripts/seed-images.mjs` and videos made by `scripts/seed-video.mjs`, written into the media store where content is imported (`docs/seed-media.md`) |
| `src/UmbracoSample.Flagship/redirects.csv` | The redirect map: `source,target,kind`, parsed at startup (ADR 0009); a `redirects.<site>.csv` replaces it for that site, named by the first label of its hostname (ADR 0020, ADR 0026) |
| `src/UmbracoSample.Security` | Shared: security headers and the content security policy built per site from an allowlist (ADR 0008, ADR 0020, ADR 0026), and the client identity that every per-client rate limit counts (`ClientIdentity`, `Leads:Edge`) |
| `src/UmbracoSample.Components` | Shared: component and site chrome view models and their mapping from blocks and the `siteSettings` node, the theme a site wears and the page structured data |
| `src/UmbracoSample.Hosting` | Shared: site plumbing that is not about content: health checks, media and key storage, the check on uploaded video (ADR 0039), the redirect middleware, forwarded headers, compression, and the URL provider for a host that binds its sites' hostnames as domains (ADR 0024, `docs/multi-site.md`). Each host passes its own allowlist and redirect maps |
| `src/UmbracoSample.Views` | Shared: the page templates, the layout, the component, site chrome and block partial views, and the theme bundles the layout links (Razor class library, ADR 0024). A host overrides one by placing a view at the same path under its own `Views` folder and listing it in its `view-overrides.txt` (at most five; a policy test checks the list). The form view stays in the host, because it posts to the host's controller |
| `src/UmbracoSample.Governance` | Shared: content governance (ADR 0018): the published-tree reader, the owner directory, the health check's summary per site, the warning on publishing a page with no owner, the list of pages at `/umbraco/governance/pages.csv` for any back-office user with Content while signed in (ADR 0033, ADR 0034), and the `Governance:StartDate` setting |
| `src/UmbracoSample.Leads` | Shared: the client that sends a parsed lead to the marketing automation platform (threat model 0001, `docs/map-api.md`) |
| `src/UmbracoSample.Flagship/Security` | This site's third-party allowlist (ADR 0008) |
| `src/UmbracoSample.Schema/uSync/Root` | Shared: the schema as code (document, element, media and data types, templates, languages), imported first by every host and checked for drift (ADR 0025). Edited only through `make schema` |
| `src/UmbracoSample.Flagship/uSync/v17` | This site's synthetic seed content and media as uSync files, and any types only this site uses, imported after the shared schema; never a file for a shared item (a policy test checks it). The sample site's content is generated by `scripts/sample-content.mjs` (`docs/sample-site.md`) |
| `tests/UmbracoSample.Repository.Tests` | Fast policy tests over the repository itself |
| `tests/UmbracoSample.Domain.Tests` | Property, example and corpus tests for the domain, and the architecture rule that keeps it framework-free |
| `tests/UmbracoSample.Leads.Tests` | Contract tests for the MAP client against a WireMock.Net stub |
| `tests/UmbracoSample.MapStub` | In-memory MAP stand-in that the AppHost runs for `make run` and the integration tests; shipped in the site image and deployed to dev only, as an internal app (ADR 0022) |
| `tests/UmbracoSample.Flagship.Tests` | Fast unit and component contract tests |
| `tests/UmbracoSample.Integration.Tests` | Tests against the real stack through Aspire (`Category=Integration`) |
| `frontend/` | Design tokens (`tokens/`), stylesheet sources and the build (ADR 0007); output goes to `src/UmbracoSample.Views/wwwroot/dist` (served at `/dist/`), never committed |
| `e2e/` | Playwright journeys, axe scans and visual baselines; run by `scripts/e2e.sh` inside the image pinned in `e2e/Dockerfile` |
| `infra/` | Pulumi (C#) project and its mock tests (ADR 0010); owner setup in `docs/infra-setup.md` |
| `scripts/` | Operational scripts, such as the post-deployment smoke test |
| `specs/` | One folder per feature above the spec threshold: `spec.md`, `plan.md`, `tasks.md` (ADR 0029). A record of a change, not edited after the merge |
| `.specify/` | Spec Kit: the constitution (`memory/constitution.md`), our three template overrides (`templates/overrides/`), and generated scripts and templates that are never edited by hand |
| `.claude/skills/speckit-*` | The generated Spec Kit commands (`/speckit-specify`, `/speckit-plan` and the rest); never edited by hand |
| `tools/spec-kit/` | The Spec Kit CLI version that generates those files, locked with hashes in `uv.lock` |
| `.factory/` | The issue-driven factory's contract for this repository (ADR 0035): `setup.sh` (`make restore`, and the sandbox's own Docker, ADR 0040), `test.sh` (`make validate`, its proof of done) and `wiki/`, the notes its runs write; `run/` is scratch and ignored |
| `CONTRIBUTING.md` | Where to start for each kind of contributor: editors, component developers and platform contributors |
| `docs/content-flow.md` | How uSync moves the schema and content between your machine, CI, dev and production, and which workflow each kind of change uses |
| `docs/editors.md` | The editor's guide: how pages are built and what the site does with what editors enter |
| `docs/components/` | One page per component: fields, rules, fixtures and tests |
| `docs/architecture.md` | Architecture diagrams (Mermaid) of the deployed site and the delivery path; updated with any `infra/` change that alters them |
| `docs/adr/` | Architecture decision records (ES-019) |
| `docs/engineering-conformance.yml` | Conformance ledger: evidence and open deviations (ES-038) |
| `docs/dependencies.md` | Dependency register with ES-015 justifications |

## Rules that are easy to miss

- Shared libraries (`Domain`, `Components`, `Views`, `Hosting`, `Security`, `Governance`, `ServiceDefaults`) and the shared schema (`Schema`) hold no content and no site-specific values; those belong to the host (ADR 0020). Add an option or extension point only when a real site needs it.
- Every new dependency needs an entry in `docs/dependencies.md` and owner approval before it is merged (ES-015).
- Visual values come from design tokens in `frontend/tokens`; stylesheets never use raw colours, and every colour pair the components use is contrast-tested.
- npm dependencies (in `frontend/` and `e2e/`) are exact versions with a committed lock file and no install scripts.
- Visual baselines and type records change only on purpose: run `make e2e-update-snapshots`, look at every changed image and record, and say why in the pull request. Baselines assume the seeded content: if you have edited content in your local back office, recreate the local database before running `make e2e`.
- `@playwright/test` and the image in `e2e/Dockerfile` are updated together; a policy test fails while their versions differ.
- No third-party script, style, font, image host or frame without an entry in `Security/ThirdPartyAllowlist.cs` (ADR 0008); the content security policy is built from it, and integration tests fail on anything else. Site markup has no inline script, `<style>`, `style` attribute or `on*` handler.
- Redirects go in `redirects.csv`, always to the final page: the site refuses to start on a chain, loop, duplicate or unsafe target, and CI follows every rule. A `redirects.<site>.csv` replaces the map for that site only, where the site is the first label of a hostname in `Site:Hostnames`, such as `site-a` (ADR 0020, ADR 0026); a map for a site that no configured hostname names stops the site; the first one must also extend the integration test that follows the rules. Any input that ever breaks the parser is saved under `tests/UmbracoSample.Domain.Tests/Redirects/corpus/`; one that breaks the MP4 reader, under `tests/UmbracoSample.Domain.Tests/Media/corpus/`.
- `UmbracoSample.Domain` never references Umbraco, ASP.NET Core or any package; an architecture test enforces it (ES-018, ES-020).
- Package versions live only in `Directory.Packages.props`; lock files are committed and CI restores in locked mode (ES-013).
- A `PackageVersion` for a package no project references directly is a transitive pin, there only to lift it to a patched release; remove it once the packages that bring it in request that version (`scripts/test/transitive-pins.test.mjs` fails until you do). A new dependency whose vendor publishes GitHub repository advisories gets its repository added to `scripts/vendor-advisories.mjs` (ES-016).
- Third-party GitHub Actions are pinned to a full commit SHA with the tag in a comment, and every workflow declares least-privilege `permissions` (ES-017).
- No secrets in source, config or CI definitions (ES-024). Local secrets go in user secrets.
- Schema changes (document types, data types, templates) are made in the local backoffice under `make schema`, or without a browser through `scripts/backoffice.mjs` (docs/content-flow.md); uSync exports them on save into `src/UmbracoSample.Schema/uSync/Root`, and those files are committed (ADR 0025). Under `make run` the shared types are locked; a type made there is that host's own and is exported to its folder, which never overrides a shared item. Production never exports and only imports settings, and `/health/schema` reports drift.
- Umbraco writes a generated `Imaging:HMACSecretKey` into `appsettings.json` on a fresh install when none is configured; never commit it (a policy test fails if you do).
- Development and CI use synthetic content only; production data never enters them (ES-027).
- Significant decisions get an ADR in `docs/adr/` with context, alternatives, decision and consequences (ES-019). Supersede accepted ADRs rather than rewriting them. Numbers 0001 to 0899 belong to the reference implementation; a repository built on it numbers its own records from 0900 and indexes them under the last heading of `docs/adr/README.md`.
- A known gap is recorded in the ledger, never implied away (ES-038). Agents never approve their own exception or accepted risk.

## Spec-driven features (ADR 0029)

A feature above the threshold gets a spec before any code, written with the Spec Kit commands. The standard stays the bar and the framework stays the list of what a CMS site must have; a spec never waives either.

| Needs a spec | Does not |
|---|---|
| A new page type, component family, integration or site capability | A bug fix or a dependency update |
| A change to a trust boundary, or to what personal data is collected | One component that follows the existing pattern: its page in `docs/components/` is written first and serves as its spec |
| Work that needs a new ADR | Documentation, formatting and small infrastructure changes |
| Work expected to take more than one pull request | Closing a ledger gap whose fix is already described |

The flow, in order: `/speckit-specify`, `/speckit-clarify` (questions go to the owner), the owner's approval, `/speckit-plan`, `/speckit-tasks`, `/speckit-analyze`, then implementation.

- The owner approves the spec before implementation starts. An agent never approves a spec, its own or another's.
- The plan's gate is the standard's "plan a change" workflow. A rule that cannot be met goes to the ledger for the owner; a plan never justifies it (ES-038).
- Every pull request for the feature links the spec, and its review also checks the change against the spec's acceptance scenarios; the reviewer is given the spec with the diff.
- Each pull request updates the lasting documents it affects (component pages, ADRs, `docs/traceability.md`, the ledger). The one that completes the feature sets the spec to Implemented, and the spec is not edited after that.
- `.specify/memory/constitution.md` cites rules and never restates them. A rule is changed in its source: the standard, the framework, an ADR or this file. Never run `/speckit-constitution`: it rewrites that file from Spec Kit's default outline.
- Tailoring goes in `.specify/templates/overrides/` only. The generated files change only through `make spec-kit-refresh` after a lock change, and no Spec Kit extension or preset is added without an ADR; policy tests check all three.

## Agent delegation envelope (ES-040, ES-054)

Delegated by the owner on 2026-11-24. Authorization must be enforced by GitHub permissions and branch protection, not by this text; until branch protection is enabled that enforcement is missing, recorded as DEV-001 in the ledger.

Agents MAY, without asking:
- Create branches, push commits and open pull requests.
- Merge their own pull request into `main` when all of these hold:
  1. Every required CI check is green.
  2. A reviewer in a separate agent context, given only the diff, this file, the standard and, for a feature that has one, its spec, has reviewed the change, and every finding is fixed or answered in the PR (ES-028: the same agent context is never the sole author and reviewer).
  3. The PR body lists the ES clauses and framework IDs the change touches, with the evidence for each.
- Through the factory's `deps` workflow, merge a Dependabot pull request whose updates are all patch or minor (ADR 0038), when its branch holds only Dependabot's commits and the deps fix-up commit (lock files and the AppHost's Aspire version), every required CI check is green on its head, it changes nothing under `.github/workflows/`, and a review in a separate agent context, posted on the pull request, answers `VERDICT: safe` and lists the ES clauses with evidence. Majors are never merged this way.

Bounds on delegated work (ES-048, ES-054):
- Blast radius: this repository only, apart from the dev stacks that CD deploys from `main` (`dev` and `sites-dev`, ADR 0013 and ADR 0024). No other repository, cloud subscription, package registry or external service is changed.
- Every change is a pull request that can be reverted with one revert commit; force-pushes only on the agent's own unmerged branches.
- An unattended run stops after its stated time budget (8 hours for the first build-out run), and at any point where a step needs owner approval, failing CI cannot be fixed within three attempts, or a finding cannot be resolved without changing scope.

Agents MUST NOT, without the owner's explicit approval:
- Deploy to any Azure environment or run `pulumi up`. The one exception is CD: once the owner enables it, the `deploy-dev` job deploys a `main` revision to the dev stacks (`dev`, and `sites-dev` for the multi-site host, ADR 0024) after CI passes, if it is still the head of `main` (ADR 0013), so merging your own pull request can deploy dev. The first `up` of `sites-dev` still waits for the owner's go. Prod is never deployed by an agent or by CD.
- Change repository settings, branch protection, secrets or GitHub App permissions.
- Approve an exception, accepted risk or emergency in the ledger.
- Add a dependency that is not already approved in `docs/dependencies.md`.
- Rewrite published history on `main`.

Version-control history and PR records are the action receipts (ES-056). The owner can revoke this envelope at any time by editing this section.
