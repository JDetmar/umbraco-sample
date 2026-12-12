# Feature Specification: Safe schema evolution under the startup import

**Feature Directory**: `specs/20261211-095656-safe-schema-evolution`

**Created**: 2026-12-11

**Status**: Approved

<!--
  Status is one of: Draft, Approved, Implemented.
  The owner approves a spec before implementation starts (CLAUDE.md, "Spec-driven features").
  On approval, record it under "Owner approval" at the end and set the status to Approved.
-->

**Input**: User description: "Safe schema evolution under uSync's startup import (closes ledger gap DEV-005, ES-014, ES-031). Every deployed site imports the shared uSync schema (Settings group) at startup. Today a schema file that drops a document-type property, carries a delete marker, removes a composition, narrows a Block List's allowed blocks, or renames an element-type property alias is applied to the live database on the next start, so editors' content is deleted or hidden in the same release that stops using it, and redeploying an older image (the rollback path under ADR 0015) does the same to anything a newer release added. The feature makes the startup import unable to delete or hide content unless that exact change was declared ahead of time as a contraction, shipped in a contraction-only production release, after an earlier production release stopped using the item, with a recorded restore point. Agreed design (single step): a runtime guard on uSync's per-item import notification cancels any item that would remove a property key, composition, allowed block, element-type alias, or type (delete marker) unless the change is listed; uSync NoRemove stays at its default; a committed schema baseline plus a contraction list tied to production release tags is checked by repository tests (no code may still use a contracted alias); _clean files are banned; tightened validation and removed dropdown options are caught in CI only; /health/schema stays Healthy on normal deploys and reports drift after a rollback without taking the site down; a tagging step for production releases enforces contraction-only releases and records the restore point; a selective single-property restore drill runs on dev; contraction tested at about 1,500 pages. Open owner decisions: production tag format and approval; direct reference to uSync.FolderChecks; production backup retention."

**Tests**: Requested for every user story (constitution, principle IV).

## Background

Every deployed site applies the schema held in the repository to its database each time it starts (ADR 0025).
The evaluation that led to this spec found, on the pinned CMS and schema tool versions, that this start-up step:

- deletes every stored value of a page field whose definition is missing from the schema files, in every page version;
- deletes a page type and every page of that type when the schema files carry a deletion marker for it;
- removes a shared field group (a composition) from a page type, hiding its values, and on the pinned CMS version also deletes unrelated stored values (fixed upstream in 17.9.0); the drift check no longer sees the difference;
- hides blocks on live pages at once when a block type is removed from a block list's allowed types, and can make a page fail to render when none remain;
- hides the values of a block field whose name changed, and the CMS drops them from a page the next time an editor saves it.

Rolling back means redeploying an older image (ADR 0015).
That image carries older schema files, so a rollback applies every one of these effects to whatever the newer release added.
The ledger records this as gap DEV-005 against ES-014.

## Clarifications

### Session 2026-12-11

- Q: How is a production release marked, and who may mark it? → A: A dated tag `prod/YYYY-MM-DD.N`, created by a script the owner runs as part of the manual production deploy; only the owner may create `prod/*` tags, enforced by a tag rule.
- Q: How long must a field removed by contraction stay recoverable? → A: 14 days of point-in-time backups in production, set in the infrastructure code and checked by a test.
- Q: May the fast checks for FR-012 use uSync's own folder checker (`uSync.FolderChecks`) directly? → A: Yes, as a direct reference from the repository policy tests, with its own ES-015 entry in `docs/dependencies.md` and its version kept equal to uSync's; adopted only if a plan-phase spike shows it handles the shared schema folder and each host's own folder together, and otherwise the checks are written in the repository tests.

### Amendments after approval, 2026-12-11

After the plan's spikes and an independent review of ADR 0031, the owner approved these amendments on 2026-12-11 ([PR #159](https://github.com/JDetmar/umbraco-sample/pull/159)), together with ADR 0031:

- FR-001 also holds back changes to a field's data type or language variation and to a data type's editor (research R17).
- FR-009 separates contractions (removal, rename, reshape) from narrowings, which name no release.
- FR-010 lets a contraction name `pre-production` while no `prod/*` tag exists; FR-013 and FR-014 apply from the first production release.
- FR-017 limits recovery to page, media and member type fields, with block element fields recovered by re-adding them.
- Background item 3 is corrected: on 17.8.3, removing a composition also deletes unrelated stored values (research R6).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Content survives a release that drops part of the schema (Priority: P1)

A developer ships a release whose schema files no longer contain a field, a field group, an allowed block type, a block field's old name or a whole page type, without having declared that removal.
When the site starts, editors' content stays in the database and on the live pages, the parts of the schema that are not removals are still applied where they can be, and the operator is told that the schema did not fully apply.

**Why this priority**: This is the data-loss path in DEV-005. Losing editors' content cannot be undone by a code fix.

**Independent Test**: Start a site against a database with seeded pages, using schema files that each lack one populated item, and check that the stored values and the rendered pages are unchanged and that the schema check reports the item.

**Acceptance Scenarios**:

1. **Given** pages with values in field F, **When** a site starts with schema files that lack F and F is not declared, **Then** every stored value of F remains in every page version, the pages still show F, and the schema check reports F as not applied.
2. **Given** a page type with pages, **When** a site starts with a deletion marker for that type that is not declared, **Then** the type and all its pages remain, and the schema check reports the marker as not applied.
3. **Given** a page type with a field group whose fields hold values, **When** a site starts with schema files that drop the group from the type and the removal is not declared, **Then** the group stays attached, the values still show on the pages, and the schema check reports it.
4. **Given** pages showing blocks of type B, **When** a site starts with schema files that remove B from the allowed block types and the removal is not declared, **Then** those blocks still show on the live pages and the schema check reports it.
5. **Given** blocks with a value in block field G, **When** a site starts with schema files that rename G and the rename is not declared, **Then** the values still show under G and the schema check reports it.
6. **Given** any of the schema changes above, **When** the site starts, **Then** the site still becomes ready and serves pages; the schema check reporting a problem never takes the site out of service.

---

### User Story 2 - A rollback keeps what the newer release added (Priority: P1)

An operator rolls back by redeploying the previous image after a release added fields, field groups or allowed block types and editors had started filling them in.
The older image's schema lacks those additions, and the site keeps them and their content anyway.

**Why this priority**: Rollback is the immediate containment path (ADR 0015), and ES-031 requires that containment preserve schema and data compatibility.

**Independent Test**: Start a site on a newer schema, enter content in an added item, restart it on the older schema, and check that the item and its content remain and still show.

**Acceptance Scenarios**:

1. **Given** a release added field Q and editors filled it in, **When** the previous image starts, **Then** Q and all its values remain, and the pages that use Q still show it wherever the older templates read it.
2. **Given** a release added block type X to a block list and editors placed X blocks, **When** the previous image starts, **Then** X stays allowed and the X blocks still show.
3. **Given** a release added a field group to a page type, **When** the previous image starts, **Then** the group stays attached and its values still show.
4. **Given** a rollback has happened, **When** the operator reads the schema check, **Then** it names the items the older schema would have removed, and the rollback runbook says this is expected until the newer release is deployed again.

---

### User Story 3 - A developer learns before merge that a change removes or narrows schema (Priority: P2)

A developer changes the schema in the local back office and opens a pull request.
If the change removes or narrows anything that already exists, the repository checks fail before merge and say exactly what was removed and what is needed to proceed.

**Why this priority**: Catching the change at review is cheaper and clearer than catching it at start-up, and it covers narrowings the start-up step deliberately lets through.

**Independent Test**: Make each kind of removal or narrowing in the schema files and run the fast checks; each must fail and name the item.

**Acceptance Scenarios**:

1. **Given** a pull request that removes a field, a field group, a page or element type, an allowed block type, a dropdown option or a data type, or renames a field, **When** the fast checks run, **Then** they fail and name each item that is removed or renamed and not declared as a contraction.
2. **Given** a pull request that makes a field mandatory, adds or tightens a validation pattern, or tightens a block count limit, **When** the fast checks run, **Then** they fail and name each item until the change is declared.
3. **Given** a pull request that only adds items or loosens rules, **When** the fast checks run, **Then** they pass without any declaration.
4. **Given** a declared contraction, **When** the fast checks run, **Then** they fail if the declaration does not name a production release that already exists, or if any code, template, view model or content generator in the repository still refers to the item.
5. **Given** any schema folder, **When** the fast checks run, **Then** they fail on a file that tells the start-up step to delete everything not listed, on a deletion marker that is not declared, on a duplicate identity, and on leftover merge conflict text.

---

### User Story 4 - The owner runs a planned contraction safely (Priority: P2)

After a production release has stopped using an item, the owner removes it for good.
The removal ships alone, in a release that contains nothing but the contraction, after a restore point has been recorded, and it removes only what was declared.

**Why this priority**: Expand-then-contract is only complete when contraction is possible; without it, unused items accumulate forever.

**Independent Test**: Declare one contraction, run it on dev with seeded content, and check that only the declared item is removed, that the restore point was recorded, and that the schema check is clean afterwards.

**Acceptance Scenarios**:

1. **Given** a declared contraction for field F, **When** the contraction release starts, **Then** F and its values are removed, nothing else is removed, and the schema check reports no drift.
2. **Given** a declared contraction for F and an undeclared removal of field H in the same schema files, **When** the release starts, **Then** the whole update to that type is held back, so both F and H are kept, and the schema check reports both; F is removed once the undeclared change is fixed.
3. **Given** a release that adds a contraction declaration, **When** the owner marks it as a production release, **Then** marking it fails unless every change since the previous production release is a schema removal, the schema baseline or the contraction list.
4. **Given** a contraction release is marked for production, **When** the marking succeeds, **Then** the restore point it relies on is recorded with the release, in a form the owner can use to recover.
5. **Given** a declared deletion of a page type, **When** the release starts and pages of that type still exist, **Then** the type and its pages are kept and the schema check reports why.
6. **Given** a contraction merged to the main branch, **When** dev is deployed, **Then** dev performs the same contraction first, as a rehearsal.

---

### User Story 5 - A wrongly removed field can be recovered without losing other edits (Priority: P3)

A contraction removed a field that turns out to be needed.
The operator restores that field's values from the restore point onto the current pages, without rolling the whole database back and losing every other edit made since.

**Why this priority**: Backups are the last line of recovery (ES-031); a full restore would throw away unrelated editors' work.

**Independent Test**: On dev, remove a seeded field by contraction, follow the runbook to restore its values from a point-in-time copy, and compare the values with the originals.

**Acceptance Scenarios**:

1. **Given** a field removed by contraction and a restore point taken before it, **When** the operator follows the recovery runbook, **Then** every value of that field returns to the page versions that had it, and pages edited after the contraction keep those edits.
2. **Given** the scheduled restore exercise on dev, **When** it runs, **Then** it performs this single-field recovery and fails if any value does not match.

### Edge Cases

