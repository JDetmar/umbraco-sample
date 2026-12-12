---

description: "Task list for safe schema evolution under the startup import"
---

# Tasks: Safe schema evolution under the startup import

**Input**: Design documents from `specs/20261211-095656-safe-schema-evolution/`

**Prerequisites**: spec.md approved by the owner, plan.md, research.md, data-model.md, quickstart.md

**Tests**: Required. Every user story has the test tasks ES-037 requires, and a story with none records the reason ES-037 accepts (constitution, principle IV).

**Organization**: Tasks are grouped by user story, so each story can be built, tested and reviewed on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1 to US5)
- Include exact file paths in descriptions

## Path Conventions

- Paths follow the layout table in `CLAUDE.md` and the placement table in plan.md.
- Shared code goes in `src/UmbracoSample.<Library>`, host code in `src/UmbracoSample.Flagship` or `src/UmbracoSample.MultiSite`.
- This feature changes no schema item; test scenarios edit a working copy of the uSync files in a temporary folder, never the committed files.
- "Research Rn" refers to [research.md](research.md); "data-model.md *Entity.field*" refers to [data-model.md](data-model.md).

## Phase 1: Setup (Before Implementation)

**Purpose**: Everything plan.md marks "comes first" or "needs the owner" (constitution, principle V)

**⚠️ CRITICAL**: No implementation task starts until this phase is complete

