# Implementation Plan: Safe schema evolution under the startup import

**Feature Directory**: `specs/20261211-095656-safe-schema-evolution` | **Date**: 2026-12-11 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/20261211-095656-safe-schema-evolution/spec.md`, approved by the owner.

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

Every site applies the shared uSync schema at start-up, and today a schema file that drops something deletes or hides editors' content, including on a rollback (DEV-005).
The approach has three layers, all driven by one framework-free model of the schema surface in `UmbracoSample.Domain`:

1. **At start-up**, a guard in `UmbracoSample.Hosting` handles uSync's per-item import notification, compares each incoming schema item with the current one, and cancels any item that would remove, rename or reshape something unless that exact change is declared.
   It fails closed, logs and records every item it holds back, and `/health/schema` reports them without taking the site out of service.
2. **Before merge**, repository tests compare the schema files with the files at the merge base, parsed with the same model, require a declaration for every removal, rename, reshape or narrowing, with rules by kind (contractions need an earlier production release; narrowings need only a reviewed reason), run `uSync.FolderChecks` on each host's merged folders, and ban `_clean` files.
3. **At release**, an owner-run script tags production releases, refuses mixed contraction releases and records the restore point; production keeps 14 days of point-in-time backups; a recovery command restores one field, and the weekly drill on dev exercises it.

The spikes behind these choices are in [research.md](research.md).
One finding changes a premise: on Umbraco 17.8.3, removing a composition deletes unrelated value rows (upstream #24614, fixed in 17.9.0), so declared composition removals stay blocked until the CMS is at 17.9.0 or later (research R6).

## Technical Context

**Language, framework, storage, testing and target platform**: As in CLAUDE.md (commands, layout, rules) and the ADR index (docs/adr/README.md); read them before writing tasks

**New or changed dependencies**: `uSync.FolderChecks`, referenced directly by `UmbracoSample.Repository.Tests` at the same version as `uSync`; approved by the owner on 2026-12-11, entered in `docs/dependencies.md` (ES-015).
No package enters the site image that is not already there.
Umbraco 17.9.0 arrives through the normal dependency update and is a prerequisite only for declared composition removals.

**Content model**: No type, property or alias changes.
New repository records next to each schema folder: a surface record and a declaration list ([data-model.md](data-model.md)).

**Stores and external systems**: The site database (read by the guard during the import; written only by uSync, as today); a point-in-time copy of it during recovery and the drill; git tags.

**Scale**: The guard does one lookup by key per schema item (about 170 per host), independent of the number of pages.
A declared property removal is one indexed `DELETE` plus a synchronous search re-index of the pages of that type; it must finish inside the 300-second startup probe allowance on about 1,500 pages (FR-018, research R12), measured by a scale test.

**Unknowns**: None open for the plan.
Implementation-time checks, each with its fallback, are listed in research: the Settings group's handler list (R4), restarting a host under the Aspire testing builder (R13), cross-database copying for recovery (R14), the Pulumi resource for backup retention (R16), and how data type and editor changes treat stored values (R17; held back either way).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

### Clauses and Evidence (principle I)

| Clause | Obligation that applies | Evidence planned | Comes first? | Needs the owner? |
|---|---|---|---|---|
| ES-014 | Destructive contraction occurs in a later deployment, after consumers have stopped relying on the old shape | Guard integration tests (US1, US2); fast checks requiring a contraction declaration that names an earlier production release and, for removals and renames, no remaining reference (US3); the tag script and tag workflow refusing mixed releases (US4) | No | No |
| ES-014 | Migrations are tested against representative synthetic volume and shape | Scale test: a declared property removal on about 1,500 synthetic pages with several versions each, timed against the 300-second allowance (FR-018) | No | No |
| ES-014 | Potentially material locking work runs online, batched or out of band | The contraction's `DELETE` and re-index run inside Umbraco during start-up, so they cannot be batched by this feature; T038 records how long the `DELETE` holds its locks on about 1,500 pages, and whether pages are served meanwhile. If the measurement shows material locking, the work stops and the owner decides (ledger), rather than the plan accepting it | No | Only if T038 finds material locking |
| ES-014 | Immediate containment only when the previous artifact remains compatible | Rollback integration test: an older schema keeps the newer release's additions (US2) | No | No |
| ES-031 | Immediate rollout containment preserves schema and data compatibility | As above (US2); ADR 0031 amends ADR 0015's consequences | Yes: ADR 0031 | Accepted 2026-12-11 |
| ES-031 | Automated, encrypted, off-host, restore-tested backups; the owner understands the data-loss exposure | Infrastructure mock test for 14 days of point-in-time retention in prod (FR-021); the weekly drill restores one field on dev copies and fails on any mismatch (FR-017); runbook in `docs/content-flow.md` | No | No |
| ES-001 | Tests verify owned behaviour with a meaningful failure oracle, including boundary and error cases | Each guard and check test asserts the stored rows and rendered output, not log lines alone; tests for unparseable items and missing declaration lists (FR-003) | No | No |
| ES-002 | Critical domain logic receives mutation testing; invariant-rich pure logic receives property-based testing | Surface parser, comparison and decision in `UmbracoSample.Domain`, with CsCheck properties (for example, comparing a surface with itself yields no change; any removal is classified as a removal) and Stryker through `make mutation-domain` at its existing break threshold | No | No |
| ES-003 | Flaky tests are not trusted signals | Restart-based integration tests use the existing deadlines and readiness waits (ES-043), with no sleeps | No | No |
| ES-006 | Integration tests exercise the infrastructure they claim to verify | Guard scenarios against SQL Server in a container, through the real host and uSync (research R13); a clean-start test on both hosts | No | No |
| ES-008 | A learning spike meets the production bar before shipping | Spike code stays in the scratch area; the guard is rewritten test-first | No | No |
| ES-013 | Builds resolve from pinned inputs | `uSync.FolderChecks` pinned in `Directory.Packages.props`; a policy test keeps it equal to `uSync` | No | No |
| ES-015 | New dependencies have a recorded justification | `docs/dependencies.md` row for `uSync.FolderChecks` | Yes: the row, in this pull request | Already approved (2026-12-11) |
| ES-018 | Material dependency and layering rules are executable and fail the gate | The fast checks of US3 run in `make test` and `make validate`; the Domain architecture test still holds with the new code | No | No |
| ES-019 | Significant decisions have an ADR | ADR 0031, "Schema changes under the startup import", amending ADRs 0015 and 0019 | Yes: in this pull request | Accepted 2026-12-11 |
| ES-023 | Changes to authorization and privileged operations have a threat model first | Threat model 0002 gains T15 to T17: start-up schema changes, production release marking, and field recovery | Yes: in this pull request | R6 decided 2026-12-11 |
| ES-025 | Sensitive data is kept out of logs | Held-back items are named by alias and key only, through `SchemaDriftHealthCheck.Safe`; a test asserts no content value appears in the log or the health output | No | No |
| ES-027 | Production data never enters dev or CI | Recovery runs as the database job inside the environment; the drill uses dev's synthetic content; logs carry names and counts only | No | No |
| ES-030 | New production paths are diagnosable after deployment | One Warning per held-back item; `/health/schema` names them; the deploy smoke test still requires Healthy on a normal deploy (FR-006) | No | No |
| ES-034 | Unexpected failure is surfaced, never swallowed | The guard holds back an item it cannot read, and records why, rather than letting it through or stopping start-up | No | No |
| ES-037 | Completion: behaviour, checks, review, documentation | `make validate`; integration and scale tests; `docs/content-flow.md`, `docs/editors.md`, `docs/traceability.md`, ADR index and ledger updated in the pull request that changes each | No | No |
| ES-038 | Every known gap is recorded honestly | DEV-005 narrowed when the guard ships and closed when the release controls ship; anything found unmet goes to the ledger | No | No |
| ES-043 | Every wait has a deadline | Restart waits in the integration tests and the recovery job's polling have explicit deadlines | No | No |
| ES-052 | Canonical commands are documented | `make schema-surface` regenerates the surface records; CLAUDE.md lists it | No | No |
| ES-053 | Repository instructions stay current | CLAUDE.md "Rules that are easy to miss" gains the contraction rule | No | No |
| ES-054 | Authorization is enforced outside model-generated text | `prod/*` tag creation limited to the owner by a ruleset (owner sets it); agents never run the tag script | No | Yes: set the ruleset |
| ES-059 | Retention accounts for backups | Runbook says contracted values stay in backups for 14 days and return only through the recovery runbook | No | No |

### Framework Requirements (principle II)

| ID | Effect of this feature | Status in docs/traceability.md after |
|---|---|---|
| ARC-03 | Surface record and declaration lists join the content model in source control | met (evidence extended) |
| ENV-03 | A rollback no longer removes or hides the newer release's additions | partly: production deployment is still manual (ADR 0013) |
| ENV-06 | Drift check also reports items held back at start-up | met (evidence extended) |
| TST-06 | Drift tests cover held-back items and rollback | met (evidence extended) |
| OPS-05 | Single-field recovery drill on dev; prod retention declared | planned until production exists |
| GOV-04 | ADR 0031 | met |

### Before Implementation (principle V)

- **ADR**: ADR 0031, "Schema changes under the startup import", written in this pull request and accepted by the owner on 2026-12-11; it amends ADR 0015's consequences and ADR 0019's drill scope, and refers to ADR 0025.
  The owner approved its pre-production rule as an amendment of FR-010.
- **Threat model**: threat model 0002 gains T15 (tampering through a schema file), T16 (a production release marked by someone other than the owner, or without its checks, including the DEV-001 limit) and T17 (field recovery handling production content), and owner risk R6, in this pull request.
- **Dependency**: `uSync.FolderChecks`, approved by the owner on 2026-12-11 and recorded in `docs/dependencies.md` in this pull request.

## Project Structure

### Documentation (this feature)

```text
specs/20261211-095656-safe-schema-evolution/
├── spec.md              # Approved by the owner on 2026-12-11
├── plan.md              # This file
├── research.md          # Spike findings and minor choices (R1 to R17)
├── data-model.md        # Surface record, schema declaration, held-back item, release tag
├── quickstart.md        # Owner checks no automated test can make
├── checklists/requirements.md
└── tasks.md             # Written by /speckit-tasks
```

No `contracts/` folder: the feature adds no API; the formats of its records are in the data model.

### Source Code (principle VI)

| New or changed file or folder | Shared library, shared schema or host | Why it belongs there |
|---|---|---|
| `src/UmbracoSample.Domain/Schema/` (surface model, uSync XML parser, comparison, declaration list, guard decision) | Shared (Domain) | Pure logic used by the tests and the guard; no framework, so it is mutation-tested (ADR 0009) |
| `src/UmbracoSample.Hosting/Schema/` (import guard handler, reader of current items from Umbraco, held-back record, composer) | Shared (Hosting) | Every host imports the shared schema at start-up; site plumbing, no content |
| `src/UmbracoSample.Hosting/Health/SchemaDriftHealthCheck.cs` | Shared (Hosting) | Adds held-back items to the existing drift check |
| `src/UmbracoSample.Schema/schema-surface.json`, `schema-declarations.json` | Shared schema | Record and declarations for the shared types; no site values |
| `src/UmbracoSample.Flagship/schema-surface.json`, `schema-declarations.json`, and the same in `src/UmbracoSample.MultiSite/` | Host | Host-only types are declared by their host (ADR 0020) |
| Host `.csproj` files | Host | Publish the declaration lists into the image next to the uSync folders |
| `tests/UmbracoSample.Domain.Tests/Schema/` | Tests | Properties, examples and mutation targets for the Domain code |
| `tests/UmbracoSample.Integration.Tests/SchemaGuardCleanStartTests.cs` | Tests | Uses the existing two-host fixture, so it sits beside the other tests that use it |
| `tests/UmbracoSample.Repository.Tests/SchemaFolderCheckTests.cs` | Tests | The `uSync.FolderChecks` run, kept apart from the policy tests because it owns the merged temporary folders |
| `tests/UmbracoSample.Flagship.Tests/Schema/SchemaGuardComposerTests.cs` | Tests | The guard is registered in every environment (FR-016); a unit test of Hosting composition, like the existing health tests |
| `infra/UmbracoSample.Infra.Tests/RestoreFieldTests.cs` | Tests | Unit tests of the recovery command, beside `RestoreCheckTests` |
| `tests/UmbracoSample.Repository.Tests/SchemaEvolutionPolicyTests.cs` | Tests | Surface record, merge-base comparison, contraction rules, references, `_clean` ban, `FolderChecks`, version pin |
| `tests/UmbracoSample.Integration.Tests/SchemaEvolution/` (fixture, undeclared removal, rollback, contraction, scale and field recovery tests) | Tests | Guard scenarios with restarts on SQL Server |
| `tests/UmbracoSample.Flagship.Tests/Health/` | Tests | Held-back items in the health result |
| `scripts/schema-surface.cs` (a file-based app referencing Domain, behind `make schema-surface`), `scripts/tag-prod-release.sh`, `scripts/test/tag-prod-release.test.mjs` | Repository | Developer and owner commands (ES-052); the tag script calls the surface app to compare surfaces between tags (FR-013) |
| `.github/workflows/prod-tag.yml` | Repository | Re-checks every `prod/*` tag after it is pushed |
| `infra/UmbracoSample.Infra/SiteInfrastructure.cs` and `infra/UmbracoSample.Infra.Tests/` | Infrastructure | Backup retention per environment, with a mock test |
| `infra/UmbracoSample.Infra.DatabaseUser/` (`restore-field` command), `infra/UmbracoSample.Infra/scripts/restore-test.sh`, `.github/workflows/restore-test.yml` | Infrastructure | Recovery and the drill run inside the environment's network, like the restore check; ADR 0031 amends ADR 0019's scope |
| `docs/adr/ADR-0031-schema-changes-under-the-startup-import.md`, `docs/threat-models/0002-azure-environment.md` | Docs | Before implementation (principle V) |
| `docs/content-flow.md`, `docs/editors.md`, `docs/infra-setup.md`, `docs/architecture.md`, `docs/traceability.md`, `docs/engineering-conformance.yml`, `CLAUDE.md`, `Makefile` | Docs and commands | Lasting documents each pull request updates; `make schema-surface` and `make test-scale` |
| `.github/workflows/mutation.yml` (or a new scheduled workflow) | Repository | Runs the scale test weekly |

## Delivery

The feature ships in five pull requests, each one revertable and each linking the spec:

1. **Decisions** (this pull request): spec, plan, research, data model, quickstart, tasks, ADR 0031, threat model rows, dependency row.
2. **Fast checks (US3)**: Domain surface model and comparison; surface records and declaration lists; repository tests; `FolderChecks`; `make schema-surface`.
3. **Guard (US1, US2)**: the guard, held-back reporting in `/health/schema`, integration tests on SQL Server, documentation; DEV-005 narrowed in the ledger.
4. **Release controls (US4)**: tag script and workflow, contraction rehearsal and scale tests, backup retention; DEV-005 closed once the owner has set the tag rule.
5. **Recovery (US5)**: `restore-field` command, drill in the weekly restore test, runbook.

The guard must ship before the fast checks can stop a mistake that is already merged, so pull requests 2 and 3 may land in either order; neither is useful alone for long.

## Deviations

| Rule | Kind | Ledger entry or record | Gate |
|---|---|---|---|
| ES-014, destructive contraction in a later deployment | Existing gap | DEV-005; this feature narrows and then closes it, and adds no new path that removes content | Passes |
| ES-014, expand/contract and forward-only migrations | Existing gap (proposed accepted risk) | DEV-003; Umbraco's own upgrade migrations, out of scope; the 17.9.0 update follows its existing controls | Passes |
| ES-030 and ES-047, scaling without losing sessions | Existing accepted risk (dev only) | DEV-015; the guard assumes one importing instance, as the import itself does; unchanged | Passes |
