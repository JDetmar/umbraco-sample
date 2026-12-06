---

description: "Task list template for feature implementation"
---

# Tasks: [FEATURE NAME]

**Input**: Design documents from `specs/[timestamp-feature-name]/`

**Prerequisites**: spec.md approved by the owner, plan.md (required), research.md, data-model.md, contracts/ (where the plan lists them)

**Tests**: Required. Every user story has the test tasks ES-037 requires, and a story with none records the reason ES-037 accepts (constitution, principle IV).

**Organization**: Tasks are grouped by user story, so each story can be built, tested and reviewed on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

## Path Conventions

- Paths follow the layout table in `CLAUDE.md` and the placement table in plan.md.
- Shared code goes in `src/UmbracoSample.<Library>`, host code in `src/UmbracoSample.Flagship` or `src/UmbracoSample.MultiSite`.
- Schema changes are made in the back office under `make schema` and committed from `src/UmbracoSample.Schema/uSync/Root`; never by editing uSync files by hand.

<!--
  ============================================================================
  IMPORTANT: The tasks below are SAMPLE TASKS for illustration purposes only.

  The /speckit-tasks command MUST replace these with actual tasks based on:
  - User stories from spec.md (with their priorities P1, P2, P3...)
  - The gate tables and the placement table in plan.md
  - The content model in data-model.md, where there is one

  DO NOT keep these sample tasks in the generated tasks.md file.
  ============================================================================
-->

## Phase 1: Setup (Before Implementation)

**Purpose**: Everything plan.md marks "comes first" or "needs the owner" (constitution, principle V)

**⚠️ CRITICAL**: No implementation task starts until this phase is complete

- [ ] T001 Confirm spec.md is Approved, with the owner's approval linked
- [ ] T002 [P] Write ADR NNNN in docs/adr/ and add it to docs/adr/README.md (only if plan.md names a significant decision)
- [ ] T003 [P] Update the threat model in docs/threat-models/ (only if plan.md names an ES-023 trigger)
- [ ] T004 Propose any new dependency in docs/dependencies.md and stop for the owner's approval (only if plan.md names one)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Shared work every user story depends on

- [ ] T005 Change the shared schema under `make schema` and commit the exported files (document, element and data types)
- [ ] T006 [P] Add shared view models or domain types in src/UmbracoSample.[Library]/

**Checkpoint**: Foundation ready. User stories can start.

---

## Phase 3: User Story 1 - [Title] (Priority: P1) 🎯 MVP

**Goal**: [What this story delivers]

**Independent Test**: [How to verify this story on its own]

### Tests for User Story 1

- [ ] T007 [P] [US1] Fixtures for empty, minimal and maximal content, and contract tests, in tests/UmbracoSample.Flagship.Tests/
- [ ] T008 [P] [US1] Integration test against the real stack in tests/UmbracoSample.Integration.Tests/
- [ ] T009 [P] [US1] End-to-end journey and axe scan in e2e/ (for an editor- or visitor-facing story)

### Implementation for User Story 1

- [ ] T010 [P] [US1] Model and mapping in src/UmbracoSample.[Library]/
- [ ] T011 [US1] View in src/UmbracoSample.Views/ (no inline script, style or handler)
- [ ] T012 [US1] Seed content that shows the story, through the host's content script

**Checkpoint**: User Story 1 works and is tested on its own

---

## Phase 4: User Story 2 - [Title] (Priority: P2)

**Goal**: [What this story delivers]

**Independent Test**: [How to verify this story on its own]

### Tests for User Story 2

- [ ] T013 [P] [US2] [Test] in tests/[project]/

### Implementation for User Story 2

- [ ] T014 [US2] [Change] in src/[project]/

**Checkpoint**: User Stories 1 and 2 both work on their own

---

[Add more user story phases as needed, following the same pattern]

---

## Phase N: Polish (Evidence and Handoff)

**Purpose**: The lasting documents and the definition of done (ES-037)

- [ ] TXXX [P] Update or add the component page in docs/components/
- [ ] TXXX [P] Update docs/traceability.md for each framework ID in plan.md, and the ledger where a clause's evidence or a deviation changes
- [ ] TXXX Re-approve visual baselines with `make e2e-update-snapshots` only where the change is intended, and say why
- [ ] TXXX Run `make validate`, and `make test-integration` and `make e2e` where the story touches them
- [ ] TXXX Open the pull request: link the spec, list clauses and framework IDs with evidence, and request review in a separate context
- [ ] TXXX Set spec.md to Implemented with the pull request numbers (only in the pull request that completes the feature)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies. Blocks everything else
- **Foundational (Phase 2)**: Depends on Phase 1. Blocks all user stories
- **User Stories (Phase 3+)**: Depend on Phase 2, then proceed in priority order (P1 → P2 → P3)
- **Polish (Final Phase)**: Depends on the user stories being delivered in that pull request

### Within Each User Story

- Tests are written with the story; where the story is built test-first, the failure is seen before the implementation (ES-008)
- Schema before models, models before views, views before seed content
- A story is complete, with its tests green, before the next priority starts

### Parallel Opportunities

- Tasks marked [P] touch different files and can run in parallel
- A schema change is never parallel: it is made in one place, under `make schema`

---

## Implementation Strategy

1. Complete Phase 1 and Phase 2
2. Deliver User Story 1 with its tests, then stop and validate it on its own
3. Add each further story the same way; a story may be its own pull request
4. Finish with the Polish phase in every pull request that delivers a story

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps a task to its user story for traceability
- Commit after each task or logical group
- A task that needs a rule waived stops: record the ledger entry and ask the owner (constitution, principle III)
- Avoid: vague tasks, same-file conflicts, and stories that cannot be tested alone