- A release adds field R and, undeclared, removes field Q on the same page type: the whole page type update is held back, R is not added, and the schema check reports it; the release must be fixed before it reaches production.
- The start-up step meets a schema item it cannot interpret: it holds that item back and reports it, rather than applying it.
- A schema file is deleted from the repository without a deletion marker: nothing in the database changes, and the fast checks report the file as removed until it is declared.
- A block list ends up with no allowed block types: the fast checks fail, because live pages using it may fail to render.
- A rollback crosses a contraction: the older schema re-adds the removed field empty; this is additive and allowed, and the runbook says the values do not come back without a recovery.
- A contraction runs on a site of about 1,500 pages: it finishes within the start-up time the site is given before its health probes give up.
- The deletion of a data type is processed late in the start-up step: it is held to the same rule as any other deletion.
- Relation types are not applied at start-up in production: they stay out of scope and the fast checks do not ask for declarations for them.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: At start-up, a site MUST NOT apply any schema change that would remove a field, a field group from a type, an allowed block type, a block field's current name, or a type, or change a field's data type or language variation or a data type's editor, unless that exact change is declared as a contraction in the release being started.
- **FR-002**: A schema item held back under FR-001 MUST leave the database and the live pages exactly as they were for that item.
- **FR-003**: A schema item the start-up step cannot interpret MUST be held back and reported, not applied.
- **FR-004**: The schema check MUST report every held-back item by name and kind, without content values, and MUST report the site's schema as unhealthy while any undeclared difference remains.
- **FR-005**: The schema check reporting unhealthy MUST NOT stop the site from being ready to serve pages.
- **FR-006**: After a normal additive release, the schema check MUST report healthy, so the post-deployment smoke test keeps requiring it.
- **FR-007**: The repository MUST hold a reviewed record of the current schema surface: types, fields with their identity and name, field groups attached to each type, allowed block types, dropdown options, mandatory flags, validation patterns, block count limits, the data type behind each field, and how each varies by language.
- **FR-008**: The fast checks MUST fail when the schema files differ from that record by any removal, rename or narrowing that is not declared, and MUST name each item.
- **FR-009**: Each declared contraction (a removal, rename or reshape) MUST name the item, the kind of change, the reason, and the production release after which nothing relies on the old shape.
  A declared narrowing MUST name the item, the change, the reason and what editors must do; it names no release and may ship in any release.
- **FR-010**: The fast checks MUST fail if a declared contraction names a production release that does not exist (while no `prod/*` tag exists, a contraction may name `pre-production`, and FR-013 and FR-014 apply from the first production release), or if anything in the repository still refers to an item that is removed or renamed.
- **FR-011**: The fast checks MUST fail on any file that tells the start-up step to delete items it does not list, and on any setting that would create such files.
- **FR-012**: The fast checks MUST fail on undeclared deletion markers, duplicate identities, broken references and leftover merge conflict text in the schema folders.
- **FR-013**: Marking a commit as a production release MUST fail when that release adds contraction declarations and also contains any change other than schema removals, the schema record and the contraction list.
- **FR-014**: Marking a contraction release for production MUST record the restore point it relies on with the release.
- **FR-015**: A declared deletion of a page type MUST NOT run while pages of that type exist; it MUST be held back and reported.
- **FR-016**: Every deployed environment, dev included, MUST apply the same rules, so a contraction merged to the main branch is rehearsed on dev first.
- **FR-017**: A recovery runbook MUST describe how to restore one page, media or member type field's values from a restore point onto current pages; a removed block element field is recovered by re-adding it, and pages saved since need their block value restored by hand.
  The scheduled restore exercise on dev MUST perform the page-field recovery and check the result.
- **FR-018**: A contraction on a site of about 1,500 pages MUST finish within the start-up time the site is allowed.
- **FR-019**: The documentation for developers and editors MUST describe the two-release way to remove or narrow schema, what editors see while a removal waits, and what a rollback does to the schema check.
- **FR-020**: A production release MUST be marked by a dated tag of the form `prod/YYYY-MM-DD.N`, created by a step the owner runs as part of the manual production deploy (ADR 0013); only the owner may create such tags, enforced by a repository tag rule.
- **FR-021**: Production MUST keep point-in-time backups for at least 14 days, set in the infrastructure code and checked by an infrastructure test, so a field removed by contraction stays recoverable for two weeks.

## CMS Considerations *(mandatory)*

### Editor Experience (ARC-01, CMP-04)

Editors see no new fields or screens.
While a declared removal waits for its contraction release, the field stays in the back office, and the editor guide says it is being retired.
After a rollback, fields added by the newer release stay visible and editable.

### Rendering States (ARC-02, TST-05)

Live pages keep showing every value and block they showed before a release that tries to remove undeclared schema, and before a rollback.
No page fails to render because a block list lost all of its allowed block types.

