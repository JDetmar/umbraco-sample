# Implementation Plan: Page owner and review cycle, inherited down the tree

**Feature Directory**: `specs/20261206-234234-page-owner-review-cycle` | **Date**: 2026-12-13 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/20261206-234234-page-owner-review-cycle/spec.md`, approved by the owner.

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Every page gets an effective content owner and review cycle from the nearest page or folder above it that sets them, a computed due date, and findings for no owner, overdue and due soon (ADR 0018).
The rules live in `UmbracoSample.Domain.Governance` as pure functions over a tree of nodes; the Governance library reads that tree from the published cache in one pass and feeds four outlets:

1. **The summary**, the existing Content governance health check, rewritten to count per site and name the ten sections and ten owners with the most findings (US3).
2. **The list**, a CSV at `/umbraco/governance/pages.csv` that a signed-in editor opens by address (US4).
3. **A warning on publish** when the page has no effective owner (FR-020).
4. **A daily scheduled check** that records per-site counts as metrics for operator monitoring, with no owner names (FR-021).

The schema change is additive: two fields on `contentGovernance`, a `folderGovernance` composition for `peopleFolder`, and the old Review date relabelled as no longer used.
Review date is removed later, in a contraction release of its own under ADR 0031 (FR-022).

Two spikes changed or confirmed premises ([research.md](research.md)):

- **R1, R2**: a browser cannot open a Management API address directly, even while signed in, because Umbraco 17 accepts its token cookie only alongside the back office's `Bearer [redacted]` header.
  The export therefore uses Umbraco's "exposed" back-office cookie, which a direct browser request does carry, and loads the user again on every request, because that cookie keeps working after the user is disabled.
  This changes the address ADR 0018 names, so ADR 0033, which amends ADR 0018, records it; the owner accepted it on 2026-12-13.
- **R3**: a published page under an unpublished parent does arise (unpublishing a parent leaves its children published but unreachable), and the published cache never returns it, so the walk leaves it out by construction.

## Technical Context

**Language, framework, storage, testing and target platform**: As in CLAUDE.md (commands, layout, rules) and the ADR index (docs/adr/README.md); read them before writing tasks

**New or changed dependencies**: None (research R16).
The Governance library adds a reference to `Umbraco.Cms.Web.Common`, already approved and pinned for the shared libraries (`docs/dependencies.md`, ADR 0020).

**Content model**: Shared schema only, under `make schema` ([data-model.md](data-model.md)):
`contentGovernance` gains `reviewCycle` and `lastReviewed`; `reviewDate` is relabelled; new composition `folderGovernance` (`contentOwner`, `reviewCycle`) on `peopleFolder`; new data types Review cycle (dropdown) and Last reviewed (date only).
Later, in its own release: `reviewDate` removed (ADR 0031 contraction).

**Stores and external systems**: The published content cache (read), Umbraco's user service (read, one batch per run), Umbraco's audit trail (one entry per export), Application Insights (metrics), the Log Analytics workspace (log lines, through standard output), and an Azure Monitor alert rule.

**Scale**: One walk of the published cache per summary, export or scheduled run, each node visited once (about 1,500 per site); owners loaded in one batch; the summary counts and names at most twenty items per site.
Proven by a scale test of 1,500 synthetic pages against SC-004's 10 seconds (research R15).

**Unknowns**: None open for the plan.
Implementation-time checks, each with its fallback, are in research: the 17.9.0 navigation calls for the walk (R4), the stored shape of the user picker value (R7), how the back office renders a health check's link (R13), end-to-end display of the publish warning (R10), and the alert rule's resource type in the pinned Pulumi provider (R11).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Re-checked after Phase 1 on 2026-12-13: the design adds the export's change of address and the cookie scheme (R1, R2), carried by ADR 0033 and threat model rows T18 and T19 in this pull request; no row lost its evidence.

### Clauses and Evidence (principle I)

| Clause | Obligation that applies | Evidence planned | Comes first? | Needs the owner? |
|---|---|---|---|---|
| ES-001 | Tests verify owned behaviour with a meaningful oracle, including boundary and error cases | Domain tests for each rule and boundary (day 30 and 31, today, future last-reviewed, unset start date, disabled owner); integration tests assert counts, rows and status codes, not log lines | No | No |
| ES-002 | Invariant-rich pure logic gets property tests; critical domain logic gets mutation testing | CsCheck properties: inheritance from the nearest setter, first due date inside the first cycle, spread (SC-002 on 1,500 seeded keys), same date on every run, overdue and due soon exclusive, CSV round-trip and formula guard; `make mutation-domain` at the Domain's existing break threshold | No | No |
| ES-003 | Flaky tests are not trusted signals | Fixed clock (a hand-written fake `TimeProvider`, as `tests/UmbracoSample.Leads.Tests/TestTime.cs`; no new package) and seeded keys; the scale test has a generous bound and runs weekly, outside the gate | No | No |
| ES-006 | Integration tests exercise the infrastructure they claim to verify | Export, publish warning, unpublished parent, disabled owner and scheduled check run against the real host on SQL Server through Aspire | No | No |
| ES-008 | TDD for complex logic; spike code meets the bar before shipping | Domain rules written test-first; the spike controller was never committed (research) | No | No |
| ES-014 | Expand/contract; destructive contraction in a later deployment | Step 1 adds fields and relabels `reviewDate`; Step 2 removes it as a declared contraction in a release of its own (FR-022, research R14), after the ADR 0031 checks exist; integration test for SC-008 | Yes: ADR 0018 amendment (two-step retirement) | Yes: approve the amendment |
| ES-018 | Layering rules are executable | Domain architecture test still holds; schema policy tests (compositions on page types and folders, no type with both); a policy test that no code outside schema and seed content names `reviewDate` | No | No |
| ES-019 | Significant decisions have an ADR | ADR 0018 amendment: FR-020, FR-021, FR-007/FR-022, folders; ADR 0033 (amends 0018): the export's address and authentication (research R2) | Yes: in this pull request | Yes: approve it |
| ES-020 | Domain logic is free of frameworks | All rules in `UmbracoSample.Domain.Governance`; the Governance library only reads and writes | No | No |
| ES-023 | Threat model before a change to authentication, authorization or sensitive data | Threat model 0002 gains T18 (the export) and T19 (the scheduled signal) | Yes: in this pull request | Yes: accept the update |
| ES-023 | Least privilege, default deny, explicit and auditable resource-level authorization | Export: cookie authentication with an age limit on the ticket (half the time-out, and after the last password change), then user state, Content section and start nodes loaded per request; 401 or 403 written by the endpoint, with no data and no redirect, otherwise; integration tests for each refusal, including a disabled user with a live cookie | No | No |
| ES-025 | Sensitive data minimized and kept out of logs and telemetry; no PII as a telemetry identifier | Names, never emails, in the summary and list (a name with `@` shown as "User *id*"); metrics tagged by site key and finding only; logs without user or owner; an integration test searches the exported signal and logs for `@`, user ids and page names | No | No |
| ES-026 | Encode outputs at trust boundaries; audit exports | CSV quoting and formula guard (contract); health check names HTML-encoded; one audit entry per export in Umbraco's audit trail; the export stops when the client goes away or after 30 seconds (execution limit) | No | Existing gap DEV-020 (below) |
| ES-030 | New production paths diagnosable after deployment; bounded metric dimensions | Health check; metrics and log lines of the scheduled check; alert rule where alerts exist; the deploy smoke test requests the export anonymously and expects 401 | No | No |
| ES-034 | Failure is surfaced | Unset start date and ownerless home page are errors in the summary and the signal; a failed scheduled run logs an error and its gauges go quiet after 25 hours, which the alert catches | No | No |
| ES-035 | Accessible behaviour of interfaces | Summary distinguishes findings by words and counts in Umbraco's health-check screen; CSV is a plain table with a heading row (spec, Accessibility) | No | No |
| ES-037 | Completion: behaviour, checks, review, documentation | `make validate` each pull request; `docs/editors.md`, `docs/traceability.md`, ADR index, ledger and threat model updated in the pull request that changes each | No | No |
| ES-038 | Every known gap recorded | DEV-020 is to name the export's audit (confirmed by the owner on 2026-12-13; added in the export's pull request, T071); the FR-020 branch and scheduled publishing paths were settled by the owner by amending the spec (research R10); anything found unmet goes to the ledger, not this plan | No | No |
| ES-043 | Deadlines on asynchronous work | Two-minute deadline on each scheduled run; 30 seconds on each export | No | No |
| ES-046 | Scheduled work defines missed, overlapping and interrupted execution | Missed run: next run after start; overlap: none, the runner awaits each run; interrupted by shutdown: the run stops, keeps the previous values, logs no error, and runs again after the next start (research R11; unit test in T059) | No | No |
| ES-047 | Bounded work | One walk per request or run over a finite tree; owners in one batch | No | No |
| ES-058 | Datasets have ownership, purpose and retention | No new dataset: owners are existing back-office users; the CSV is produced on request and not stored; metrics follow Application Insights retention and log lines the Log Analytics workspace's | No | No |

### Framework Requirements (principle II)

| ID | Effect of this feature | Status in docs/traceability.md after |
|---|---|---|
| GOV-02 | Every page has an effective owner and a due date once its site's home page has an owner; the home-page error says when not | met, in the pull request that ships the summary (US1 to US3), with its tests as evidence |
| GOV-03 | Findings worked out on demand and daily, with per-site counts for operator monitoring | partly: owners are not told (ADR 0018, digest deferred) |
| TST-14 | Summary and list sized and scale-tested for 1,500 pages; public pages untouched | unchanged |
| ARC-03 | New fields and composition in the shared schema; Review date retired in two steps | met (evidence extended) |
| CMP-03 | Not triggered: no form, nothing collected from visitors | unchanged |

### Before Implementation (principle V)

- **ADR**: an amendment to ADR 0018, drafted in this pull request and accepted by the owner on 2026-12-13.
  It records the owner's decisions of 2026-12-12 (FR-020, FR-021, folders that hold pages) and the two-step retirement of Review date under ADR 0031 (FR-007, FR-022).
  The new decision the spike forced, the export's address and authentication (research R1, R2), is a record of its own, ADR 0033, which amends ADR 0018, because the ADR index supersedes accepted records with new ones rather than rewriting them.
- **Owner decision on FR-020** (2026-12-13): Publish with descendants and scheduled publishing cannot show the editor the warning (research R10); the owner limited FR-020 and SC-009 to publishing a single page.
- **Threat model**: threat model 0002 gains T18 (the authenticated CSV export) and T19 (the scheduled signal), in this pull request, accepted by the owner on 2026-12-13.
- **Dependency**: None.

## Project Structure

### Documentation (this feature)

```text
specs/20261206-234234-page-owner-review-cycle/
├── spec.md              # Approved by the owner on 2026-12-12
├── plan.md              # This file
├── research.md          # Spikes and minor choices (R1 to R16)
├── data-model.md        # Schema, Domain model, state transitions
├── contracts/
│   ├── governance-export.md   # The CSV list: address, authorization, columns
│   └── governance-signal.md   # The scheduled metrics, logs and alert
├── quickstart.md        # Manual checks no automated test can make
├── checklists/requirements.md
└── tasks.md             # Written by /speckit-tasks
```

### Source Code (principle VI)

| New or changed file or folder | Shared library, shared schema or host | Why it belongs there |
|---|---|---|
| `src/UmbracoSample.Domain/Governance/` (review cycle, inheritance, due date, findings, site summary, owner display name, CSV writer; replaces `PageReview.cs`) | Shared (Domain) | Pure rules every host uses; no framework, so property- and mutation-tested (ADR 0009, ES-020) |
| `src/UmbracoSample.Governance/` (published tree reader, owner directory, options, rewritten health check, export endpoint and its authorization, publish warning handler, scheduled job, meter, composer) | Shared (Governance) | Every host carries the governance fields; it holds no site value (ADR 0020) |
| `src/UmbracoSample.ServiceDefaults/Extensions.cs` | Shared (ServiceDefaults) | Adds the `UmbracoSample.Governance` meter to the metrics pipeline; a meter name, not a site value |
| `src/UmbracoSample.Schema/uSync/Root/ContentTypes/contentgovernance.config`, `foldergovernance.config`, `peoplefolder.config`, `DataTypes/ReviewCycle.config`, `DataTypes/LastReviewed.config` | Shared schema | Every host imports it (ADR 0025); exported by `make schema`, never edited by hand |
| `scripts/sample-content.mjs`, `scripts/multisite-content.mjs` and the generated `uSync/v17/Content` files of each host | Host | Seed content is the host's: owners on the home pages, cycles and last-reviewed dates on some sections and pages |
| `src/UmbracoSample.AppHost/AppHost.cs` | Repository (local orchestration) | Sets `Governance__StartDate` for local stacks and the integration tests |
| `infra/UmbracoSample.Infra/SiteSettings.cs`, `SiteInfrastructure.cs`, `Pulumi.*.yaml`, and `infra/UmbracoSample.Infra.Tests/` | Infrastructure | Start date per stack as an environment variable; the alert rule beside the uptime alert; mock tests |
| `tests/UmbracoSample.Domain.Tests/Governance/` | Tests | Properties, examples, mutation targets; replaces `PageReviewTests.cs` |
| `tests/UmbracoSample.Flagship.Tests/Governance/` | Tests | Schema policy tests, health check output, CSV and authorization units, job and meter units; the Flagship tests already measure the Governance library |
| `tests/UmbracoSample.Integration.Tests/Governance/` | Tests | Export, publish warning, unpublished parent, disabled owner, multi-site scope, scheduled signal, Step 2 values (SC-008) and the 1,500-page scale test |
| `tests/UmbracoSample.Repository.Tests/` | Tests | Policy test: no code names `reviewDate` outside schema and seed content |
| `scripts/smoke.sh` and its case in `scripts/test/` | Repository | The deployed export refuses an anonymous request with 401 |
| `docs/editors.md`, `docs/traceability.md`, `docs/engineering-conformance.yml`, `docs/adr/ADR-0018-page-owner-and-review-date.md`, `docs/adr/ADR-0033-governance-export-authentication.md`, `docs/adr/README.md`, `docs/threat-models/0002-azure-environment.md`, `docs/architecture.md`, `Makefile`, `.github/workflows/mutation.yml`, `CLAUDE.md` | Docs, commands and CI | Lasting documents; `make test-scale`, its weekly job and its line in the command table (ES-052) |

## Delivery

The feature ships in six pull requests, each revertable and each linking the spec:

1. **Decisions** (this pull request): plan, research, data model, contracts, quickstart, tasks, the ADR 0018 amendment, ADR 0033 and threat model 0002 rows T18 and T19.
   The owner approved the amendment and ADR 0033, accepted the threat model update and decided FR-020 on 2026-12-13, so implementation can start once this pull request merges.
2. **Rules**: the Domain model and its properties, with no schema or runtime change.
3. **Fields and summary (US1, US2, US3 on demand)**: the schema additions and relabel, the tree reader, the rewritten health check, the publish warning, the start date setting, seed content; GOV-02 to met.
   The old check stops reading Review date in the same pull request that adds the new fields (FR-007).
4. **List (US4)**: the export endpoint, its authorization and audit, the editor guide, the smoke test.
5. **Signal (US3 scenarios 8 and 9)**: the scheduled job, meter, ServiceDefaults wiring, the alert rule, and the scale test.
6. **Retirement (FR-022)**: Review date removed as a declared contraction in a release of its own, after the ADR 0031 checks exist; sets the spec to Implemented.

## Deviations

| Rule | Kind | Ledger entry or record | Gate |
|---|---|---|---|
| ES-026, tamper-evident audit evidence of exports | Existing gap | DEV-020 lists exports; the export writes to Umbraco's audit trail like other back-office actions, so it adds one more action to the gap; the owner confirmed the addition on 2026-12-13 | Passes |
| ES-025, encryption in transit before the edge exists | Existing gap (accepted for dev only) | DEV-010; the export and its cookie travel over the same HTTPS ingress as the back office | Passes |
| Spec FR-020 and SC-009, the warning for Publish with descendants and scheduled publishing | Settled by the owner, no deviation | The owner amended FR-020 and SC-009 to single-page publishing on 2026-12-13 (research R10) | Passes |