- [x] T001 Confirm specs/20261211-095656-safe-schema-evolution/spec.md is Approved, with the owner's approval linked (2026-12-11, PR #159)
- [x] T002 [P] Write ADR 0031 in docs/adr/ADR-0031-schema-changes-under-the-startup-import.md and add it to docs/adr/README.md (PR #159; accepted by the owner on 2026-12-11)
- [x] T003 [P] Add T15 to T17 and owner risk R6 to docs/threat-models/0002-azure-environment.md (PR #159)
- [x] T004 Record `uSync.FolderChecks` in docs/dependencies.md (approved by the owner on 2026-12-11; PR #159)
- [x] T005 Owner: accept ADR 0031, decide R6 and the spec amendments proposed in PR #159 (all approved by the owner on 2026-12-11; recorded in docs/adr/ADR-0031-schema-changes-under-the-startup-import.md, docs/adr/README.md, docs/threat-models/0002-azure-environment.md and specs/20261211-095656-safe-schema-evolution/spec.md)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The framework-free surface model that both the fast checks (US3) and the guard (US1, US2, US4) use (research R8).
Each pair is test-first: write the tests, see them fail, then implement (ES-008).

- [ ] T006 [P] Write parser example tests from small fixture copies of real uSync files (a document type, an element type, a Block List data type, a dropdown data type, a template, a language, `Empty` markers with `Delete` and `Clean`) in tests/UmbracoSample.Domain.Tests/Schema/UsyncSurfaceParserTests.cs and tests/UmbracoSample.Domain.Tests/Schema/Fixtures/
- [ ] T007 Implement the surface model and the uSync XML parser in src/UmbracoSample.Domain/Schema/SchemaSurface.cs and src/UmbracoSample.Domain/Schema/UsyncSurfaceParser.cs, covering data-model.md *Type.key*, *Type.alias*, *Type.kind*, *Type.variation*, *Type.composition keys*, *Type.allowed child keys*, *Property.key*, *Property.alias*, *Property.type key*, *Property.data type key*, *Property.mandatory*, *Property.validation pattern*, *Property.variation*, *Data type.key*, *Data type.alias*, *Data type.editor alias*, *Data type.allowed block keys*, *Data type.block count limits*, *Data type.list options*, *Template.key*, *Template.alias*, *Language.key* and *Language.ISO code*; compositions are read only when `<Compositions>` is present (research R2); relation types and content items are outside the surface (spec edge case); an unreadable node is an error value, not an exception (FR-003)
- [ ] T008 [P] Write comparison tests in tests/UmbracoSample.Domain.Tests/Schema/SchemaComparisonTests.cs: CsCheck properties (a surface compared with itself has no difference; removing any element of a generated surface yields a `Removal` naming it; adding yields only `Addition`) and one example per classification rule in data-model.md *Surface difference.Change*, including a kept alias with a new key (research R2), a variation, data type and editor alias change as `Reshape` (research R17), and a removed list option and a removed allowed child type as `Narrowing` (research R7)
- [ ] T009 Implement the comparison in src/UmbracoSample.Domain/Schema/SchemaComparison.cs, producing data-model.md *Surface difference.Item*, *Surface difference.Change* and *Surface difference.Detail* (names only, never a content value), and the merged-surface reference check in data-model.md *Schema surface* validation rules
- [ ] T010 [P] Write declaration list tests in tests/UmbracoSample.Domain.Tests/Schema/SchemaDeclarationsTests.cs: parse; exact match on key, change and detail; an entry with *recovered in* set authorizes nothing; malformed or missing list treated as empty with an error reported (research R10)
- [ ] T011 Implement the declaration list in src/UmbracoSample.Domain/Schema/SchemaDeclarations.cs with data-model.md *Schema declaration.item key*, *Schema declaration.item alias*, *Schema declaration.change*, *Schema declaration.kind*, *Schema declaration.reason*, *Schema declaration.after release*, *Schema declaration.acknowledged references* and *Schema declaration.recovered in* (when an entry was added comes from git history, not a field), and the data-model.md rules by kind
- [ ] T012 [P] Write decision tests in tests/UmbracoSample.Domain.Tests/Schema/ImportDecisionTests.cs: hold back every undeclared `Removal`, `Rename` or `Reshape`; let `Narrowing`, `Loosening` and `Addition` through; ignore recovered entries; hold back a declared composition removal when the CMS version is below 17.9.0 (research R6); hold back a declared page-type deletion while pages exist (FR-015); hold back an unreadable item or unknown handler (FR-003, research R4); always hold back a `Clean` marker (research R3); hold back an item whose current item, found by key and then alias, has another key than the file or the declaration (research R2); hold back a declared data type deletion while any property uses it (research R3); refuse a declared contraction of a key stored as recovered (research R14); the same inputs always give the same answer (research R1)
- [ ] T013 Implement the decision in src/UmbracoSample.Domain/Schema/ImportDecision.cs, returning allow or hold back with the reasons that fill data-model.md *Held-back item.differences*
- [ ] T014 Run `make mutation-domain` and raise the Schema tests until the Domain stays at or above the break threshold in tests/UmbracoSample.Domain.Tests/stryker-config.json (ES-002); confirm tests/UmbracoSample.Domain.Tests/ArchitectureTests.cs still passes (ES-018)

**Checkpoint**: Foundation ready. User stories can start.

---

## Phase 3: User Story 1 - Content survives a release that drops part of the schema (Priority: P1) 🎯 MVP

**Goal**: At start-up no undeclared removal or rename reaches the database, and the operator is told what was held back.

**Independent Test**: Start the flagship against seeded pages with schema files that each lack one populated item; stored values and rendered pages are unchanged, and `/health/schema` names the item.

### Tests for User Story 1

- [ ] T015 [US1] Build the restartable fixture in tests/UmbracoSample.Integration.Tests/SchemaEvolution/SchemaEvolutionFixture.cs: the flagship host and its own SQL Server container, uSync folders pointed at a per-test working copy, restart between steps, readiness waits with deadlines (ES-043), and the fallback in research R13 if a resource restart loses the database
- [ ] T016 [P] [US1] Write the scenario tests in tests/UmbracoSample.Integration.Tests/SchemaEvolution/UndeclaredRemovalTests.cs for spec US1 scenarios 1 to 6: count stored values per property across all versions with SQL before and after, check the rendered page, and check `/health/schema`; also a file whose key differs from a same-alias type in the database, and a declared delete marker whose key is gone but whose alias matches a re-created type, both held back (research R2); an undeclared variation change on a property with values in two languages (research R17), the edge cases of an addition in the same file being held back, an unreadable item, and a `_clean` file deleting nothing (research R3); the site is ready in every case (FR-005)
- [ ] T017 [P] [US1] Write a clean-start test on both hosts in tests/UmbracoSample.Integration.Tests/SchemaGuardCleanStartTests.cs, using the existing fixture: nothing is held back and `/health/schema` is Healthy (FR-006, research R4)
- [ ] T018 [P] [US1] Extend tests/UmbracoSample.Flagship.Tests/Health/SchemaDriftEvaluationTests.cs: held-back items make the result Unhealthy and are named by handler, alias and difference, through `Safe`, with no content value (data-model.md *Held-back item.handler*, *Held-back item.item*, *Held-back item.differences*; ES-025)

### Implementation for User Story 1

- [ ] T019 [US1] Read current items into the Domain surface in src/UmbracoSample.Hosting/Schema/CurrentSchemaReader.cs, through `IContentTypeService`, `IMediaTypeService`, `IMemberTypeService`, `IDataTypeService`, `IFileService` and `ILanguageService`, finding each item by key and then by alias, as uSync does (research R2), with `IContentTypeService.HasContentNodes` for FR-015 (research R5) and a check that no property type uses a data type before its declared deletion (research R3; the service that answers it is confirmed against the Umbraco 17.8.3 source)
- [ ] T020 [US1] Implement the guard in src/UmbracoSample.Hosting/Schema/SchemaImportGuard.cs as an async handler for `uSyncImportingItemNotification`: list the Settings-group handlers of uSync 17.6.4 it understands (research R4), pass content handlers through, parse the incoming `XElement`, decide with `ImportDecision`, set `Cancel`, record, and log one Warning per held-back item with names only; any exception holds the item back (ES-034)
- [ ] T021 [US1] Add the held-back record and its registration in src/UmbracoSample.Hosting/Schema/HeldBackSchemaItems.cs and src/UmbracoSample.Hosting/Schema/SchemaGuardComposer.cs, storing data-model.md *Held-back item.handler*, *Held-back item.item* and *Held-back item.differences*, loading the image's declaration lists at start-up (a missing list is logged and treated as empty), and storing the keys its lists mark as recovered in Umbraco's key-value table, which every guard reads before allowing a declared contraction (research R14)
- [ ] T022 [US1] Report held-back items in src/UmbracoSample.Hosting/Health/SchemaDriftHealthCheck.cs alongside uSync's report, naming data-model.md *Held-back item.handler*, *Held-back item.item* and *Held-back item.differences* through `Safe`, still outside readiness
- [ ] T023 [US1] Create empty lists src/UmbracoSample.Schema/schema-declarations.json, src/UmbracoSample.Flagship/schema-declarations.json and src/UmbracoSample.MultiSite/schema-declarations.json; publish them into each image from src/UmbracoSample.Flagship/UmbracoSample.Flagship.csproj and src/UmbracoSample.MultiSite/UmbracoSample.MultiSite.csproj; allow the shared file in tests/UmbracoSample.Repository.Tests/SharedSchemaPolicyTests.cs and test that each host publishes both lists

**Checkpoint**: User Story 1 works and is tested on its own

---

## Phase 4: User Story 2 - A rollback keeps what the newer release added (Priority: P1)

**Goal**: Starting an older image keeps the newer release's additions and their content.

**Independent Test**: Start on a newer schema with content in an added item, restart on the older schema, and check the item and its content remain and show.

### Tests for User Story 2

- [ ] T024 [US2] Write tests/UmbracoSample.Integration.Tests/SchemaEvolution/RollbackTests.cs for spec US2 scenarios 1 to 4: newer schema with an added property, an added allowed block and an added composition, values seeded through uSync content files in the working copy, then a restart on the older files; values, blocks and composition remain and render, and `/health/schema` names each item

### Implementation for User Story 2

- [ ] T025 [US2] No new code: the guard from US1 covers rollback, and T024 is the evidence (ES-037 reason).
  Write "After a rollback" in docs/content-flow.md: `/health/schema` stays Unhealthy, naming the held-back additions, until the newer release is deployed again, and probes are unaffected (ADR 0031); update docs/infra-setup.md ("If the smoke test fails"): a redeployed older image fails the smoke test on `/health/schema` as expected, and a revert keeps schema files and reverts code only, because reverting added schema is an undeclared removal (ADR 0031 amending ADR 0013)

**Checkpoint**: User Stories 1 and 2 both work on their own

---

## Phase 5: User Story 3 - A developer learns before merge that a change removes or narrows schema (Priority: P2)

**Goal**: The fast checks fail on any undeclared removal, rename or narrowing, and say what to do.

**Independent Test**: Make each kind of removal or narrowing and run `make test`; each fails and names the item.

### Tests for User Story 3

Each test is first seen failing against a planted bad fixture or a temporary git repository, then passing on the real repository (ES-008, SC-002).

- [ ] T026 [P] [US3] Test that each surface record equals its files (shared folder and each host) in tests/UmbracoSample.Repository.Tests/SchemaEvolutionPolicyTests.cs, with the message "run make schema-surface"
- [ ] T027 [P] [US3] Test the comparison of the current uSync files with the uSync files at the merge base with `origin/main`, or the first parent on `main`, read from git and parsed with the Domain parser, so no committed record is trusted and the first pull request works without one (research R9), in tests/UmbracoSample.Repository.Tests/SchemaEvolutionPolicyTests.cs: every `Removal`, `Rename`, `Reshape` and `Narrowing` needs a declaration of the matching data-model.md *Schema declaration.kind* added in the same change; additions and loosenings pass (spec US3 scenarios 1 to 3); without `origin/main` the test fails with a message
- [ ] T028 [P] [US3] Test declarations in tests/UmbracoSample.Repository.Tests/SchemaEvolutionPolicyTests.cs by the data-model.md rules by kind: a contraction's *Schema declaration.after release* names an existing `prod/*` tag, or `pre-production` only in an entry added while no `prod/*` tag existed (FR-010 as amended): judge each entry by the commit that added it, so entries added before the first tag are not rejected once it exists (ADR 0031, decision 5); for a removal or rename, the data-model.md reference rule holds for *Schema declaration.item alias*, with mentions that belong to other types listed in *Schema declaration.acknowledged references*, unless *Schema declaration.recovered in* is set (FR-010); a narrowing needs only *Schema declaration.reason*; entries are never deleted; no composition contraction while `Umbraco.Cms` in Directory.Packages.props is below 17.9.0 (research R6)
- [ ] T029 [P] [US3] Test in tests/UmbracoSample.Repository.Tests/SchemaEvolutionPolicyTests.cs that no `_clean` file exists in any uSync folder and that no appsettings file sets `CreateClean` (FR-011); that no Block List or Block Grid data type has zero allowed blocks (spec edge case)
- [ ] T030 [P] [US3] Run `uSync.FolderChecks` on a temporary merged copy of the shared folder and each host's folder in tests/UmbracoSample.Repository.Tests/SchemaFolderCheckTests.cs; the merge fails on a file name present in both folders; any issue fails the test (FR-012, research R11)

### Implementation for User Story 3

- [ ] T031 [US3] Write scripts/schema-surface.cs (a file-based app referencing src/UmbracoSample.Domain) and the `schema-surface` target in Makefile, writing src/UmbracoSample.Schema/schema-surface.json, src/UmbracoSample.Flagship/schema-surface.json and src/UmbracoSample.MultiSite/schema-surface.json sorted by key (data-model.md *Schema surface*); commit the generated records
- [ ] T032 [US3] Pin `uSync.FolderChecks` at uSync's version in Directory.Packages.props, reference it from tests/UmbracoSample.Repository.Tests/UmbracoSample.Repository.Tests.csproj, update lock files, add a policy test that keeps both versions equal, and make scripts/vendor-advisories.mjs treat `uSync.FolderChecks` as a `Jumoo/uSync` package (ES-013, ES-015, ES-016)
- [ ] T033 [US3] Document the developer workflow in docs/content-flow.md ("Removing or narrowing schema": expand, stop using, production release, contraction-only release) and add `make schema-surface` and the contraction rule to CLAUDE.md (FR-019, ES-052, ES-053)

**Checkpoint**: User Story 3 works on its own: undeclared removals fail before merge

---

## Phase 6: User Story 4 - The owner runs a planned contraction safely (Priority: P2)

**Goal**: A declared contraction ships alone, after a restore point, and removes only what it declares.

**Independent Test**: Declare one contraction, run it on the integration stack with seeded content, and check that only the declared item is removed and the schema check is clean.

### Tests for User Story 4

- [ ] T034 [P] [US4] Write tests/UmbracoSample.Integration.Tests/SchemaEvolution/ContractionTests.cs for spec US4 scenarios 1, 2 and 5: a declared property removal removes it and nothing else and `/health/schema` is Healthy after (SC-003); a declared removal beside an undeclared one in the same type holds both back; a declared page-type deletion is held back while pages exist (FR-015); a declared composition removal is held back on 17.8.3 (research R6); a declared data type deletion is held back while a property uses it (research R3)
- [ ] T035 [P] [US4] Write scripts/test/tag-prod-release.test.mjs, running the script against a temporary git repository: a normal release; a refused contraction release that also changes a view (listing the offending paths); a refused contraction release that also adds a schema item (surface comparison, FR-013); a contraction-only release whose tag message carries the tag fields of data-model.md; the first tag with no previous tag treated as a normal release, with `pre-production` declarations never counted as added; refusal outside `main`; and `--verify` on an existing tag (spec US4 scenarios 3 and 4)
- [ ] T036 [P] [US4] Write the backup retention mock test in infra/UmbracoSample.Infra.Tests/SiteInfrastructureTests.cs: 14 days in prod, 7 in dev (FR-021, research R16)
- [ ] T037 [P] [US4] Test in tests/UmbracoSample.Flagship.Tests/Schema/SchemaGuardComposerTests.cs that the guard is registered in every environment, so dev rehearses each contraction on merge (FR-016)
- [ ] T038 [US4] Write the scale test tests/UmbracoSample.Integration.Tests/SchemaEvolution/ContractionScaleTests.cs (`Category=Scale`): about 1,500 synthetic pages with several versions each, a declared property removal, the start-up import timed, the time at which `/health/live` first answers recorded, and how long the contraction's `DELETE` holds its locks (plan, ES-014 locking row), so the test states which allowance it measured against the 300-second startup probe (FR-018, SC-005, research R12)

### Implementation for User Story 4

- [ ] T039 [US4] Write scripts/tag-prod-release.sh (`--dry-run`, `--verify <tag>`): annotated `prod/YYYY-MM-DD.N` tags on `main` only, writing data-model.md *Production release tag.kind*, *Production release tag.previous release*, *Production release tag.restore point* and *Production release tag.contractions*; refusing a release that adds contraction declarations and either changes any path outside the uSync schema folders, the surface records and the declaration lists, or makes any surface change other than the declared contractions, compared through scripts/schema-surface.cs between the previous tag and this commit (FR-013); treating the first tag, which has no previous tag, as a normal release, and never counting a `pre-production` declaration as added; and recording the restore point (FR-014, research R15)
- [ ] T040 [US4] Add .github/workflows/prod-tag.yml on `prod/*` tag pushes, running `scripts/tag-prod-release.sh --verify` with `contents: read` and SHA-pinned actions (ES-017)
- [ ] T041 [US4] Declare short-term backup retention per environment in infra/UmbracoSample.Infra/SiteInfrastructure.cs, after checking the Pulumi Azure Native resource in its documentation (research R16)
- [ ] T042 [US4] Add `make test-scale` to Makefile, exclude `Category=Scale` from `make test-integration`, and run it weekly in .github/workflows/mutation.yml, or a new scheduled workflow with the same permissions; run it once in the pull request that adds it
- [ ] T043 [US4] Document the owner's contraction procedure in docs/content-flow.md (tag, restore point, dev rehearsal, what to check after, the pre-production rule as the owner decided it) and "fields being retired" and "fixing pages after a narrowing" in docs/editors.md (FR-019); add to CLAUDE.md that agents never run scripts/tag-prod-release.sh or create `prod/*` tags (threat model 0002, T16)
- [ ] T044 [US4] Owner: add the `prod/*` tag ruleset and check it as quickstart.md section 1 describes (FR-020; agents do not change repository settings)

**Checkpoint**: User Story 4 works on its own

---

## Phase 7: User Story 5 - A wrongly removed field can be recovered without losing other edits (Priority: P3)

**Goal**: One field's values come back from the restore point without a full database restore.

**Independent Test**: On copies of the dev database, remove a seeded field's values, recover them with the runbook's command, and compare.

### Tests for User Story 5

- [ ] T045 [P] [US5] Write the copy-logic unit tests in infra/UmbracoSample.Infra.Tests/RestoreFieldTests.cs: property types matched by key in each database, values written to the versions that held them, pages with newer versions get the value from their latest version at the restore point, and only names and counts are logged (research R14, ES-027)
- [ ] T046 [US5] Write tests/UmbracoSample.Integration.Tests/SchemaEvolution/FieldRecoveryTests.cs on SQL Server: contract a page-type field, edit another field, re-add the field with its old key and mark its declaration recovered, recover from a database copy made before the contraction, and compare every value; the unrelated edit stays; then start the contraction release's files again and check the recovered field is kept, because its key is stored as recovered (spec US5 scenario 1, SC-004, research R14)

### Implementation for User Story 5

- [ ] T047 [US5] Add the `restore-field` command in infra/UmbracoSample.Infra.DatabaseUser/RestoreField.cs and its dispatch in infra/UmbracoSample.Infra.DatabaseUser/Program.cs, reading the copy and writing the target in batches (research R14)
- [ ] T048 [US5] Extend infra/UmbracoSample.Infra/scripts/restore-test.sh and .github/workflows/restore-test.yml with the single-field drill on two dev copies, failing on any mismatch and deleting both copies (spec US5 scenario 2); widen the drill's policy test in infra/UmbracoSample.Infra.Tests/RestoreCheckTests.cs to the two copy names and the `restore-field` command, and nothing else (ADR 0031 amending ADR 0019); update threat model 0002 R4 and the ledger's DEV-017 for the second copy and the write command, and stop for the owner to re-accept them before the drill runs
- [ ] T049 [US5] Write the runbook "Recovering a removed field" in docs/content-flow.md: fresh restore point, re-add release that sets *recovered in*, `restore-field`, database cache and search index rebuild, checks, a warning that the contraction image is not a rollback target until its recovered key is stored, the 14-day backup expiry (ES-059), and the limit for block element fields (research R14)

**Checkpoint**: All user stories work on their own

---

## Phase 8: Polish (Evidence and Handoff)

**Purpose**: The lasting documents and the definition of done (ES-037), in every pull request that delivers a story

- [ ] T050 [P] Update docs/traceability.md for ARC-03, ENV-03, ENV-06, TST-06, OPS-05 and GOV-04 as plan.md states, and docs/architecture.md where the delivery path gains the `prod/*` tag workflow and the database job gains `restore-field`
- [ ] T051 [P] Update docs/engineering-conformance.yml: narrow DEV-005 when US1 ships; close it, with evidence for ES-014 and ES-031, when US4 ships and the owner has set the tag rule; add any new gap found on the way
- [ ] T052 Run `make validate`, `make test-integration` and `make mutation-domain`, and `make test-scale` where the pull request touches the guard or the scale test
- [ ] T053 Open each pull request: link the spec, list clauses and framework IDs with evidence, and request review in a separate context with the diff, CLAUDE.md, the standard and the spec
- [ ] T054 Set spec.md to Implemented with the pull request numbers (only in the pull request that completes the feature)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: T005 waits for the owner; it blocks everything else
- **Foundational (Phase 2)**: Depends on Phase 1; blocks all user stories
- **US1 (Phase 3)**: Depends on Phase 2
- **US2 (Phase 4)**: Depends on US1 (it reuses the guard and the fixture)
- **US3 (Phase 5)**: Depends on Phase 2 only; may land before or after US1
- **US4 (Phase 6)**: Depends on US1 and US3 (contraction entries and their checks); T044 needs the owner
- **US5 (Phase 7)**: Depends on US4 (a contraction to recover from) and the database job from ADR 0019
- **Polish (Phase 8)**: In each pull request, after the stories it delivers

### Within Each User Story

- Tests are written first and seen failing before the implementation (ES-008)
- Domain before Hosting, Hosting before documentation
- A story is complete, with its tests green, before the next priority starts

### Parallel Opportunities

- Phase 2: T006, T008, T010 and T012 are independent test files
- US1: T016, T017 and T018 after T015
- US3: T026 to T030 are independent tests
- US4: T034 to T037 are independent tests
- US5: T045 alongside T046

---

## Implementation Strategy

1. Pull request #159: Phase 1 (decisions); the owner then does T005.
2. Next pull request: Phase 2 and US3 (fast checks).
3. Next: US1 and US2 (the guard): the MVP that closes the data-loss path, and DEV-005 is narrowed.
4. Next: US4 (release controls, scale and retention); DEV-005 closes once T044 is done.
5. Last: US5 (recovery); spec set to Implemented.

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps a task to its user story for traceability
- Commit after each task or logical group
- A task that needs a rule waived stops: record the ledger entry and ask the owner (constitution, principle III)
- Avoid: vague tasks, same-file conflicts, and stories that cannot be tested alone