### Accessibility (CMP-01, TST-13)

Not affected: no markup, template or interaction changes.

### Sites and Themes (ARC-05)

Every host (the flagship and the multi-site host) and every deployed environment applies the same rules, because they all import the shared schema.
Nothing is set per site or per theme.

### Scale (TST-14)

A contraction on a site of about 1,500 pages must finish within the start-up allowance (FR-018).
The rules add one comparison per schema item at start-up, independent of the number of pages, except for a declared contraction.

### URLs and Search (TST-08, TST-15, ARC-08)

A page type deletion that would remove pages, and so their URLs, never runs while such pages exist (FR-015).
No other URL, redirect, metadata or sitemap behaviour changes.

### Third Parties and Personal Data (TST-10, CMP-03, ARC-06)

No new third party.
The schema check and the logs name schema items only, never content values, because CI logs are public (ADR 0014).
A recovery restores production content inside the production boundary and never copies it to dev or CI (ES-027).

## Framework Requirements Touched *(mandatory)*

| ID | How this feature affects it |
|---|---|
| ARC-03 | The content model in source control gains a reviewed record of its surface and a declared way to remove parts of it. |
| ENV-03 | Rolling back by redeploying an older image no longer removes or hides content the newer release added. |
| ENV-06 | The drift check also reports schema held back at start-up, and is expected to report drift after a rollback. |
| TST-06 | The schema drift test covers held-back items and rollback. |
| OPS-05 | The scheduled restore exercise gains a single-field recovery. |
| GOV-04 | A new ADR records the decision. |

## Success Criteria *(mandatory)*

- **SC-001**: In the integration tests, no start-up with undeclared removals or with an older schema reduces the number of stored field values, pages or allowed block types: zero values lost across every scenario in User Stories 1 and 2.
- **SC-002**: Every kind of removal, rename and narrowing listed in FR-007 fails the fast checks when undeclared, and each failure names the item: 100% of the kinds have a test that is seen failing.
- **SC-003**: A declared contraction removes exactly the declared items and nothing else, verified on dev with seeded content.
- **SC-004**: The single-field recovery on dev restores 100% of the removed values while keeping edits made after the contraction.
- **SC-005**: A contraction on about 1,500 synthetic pages completes within the start-up allowance.
- **SC-006**: Normal additive deploys keep the post-deployment smoke test green with a healthy schema check.

## Assumptions

- The owner accepts the single-step design both reviewing agents converged on: start-up runs a declared contraction itself, and a separate contraction step is not built.
- Sites keep importing schema at start-up with one active revision (ADR 0015); multi-replica sites (DEV-015) are revisited separately.
- Production does not exist yet; its deploys stay owner-run until production is designed (ADR 0013), so the production-release marking is the gate until then.
- Dev holds only synthetic content (ES-027), so the restore exercise runs there.
- Tightened validation and removed dropdown options do not lose or hide content, so they are caught before merge only and not held back at start-up.
- Relation types belong to the content group, which production does not import at start-up.
- Removing a field group through the back office during local schema editing is not covered at start-up; it only touches local synthetic data.

## Out of Scope

- Content imports at start-up; dev's content seeding stays as it is.
- The CMS's own upgrade migrations (DEV-003).
- Running more than one replica (DEV-015).
- Automated production deployment and its approval workflow (ADR 0013).
- Tools that copy values from an old field into a new one during an expand step.

## Owner Approval

- **Approved**: 2026-12-11, [PR #159](https://github.com/JDetmar/umbraco-sample/pull/159)
- The owner approved this draft in the authoring session on 2026-12-11, after the three clarifications above; the approval covers the assumptions, including the single-step design.
- Recorded by the authoring agent at the owner's instruction; the agent did not approve it.
- **Amendments approved**: 2026-12-11, [PR #159](https://github.com/JDetmar/umbraco-sample/pull/159) (see "Amendments after approval"); recorded by the authoring agent at the owner's instruction.
