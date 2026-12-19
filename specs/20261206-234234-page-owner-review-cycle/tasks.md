---

description: "Task list for page owner and review cycle, inherited down the tree"
---

# Tasks: Page owner and review cycle, inherited down the tree

**Input**: Design documents from `specs/20261206-234234-page-owner-review-cycle/`

**Prerequisites**: spec.md approved by the owner, plan.md (required), research.md, data-model.md, contracts/ (where the plan lists them)

**Tests**: Required. Every user story has the test tasks ES-037 requires, and a story with none records the reason ES-037 accepts (constitution, principle IV).

**Organization**: Tasks are grouped by user story, so each story can be built, tested and reviewed on its own.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1 to US4)
- Include exact file paths in descriptions

## Path Conventions

- Paths follow the layout table in `CLAUDE.md` and the placement table in plan.md.
- Shared code goes in `src/UmbracoSample.<Library>`, host code in `src/UmbracoSample.Flagship` or `src/UmbracoSample.MultiSite`.
- Schema changes are made in the back office under `make schema` and committed from `src/UmbracoSample.Schema/uSync/Root`; never by editing uSync files by hand.
- "Research Rn" refers to [research.md](research.md); "data-model.md *Entity.field*" refers to [data-model.md](data-model.md); the two contracts are [governance-export.md](contracts/governance-export.md) and [governance-signal.md](contracts/governance-signal.md).
- Tests that change content run against the integration fixture's own database, never a developer's `make run` stack, because uSync exports every save there (research R3).
- The pull request each task ships in is given by plan.md, "Delivery": PR 2 is Phase 2's Domain tasks (T006 to T015); PR 3 is the rest of Phase 2 with US1, US2 and US3's on-demand summary (T016 to T047); PR 4 is US4 (T048 to T058); PR 5 is the scheduled signal (T059 to T070); PR 6 is Phase 9 (T076 to T082); Phase 8's polish tasks (T071 to T075) apply to every pull request.

## Phase 1: Setup (Before Implementation)

**Purpose**: Everything plan.md marks "comes first" or "needs the owner" (constitution, principle V)

**⚠️ CRITICAL**: No implementation task starts until this phase is complete

- [x] T001 Confirm specs/20261206-234234-page-owner-review-cycle/spec.md is Approved, with the owner's approval linked (2026-12-12, PR #143)
- [x] T002 [P] Draft the amendment in docs/adr/ADR-0018-page-owner-and-review-date.md (items 1 to 4 and the clarifications), draft docs/adr/ADR-0033-governance-export-authentication.md for the export's address and authentication, and update docs/adr/README.md (this pull request)
- [x] T003 [P] Add T18, T19 and the governance list asset to docs/threat-models/0002-azure-environment.md (this pull request)
- [x] T004 Confirm no new dependency: the Governance library's added reference to `Umbraco.Cms.Web.Common` is already approved in docs/dependencies.md (research R16)
- [x] T005 Owner: approve the ADR 0018 amendment and ADR 0033 (the export's address and authentication), accept T18 and T19 with their residuals, choose how FR-020 treats Publish with descendants and scheduled publishing (research R10, options 1 to 3), and confirm that DEV-020 should name the export among the actions it covers; record the decisions in docs/adr/ADR-0018-page-owner-and-review-date.md, docs/adr/ADR-0033-governance-export-authentication.md, docs/adr/README.md and docs/threat-models/0002-azure-environment.md, and in spec.md only through the owner's own amendment if option 1 is chosen
  - Done 2026-12-13 (PR #174): amendment and ADR 0033 approved, T18 and T19 accepted, option 1 chosen and FR-020 and SC-009 amended, DEV-020 addition confirmed

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: The framework-free rules every story uses, the schema additions, the tree reader and the start date setting.
Domain pairs are test-first: write the tests, see them fail, then implement (ES-008).

### Domain rules (PR 2)

- [x] T006 [P] Write tests for the review cycle in tests/UmbracoSample.Domain.Tests/Governance/ReviewCycleTests.cs: parsing accepts exactly the four dropdown items and nothing else; the default is 12 months (data-model.md *Review cycle*; data-model.md *Data types* validation rule on unknown values)
- [x] T007 Implement the review cycle in src/UmbracoSample.Domain/Governance/ReviewCycle.cs, with the single 12-month default (FR-019; data-model.md *Review cycle*; data-model.md *Data types* validation rule on unknown values)
- [x] T008 [P] Write inheritance tests in tests/UmbracoSample.Domain.Tests/Governance/InheritanceTests.cs: CsCheck properties over generated trees (the effective owner and cycle are the nearest setter's on the path, the page included; the source is that node; a page setting its own value passes it down; no setter gives the default cycle with source "default" and no owner); examples for a folder passing values down and for an inactive owner resolving to no owner without falling back (data-model.md *Governance node.Kind*, *Governance node.Owner id*, *Governance node.Cycle*, *Inherited value*, *Owner.Active*; FR-002 to FR-005)
  - The inactive-owner example is in tests/UmbracoSample.Domain.Tests/Governance/SiteSummaryTests.cs, because inheritance finds the nearest setter and the evaluation decides whether that owner is active
- [x] T009 Implement inheritance in src/UmbracoSample.Domain/Governance/Inherited.cs and src/UmbracoSample.Domain/Governance/GovernanceNode.cs (data-model.md *Governance node.Key*, *Governance node.Parent key*, *Governance node.Name*, *Governance node.Kind*, *Governance node.Created*, *Governance node.Address*, *Governance node.Owner id*, *Governance node.Cycle*, *Governance node.Last reviewed*, *Inherited value*)
- [x] T010 [P] Write due-date tests in tests/UmbracoSample.Domain.Tests/Governance/DueDateTests.cs: properties (a first due date always falls in `[anchor, anchor + cycle)`; the same key always gives the same date; for 1,500 seeded keys on a 12-month cycle no week holds more than twice the average, SC-002); examples (last reviewed plus 6 months; end-of-month clamping; a future last-reviewed date counts as today; anchor is the later of start and creation; start date unset gives no first due date) (data-model.md *Due date*; research R8; FR-008 to FR-011)
- [x] T011 Implement due dates in src/UmbracoSample.Domain/Governance/DueDate.cs, with SHA-256 of the page key as in research R8 (data-model.md *Due date*)
- [x] T012 [P] Write findings and summary tests in tests/UmbracoSample.Domain.Tests/Governance/SiteSummaryTests.cs: overdue on the day before today, due soon on today and today plus 30, neither on today plus 31, never both (FR-013); section is the node under the root, the home page for itself (data-model.md *Page row.Section*); top ten sections and owners by pages with any finding, ties by name, ownerless pages not ranked as an owner (data-model.md *Site summary.Top sections*, *Site summary.Top owners*); errors and states (data-model.md *Site summary.Errors*, *Site summary.State*); only nodes of kind Page become rows (data-model.md *Page row*); replace tests/UmbracoSample.Domain.Tests/Governance/PageReviewTests.cs
  - PageReviewTests.cs stays until PR 3, with PageReview.cs (see T013)
- [x] T013 Implement findings, page rows and the site summary in src/UmbracoSample.Domain/Governance/Finding.cs, src/UmbracoSample.Domain/Governance/PageRow.cs and src/UmbracoSample.Domain/Governance/SiteSummary.cs, and delete src/UmbracoSample.Domain/Governance/PageReview.cs (data-model.md *Finding*, *Page row.Site*, *Page row.Section*, *Page row.Owner*, *Page row.Cycle*, *Page row.Last reviewed*, *Page row.Due*, *Page row.Findings*, *Site summary.Counts*, *Site summary.Top sections*, *Site summary.Top owners*, *Site summary.Errors*, *Site summary.State*)
  - Done in PR 2, except the deletion: the running health check still uses PageReview.cs, and PR 2 changes nothing at runtime (plan.md, "Delivery"), so PageReview.cs and tests/UmbracoSample.Domain.Tests/Governance/PageReviewTests.cs are deleted in PR 3 with T040, which removes their last user
- [x] T014 [P] Write owner display tests in tests/UmbracoSample.Domain.Tests/Governance/OwnerTests.cs: a name with `@` is shown as "User *id*"; any other name as is (data-model.md *Owner.Display name*; FR-017, research R7); implement in src/UmbracoSample.Domain/Governance/Owner.cs
- [x] T015 Run `make mutation-domain` and raise the Governance tests until the Domain stays at or above the break threshold in tests/UmbracoSample.Domain.Tests/stryker-config.json (ES-002); confirm tests/UmbracoSample.Domain.Tests/ArchitectureTests.cs still passes (ES-018)
  - Domain 87.68% against a break threshold of 75 (2026-12-14, PR #176); the five surviving mutants in the new code are equivalent

### Schema, reader and settings (PR 3)

- [x] T016 Under `make schema`: add data types Review cycle and Last reviewed; add `reviewCycle` and `lastReviewed` to `contentGovernance` and new help text on `contentOwner`; relabel `reviewDate` and change its help text only; create `folderGovernance` with `contentOwner` and `reviewCycle` on the same data types; compose it on `peopleFolder`; commit the exported files under src/UmbracoSample.Schema/uSync/Root/ (FR-001, FR-007; data-model.md *contentGovernance composition*, *folderGovernance composition*, *Data types*; research R6)
  - Made under `make schema` through the Management API, signed in as the unattended administrator, which uSync exports on save as it does for back-office edits
- [x] T017 [P] Extend tests/UmbracoSample.Flagship.Tests/Governance/GovernanceSchemaTests.cs: every page type composes `contentGovernance`; every type with no template whose allowed children include a page type composes `folderGovernance`; no type composes both; the four aliases exist with the editors in data-model.md *contentGovernance composition* and *folderGovernance composition*; `reviewDate` keeps its key, alias and editor (research R5, R6)
- [x] T018 [P] Add a policy test in tests/UmbracoSample.Repository.Tests/GovernancePolicyTests.cs that fails when any file outside src/UmbracoSample.Schema/uSync, the hosts' uSync/v17/Content folders, scripts/sample-content.mjs, scripts/multisite-content.mjs, docs/ and specs/ names `reviewDate`, except an explicit list in the test of the files that must name it, each with its reason: the test itself, tests/UmbracoSample.Flagship.Tests/Governance/GovernanceSchemaTests.cs (which checks the field keeps its key and alias) and tests/UmbracoSample.Integration.Tests/Governance/InheritanceTests.cs (which shows an old review date plays no part); Phase 9 empties the list (FR-007, research R14)
- [x] T019 Add `Umbraco.Cms.Web.Common` to src/UmbracoSample.Governance/UmbracoSample.Governance.csproj and update its lock file (research R16)
  - Moved to PR 4: nothing in PR 3 needs `Umbraco.Cms.Web.Common`; the export endpoint and the background job (PR 5) do
  - Done in PR 4. It replaces the `Umbraco.Cms.Core` reference, which `Umbraco.Cms.Web.Common` brings in, so the shared library's allowed package list in SharedLibraryPolicyTests names only it. No project references `Umbraco.Cms.Core` directly any more, so its `PackageVersion` became a transitive pin that scripts/test/transitive-pins.test.mjs refuses; it is removed, and every lock file resolves the same versions with the same hashes
- [x] T020 Add the start date setting in src/UmbracoSample.Governance/GovernanceOptions.cs, bound from `Governance:StartDate`, with options validation that refuses a malformed date at start-up and accepts an empty one (research R9); unit tests in tests/UmbracoSample.Flagship.Tests/Governance/GovernanceOptionsTests.cs
- [x] T021 [P] Set `Governance__StartDate` for both hosts in src/UmbracoSample.AppHost/AppHost.cs, and add the stack setting `governanceStartDate` passed to the container as `Governance__StartDate` in infra/UmbracoSample.Infra/SiteSettings.cs and infra/UmbracoSample.Infra/SiteInfrastructure.cs, with a value in infra/UmbracoSample.Infra/Pulumi.dev.yaml and infra/UmbracoSample.Infra/Pulumi.sites-dev.yaml and none in Pulumi.prod.yaml (the owner sets it); mock test in infra/UmbracoSample.Infra.Tests/SiteInfrastructureTests.cs
  - The AppHost sets 2026-12-01 for both hosts; dev and sites-dev set 2026-12-15
- [x] T022 Write the published tree reader test-first: unit tests with a fake published cache in tests/UmbracoSample.Flagship.Tests/Governance/PublishedTreeReaderTests.cs, then src/UmbracoSample.Governance/PublishedTreeReader.cs, walking each root once through the navigation query service and the published content cache (research R4), classifying nodes (data-model.md *Governance node.Kind*; research R5) and reading the stored owner id, cycle item and last-reviewed date (data-model.md *Governance node.Owner id*, *Governance node.Cycle*, *Governance node.Last reviewed*; research R7)
  - R7 said the user picker has no value converter; in 17.9.0 Umbraco's `IntegerValueTypeConverter` converts every INT-stored editor, so an empty owner reads as 0. The reader asks `HasValue()` first; found on the seeded stack, where every page that set no owner read as owned by user 0
- [x] T023 Implement the owner directory in src/UmbracoSample.Governance/OwnerDirectory.cs: one batch load of the distinct owner ids through the user service; deleted or `Disabled` is inactive (data-model.md *Owner.Id*, *Owner.Display name*, *Owner.Active*; research R7); unit tests in tests/UmbracoSample.Flagship.Tests/Governance/OwnerDirectoryTests.cs
- [x] T024 Implement the evaluator in src/UmbracoSample.Governance/GovernanceEvaluator.cs that runs the reader, the owner directory and the Domain once, with `TimeProvider` for today, and returns the page rows and site summaries for all sites; register everything in src/UmbracoSample.Governance/GovernanceComposer.cs

**Checkpoint**: Foundation ready. User stories can start.

---

## Phase 3: User Story 1 - Name an owner once for a whole section (Priority: P1) 🎯 MVP

**Goal**: An owner and cycle set on a section's top page or folder apply to every page beneath it, and an editor is warned on publishing a page with no effective owner.

**Independent Test**: On the seeded site, set an owner on one section page and leave its children empty; the summary counts none of that section's pages as ownerless, and a child that names a different owner keeps its own.

### Tests for User Story 1

- [x] T025 [P] [US1] Write integration tests in tests/UmbracoSample.Integration.Tests/Governance/InheritanceTests.cs for spec US1 scenarios 1 to 6, 8 and 9 through the health check's result on the flagship host: section owner inherited, child's own owner passed down, default cycle with no finding, home page without owner is an error and its ownerless pages are counted (FR-006), a disabled owner's pages are ownerless with no fallback (FR-005, SC-005), a moved page takes its new section's values, the People folder's owner applies to person pages and the folder is their section, an old review date plays no part
  - A content page allows no child pages, so each test's section is a landing page; "a child's own owner passed down" is shown by the section itself, a page that sets its own owner over the home page's and passes it to its pages, and deeper paths are proven in the Domain's InheritanceTests
- [x] T026 [P] [US1] Write the unpublished-parent integration test in tests/UmbracoSample.Integration.Tests/Governance/UnpublishedParentTests.cs: unpublish a section, its published children leave the counts; publish it again, they return (research R3)
- [x] T027 [P] [US1] Write publish-warning integration tests in tests/UmbracoSample.Integration.Tests/Governance/PublishWarningTests.cs through the Management API: publishing one page with no effective owner returns 200 and an `Umb-Notifications` header with one warning naming the page, through each of the publish, update-and-publish and create-and-publish endpoints; with a disabled owner, the same; with an active owner (own or inherited), no warning; saving a draft, no warning; Publish with descendants on a section with ownerless pages still succeeds (spec US1 scenarios 11 and 12, SC-009; research R10, which records that its warning does not reach the editor, as the amended FR-020 allows)
- [x] T028 [P] [US1] Write unit tests for the publish warning handler in tests/UmbracoSample.Flagship.Tests/Governance/MissingOwnerWarningTests.cs: effective owner from the page's own value, else the nearest ancestor's published value; one message with up to five names

### Implementation for User Story 1

- [x] T029 [US1] Implement the handler in src/UmbracoSample.Governance/MissingOwnerWarning.cs for `ContentPublishedNotification`, reading the page's ancestors through the content service, using the owner directory for activity, and adding one warning message (FR-020; research R10); register it in src/UmbracoSample.Governance/GovernanceComposer.cs
  - Publish with descendants is skipped (`IncludeDescendants`), because its messages reach no one (R10) and it would read the ancestors of every page published
- [x] T030 [US1] Seed content: set the home page's owner on both hosts to the unattended administrator and an owner and cycle on some sections and on the People folder, through scripts/sample-content.mjs and scripts/multisite-content.mjs, and regenerate the hosts' src/UmbracoSample.Flagship/uSync/v17/Content and src/UmbracoSample.MultiSite/uSync/v17/Content files; record the seeded expectations the integration tests compare with
  - Seeded state: both hosts' home pages owned by the unattended administrator (user -1); People owned by it with a 24-month cycle; Enterprise advisory on a 6-month cycle; Careers names user 999, which no account has, so Careers and its three pages have no owner; recorded in `GovernanceSession.Seeded`

**Checkpoint**: User Story 1 works and is tested on its own

---

## Phase 4: User Story 2 - A due date on every page without entering dates (Priority: P2)

**Goal**: Every page has a due date from its last review or a stable first due date spread across its first cycle.

**Independent Test**: With a start date set and no page reviewed, the seeded pages' first due dates fall inside their first cycle, are spread, and are the same on a second run; marking one page reviewed moves its due date to one cycle after that date.

### Tests for User Story 2

- [x] T031 [P] [US2] Write integration tests in tests/UmbracoSample.Integration.Tests/Governance/DueDateTests.cs for spec US2 scenarios 1, 3, 5 and 6: the test creates its own pages through the Management API with last-reviewed dates relative to today (a year and a day ago on a 12-month cycle is overdue; eleven months and a week ago is due soon; a month ago is neither), checks that a new page's first due date falls within one cycle of its creation, then sets one page reviewed and publishes it and sees its finding go (FR-012); exact day boundaries are proven in T010 and T012 with a fake clock, because the hosts run out of process and cannot take one (ES-003); scenario 2 (a page created before governance started) is proven in T010 only, because every page of a fresh stack is created after the fixture's start date
  - The first due date of a new page is not observable through the summary, which counts pages; it is checked through the export's Due column in PR 4 (T050), and its range is proven in T010
- [ ] T032 [P] [US2] Write the unset start date test in tests/UmbracoSample.Integration.Tests/Governance/StartDateUnsetTests.cs: a host started without `Governance:StartDate` reports the error per site and no first due dates (spec US2 scenario 7, FR-011); a malformed date stops start-up (research R9)
  - Not as an integration test: starting a second Aspire stack without the setting would add several minutes to every run. The unset date is proven by the Domain tests (no due dates, StartDateUnset), `GovernanceReportTests` (the error per site) and `GovernanceOptionsTests` (a malformed date stops a host from starting; an empty one starts). For the reviewer to weigh
- [x] T033 [US2] Add the stability check for spec US2 scenario 4 to tests/UmbracoSample.Integration.Tests/Governance/DueDateTests.cs: two runs over the seeded site give identical due dates (the spread itself is proven in T010)

### Implementation for User Story 2

- [x] T034 [US2] Seed content: last-reviewed dates on some pages, chosen so the seeded findings do not depend on the day the stack runs (long-past dates for overdue, recent ones for current), through scripts/sample-content.mjs and scripts/multisite-content.mjs, and regenerate the content files
  - Two articles and each multi-site about page last reviewed on 2025-01-15 (overdue on any day); half the people on 2026-11-20 under People's 24-month cycle
- [x] T035 [US2] Set the integration fixture's `Governance__StartDate` to a fixed past date in tests/UmbracoSample.Integration.Tests/, so the test stack's configuration is the same on every run
  - The AppHost's fixed date (2026-12-01) is the integration stack's too, so the fixture sets nothing of its own

**Checkpoint**: User Stories 1 and 2 both work on their own

---

## Phase 5: User Story 3 - See the state of the site at a glance (Priority: P3)

**Goal**: Administrators see per-site counts and the top ten sections and owners in the health check; operators get per-site counts daily, with no names.

**Independent Test**: On the seeded site with a mix of findings, the summary's counts and top-ten lists match the seeded state; triggering the scheduled job records the same counts as metrics with no owner names.

### Tests for User Story 3 (summary, PR 3)

- [x] T036 [P] [US3] Rewrite tests/UmbracoSample.Flagship.Tests/Governance/GovernanceReportTests.cs for the new output: one status per finding with its count and result type, the two top-ten statuses, errors, success and "nothing to check", every status prefixed by the site name, names HTML-encoded, the link to `/umbraco/governance/pages.csv` (research R13); at most twenty names per site (SC-007)
  - The link to `/umbraco/governance/pages.csv` moves to PR 4 with the endpoint, so no release links to an address that does not exist yet
  - PR 4: each site's statuses end with one Info status whose message holds the link (see T041)
- [x] T037 [P] [US3] Write integration tests in tests/UmbracoSample.Integration.Tests/Governance/SummaryTests.cs for spec US3 scenarios 1 to 6: counts and top-ten lists against the seeded state, success when every page is owned and current, drafts not counted (FR-018), the multi-site host's summary per site under each site's name; and the spec's rendering state of a site where nothing is set (a fresh site with no owners or cycles: every page counted as ownerless, every due date a first due date)
  - The state of a site where nothing is set is shown in parts: the home page with no owner on the real stack (InheritanceTests), and every page ownerless with first due dates in SiteSummaryTests and GovernanceReportTests
- [x] T038 [P] [US3] Write an integration test in tests/UmbracoSample.Integration.Tests/Governance/SummaryAccessTests.cs for spec US3 scenario 7: a site editor (Content, no Settings) gets 403 from the health check's Management API endpoints and no owner name
  - In SummaryTests.cs, through the multi-site host's test editor (Content, no Settings), rather than a separate file

### Implementation for User Story 3 (summary, PR 3)

- [x] T039 [US3] Rewrite src/UmbracoSample.Governance/GovernanceReport.cs to render data-model.md *Site summary* per site as health check statuses (FR-014, FR-017; research R13)
- [x] T040 [US3] Rewrite src/UmbracoSample.Governance/ContentGovernanceHealthCheck.cs to use the evaluator, keeping its id, name and group; it no longer reads `reviewDate` or loads pages through the content service; delete src/UmbracoSample.Domain/Governance/PageReview.cs and tests/UmbracoSample.Domain.Tests/Governance/PageReviewTests.cs, which nothing then uses (carried over from T013)
- [x] T041 [US3] Check in the back office how 17.9.0 renders a status's `ReadMoreLink`; if it is not a link, write the address into the message text instead (research R13), and record which in tests/UmbracoSample.Flagship.Tests/Governance/GovernanceReportTests.cs
  - Moves to PR 4 with the link (see T036)
  - PR 4: the ReadMoreLink renders as a button labelled only "Read more", so the address is in the message. In the back office, the router cancels a click on a plain same-origin link and changes only its own address; a link with `target="_blank"` reaches the browser. The message's link has it, and GovernanceReportTests records both

### Documentation for the summary pull request (PR 3)

- [x] T042 [P] [US1] Update docs/editors.md, "Page ownership and review dates": owner and cycle inherited from the section, the folder for person pages, Last reviewed and how to mark a page reviewed, the publish warning, the old field marked as no longer used and to be removed, and that the summary is in Settings for administrators
- [x] T043 [P] [US3] Update docs/traceability.md: GOV-02 to met with the integration tests as evidence; GOV-03 stays partly, with on-demand findings and the old review date retired
- [x] T044 [US3] Run quickstart.md checks 1 to 3 on a local stack and note the result in the pull request
  - Checks 1 and 3 passed in full, and check 2 steps 1 to 3 in the back office (4 and 5 are proven by PublishWarningTests); the way to the list in check 3 comes with the list in PR 4. The check's description read as a pass above its findings, so it now says what the check checks
- [ ] T045 [US3] Run `make validate` and `make test-integration`; open the pull request linking the spec, listing clauses and framework IDs with evidence, and get a review in a separate context (ES-028)
- [ ] T046 [US3] Close any gap the review finds or record it in docs/engineering-conformance.yml (ES-038)
- [ ] T047 [US3] Owner check of the seeded summary on dev after CD deploys PR 3 (quickstart.md check 3), noted in the pull request
  - Steps 1 and 2 passed on dev on 2026-12-14, apart from step 2's way to the list, run by the owner after CD deployed #178 (CI run 49387624721, head c3771a6); the result is recorded in #181, because #178 had merged
  - Step 2's way to the list and step 3 are checked on dev after #181 deploys; PR 5 ticks T047 once the owner has checked them

---

## Phase 6: User Story 4 - Work from a list of my pages (Priority: P4)

**Goal**: A signed-in editor downloads the list of their sites' published pages from a fixed address and filters it by owner or section.

**Independent Test**: Signed in as an editor, download the list for the seeded site, open it in a spreadsheet and filter by one owner: the rows match the pages that owner owns, directly or by inheritance.

### Tests for User Story 4

- [x] T048 [P] [US4] Write CSV tests in tests/UmbracoSample.Domain.Tests/Governance/GovernanceCsvTests.cs: any generated row round-trips through a small RFC 4180 reader written in the test project (no new package), a guarded cell coming back as the original string behind one leading apostrophe; no cell starts with `=`, `+`, `-`, `@`, tab or CR without the apostrophe; quoting and doubled quotes; heading row only for no pages; byte-order mark and CRLF (contracts/governance-export.md, "Encoding rules"; spec US4 scenario 6)
  - The RFC 4180 reader is tests/Shared/Rfc4180.cs, linked into the Domain and integration test projects, so both read the file the same way; the writer returns text and leaves the encoding to the endpoint, because the Domain project may not use System.IO (ArchitectureTests)
- [x] T049 [P] [US4] Write export authorization unit tests in tests/UmbracoSample.Flagship.Tests/Governance/ExportAuthorizationTests.cs: user missing, disabled, locked out, or without Content is refused; a ticket issued more than half the time-out ago, or before the user's last password change, is refused; scope from start nodes, all sites for the content root, two sites for a user in two groups, a start node set on the user rather than a group, a group with no start node beside one with a start node (data-model.md *Export scope*; contracts/governance-export.md, "Authentication and authorization")
  - Also: a ticket the cookie handler would renew now (older than what it has left) is refused even within half the time-out, and a password change in the same second as the ticket's issue is not a change after it, because the cookie keeps its issue time in whole seconds; found by T050, where every new user's first download was refused. GovernanceExportEndpointTests runs the real cookie handler and shows a refused stale cookie is signed out, not renewed (see T054)
  - Replaced on 2026-12-14 by ADR 0034 (see T053): the tests now accept a ticket for the whole time-out, refuse an expired one, refuse one issued at or before the user's last sign-out (also in the same second), and refuse every ticket of a user whose sign-out time cannot be read; SignOutRecordTests cover the record
- [x] T050 [P] [US4] Write integration tests in tests/UmbracoSample.Integration.Tests/Governance/ExportTests.cs, signing in through the back office's own flow to get the exposed cookie: anonymous 401, also with a browser's `Accept: text/html` header, never a redirect (SC-006); a site editor without Settings gets 200 with the headers of contracts/governance-export.md and only their site's rows on the multi-site host (spec US4 scenarios 1, 2, 5 and 7; FR-016, FR-023); a user without Content gets 403 (scenario 4); a user disabled after signing in, with a live cookie, gets 403 (research R2); no owner cell contains `@` (scenario 3, FR-017); an inherited row names its source (scenario 2); an audit entry is written and the log has no user (ES-025, ES-026)
  - A deleted user cannot be tested on the stack, because Umbraco refuses to delete a user who has signed in; it is proven by the unit test `A_user_that_does_not_exist_is_403` (T049). The response's content security policy is the back-office policy every `/umbraco` path gets, which is "the site's security headers, as on every response". The site's log lines are read from its console, where Serilog writes them; its spans are read from the stub's OTLP sink. A new page's first due date is checked through the Due column here (from T031)
- [x] T051 [P] [US4] Write an integration test in tests/UmbracoSample.Integration.Tests/Governance/ExportFilterTests.cs for SC-003: filtering the downloaded rows by one seeded owner gives exactly the pages that owner owns, directly or through a section or folder

### Implementation for User Story 4

- [x] T052 [US4] Implement the CSV writer in src/UmbracoSample.Domain/Governance/GovernanceCsv.cs (FR-015; data-model.md *Page row*; contracts/governance-export.md, "Response (200)")
- [x] T053 [US4] Implement the export authorization in src/UmbracoSample.Governance/ExportAuthorization.cs: check the ticket's issue time against half of `Umbraco:CMS:Global:TimeOut` and the user's last password change, load the user by the cookie's id, check state and the Content section from the user's groups, and compute the scope from Umbraco's `CalculateContentStartNodeIds`, which combines the user's and the groups' start nodes (data-model.md *Export scope*; research R2; contracts/governance-export.md, "Authentication and authorization")
  - Departs from contracts/governance-export.md's "issued more than half of `TimeOut` ago" and "authenticates the scheme", and from research R2, by ADR 0034, the owner's choice on 2026-12-14 (DEV-030, see T057): a ticket is accepted until it expires, no older than the whole time-out; the list reads the ticket from the exposed cookie with the scheme's own cookie manager and data protection instead of authenticating the scheme, so nothing on its request renews the cookie, at any spelling of the address; a ticket issued, in whole seconds, at or before the user's last back-office sign-out is refused (401); and a refused cookie is no longer signed out, since signing it out would record a sign-out. `SignOutRecord` keeps each user's last sign-out time in Umbraco's key-value store, recorded when the exposed scheme is signed out, as Umbraco does on every token revocation, and on `UserLogoutSuccessNotification`, which names no user once the back-office sign-in cookie has expired. No new dependency. The independent review of this change found the first version's path check missed `pages.csv/` and its notification-only record missed a sign-out more than a time-out after signing in; both fixed, with tests that fail without the fix. The second independent review found that Umbraco signs the scheme out on every answer from the revocation endpoint, so a GET from another site's link recorded a sign-out (reproduced by an integration test before the fix): a sign-out is now recorded only from a form post with a cookie the list would accept on its age, and a write that fails is logged as an error rather than failing the sign-out; each with a test seen failing without it
- [x] T054 [US4] Implement the endpoint `GET /umbraco/governance/pages.csv` in src/UmbracoSample.Governance/GovernanceExportEndpoint.cs calling `AuthenticateAsync` for the `UmbracoBackOfficeExposed` scheme and writing 401 or 403 itself with no challenge, stopping on `RequestAborted` or after 30 seconds (contracts/governance-export.md, "Limits"; ES-026, ES-043), the evaluator, the CSV writer, the headers of contracts/governance-export.md, one audit entry through Umbraco's audit service and one log line without the user; register it in src/UmbracoSample.Governance/GovernanceComposer.cs
  - Departs from contracts/governance-export.md's "one audit entry": one entry per site in the file, on that site's home page, because 17.9.0 shows and serves audit entries only per document, so an entry on the content root could not be read in the back office or through the Management API. A file with no pages writes one entry on the content root. A refusal for a stale ticket or a password change also signs the cookie out: the cookie handler renews a sliding ticket in the response to any request, a 401 included, so without the sign-out a copied cookie past half the time-out would come back renewed for the full time-out (shown by GovernanceExportEndpointTests); since ADR 0034 the list reads the ticket without the cookie handler, so nothing renews it and a refused cookie is left alone (see T053)
  - GovernanceExportEndpointTests also drive the stop path over an empty tree: the deadline with a browser that stops reading, a browser gone before the write, and a write failing with an IOException are each cut short, logged and never audited, against a control that is. The deadline test failed first: the StreamWriter flushed again without the stop token when disposed, so the list waited on a browser that had stopped reading; the endpoint now writes to the response's PipeWriter, every flush with the token. A flush that reports the response completed also stops the list, because Kestrel completes the response as soon as the client drops and cancels `RequestAborted` only later; without that, a cut-short list could be audited as sent (found by the second review). Anonymous refusals are logged at Debug, so scanners cannot fill the log (ES-048); other refusals stay at Information. The user check reads the approval and lock-out flags rather than `UserState`, which reports an unapproved user with an invitation and no recorded sign-in as Invited
- [x] T055 [US4] Add an anonymous request to the export to scripts/smoke.sh, expecting 401 (ES-030), with its case in scripts/test/
  - scripts/test/smoke.test.mjs runs the script against a fake site that passes every other check: an empty 401 passes; a 200, a redirect, a 401 with a body and a 403 fail
- [x] T056 [P] [US4] Update docs/editors.md with the list's address, that the back office must be open, the columns, and how to filter by owner or section
- [x] T057 [US4] Run quickstart.md check 4 in a browser on a local stack and note the result in the pull request
  - Run on the integration fixture's stack, held open, with a throwaway editor (Content, no Settings) and a throwaway admin, each with a generated password and disabled afterwards, because the owner's admin password is never used. All six steps passed; the pull request gives the results
  - Found and fixed on the way: the back office's router cancels a click on a plain link, so the summary's link opens in a new tab (T041); and the 17.9.0 history shows a Custom entry's parameters, not its comment, so the download's entry read "null" until the endpoint passed its text as both
  - **Found in review and reproduced in a browser, settled by the owner on 2026-12-14 (ADR 0034):** research R2 and ADR 0033 say an open back office always passes, because it gets a new access token every quarter of the time-out. In 17.9.0 it asks for one only on its first API call after the last one expired (unless `Umbraco:CMS:Security:KeepUserLoggedIn` is on), and an idle back office calls nothing. An editor signed in at 20:39:58 whose open back office then sat idle got the list at 20:40:10 and a 401 at 20:51:18, while the back office still showed them signed in; one click in the content tree refreshed the token and the list came back. So US4 scenario 7 ("while signed in") does not hold for an editor idle for more than half the time-out, and possibly from a quarter. The guide, the code comment and threat model T18 now say what happens; recorded as gap DEV-030 in the ledger with the options. The owner chose ADR 0034 (see T053), which closes DEV-030
  - Rerun under ADR 0034 in a browser, on the fixture's stack held open, with a throwaway editor (generated password, disabled afterwards) in a private window, on the build that reads the ticket without the cookie handler: the back office made its last API call at 06:14:24 UTC on 2026-12-15, and the list answered 200 at 06:14:26 and again at 06:26:54, 12.5 minutes later with no call between; signing out through the user menu then took the browser to the sign-in page, and the list answered 401. The second review's changes after that run touch only how a sign-out is recorded; ExportTests checks them on the final build
- [x] T058 [US4] Run `make validate` and `make test-integration`; open the pull request with review in a separate context (ES-028)
  - Both pass on the final commit (`make test-integration` 424/424 on a fresh Release build); pull request #181, reviewed four times in separate contexts, twice before and twice after the owner chose ADR 0034. Its merge waits for the owner to re-confirm the residuals those last reviews found (threat model 0002, section 5)
  - #181 merged on 2026-12-15 with those four residuals still marked; the owner re-confirmed them on 2026-12-18 in PR #212 (ADR 0034, threat model 0002, section 5)

**Checkpoint**: All four stories work on their own

---

## Phase 7: User Story 3 continued - The scheduled check for operator monitoring (PR 5)

**Goal**: Per-site counts and governance errors are recorded daily, with no owner names, and an alert fires on errors or when the counts stop (FR-021; spec US3 scenarios 8 and 9; SC-010).

### Tests

- [ ] T059 [P] [US3] Write unit tests in tests/UmbracoSample.Flagship.Tests/Governance/GovernanceCheckJobTests.cs with a hand-written fake `TimeProvider` like tests/UmbracoSample.Leads.Tests/TestTime.cs (no new package): gauge values for given rows; `start_date_unset` gives the error and no due-date counts; a failed run keeps the previous values and logs an error; a run cancelled by shutdown keeps the previous values and logs no error (ES-046); values older than 25 hours stop being reported (contracts/governance-signal.md)
- [ ] T060 [P] [US3] Write an integration test in tests/UmbracoSample.Integration.Tests/Governance/ScheduledSignalTests.cs: the fixture points both hosts' OTLP exporter at the MAP stub's sink with a short metric export interval and sets `Governance__Check__FirstRunDelay` to a few seconds in tests/UmbracoSample.Integration.Tests/SiteFixture.cs; the test waits for the per-site log line, compares its counts with the seeded state, finds `governance.pages` in the sink, and searches the sink for `@`, each seeded owner's user name and id and each seeded page name, and finds none (SC-010; ES-025; contracts/governance-signal.md, "Tests that hold this contract")
- [ ] T061 [P] [US3] Write infrastructure mock tests in infra/UmbracoSample.Infra.Tests/SiteInfrastructureTests.cs: with `uptimeTest` on, the governance alert rule exists, targets the action group and names both instruments; with it off, no rule (research R11)

### Implementation

- [ ] T062 [US3] Implement the meter in src/UmbracoSample.Governance/GovernanceMetrics.cs with the two observable gauges of contracts/governance-signal.md
- [ ] T063 [US3] Implement the recurring job in src/UmbracoSample.Governance/GovernanceCheckJob.cs: every 24 hours, first-run delay from `Governance:Check:FirstRunDelay` (default three minutes), default server roles, a two-minute deadline, stopping without an error on shutdown, the evaluator, the meter and the log lines of contracts/governance-signal.md (FR-021); register it in src/UmbracoSample.Governance/GovernanceComposer.cs (ES-043, ES-046)
- [ ] T064 [US3] Add the `UmbracoSample.Governance` meter to the metrics pipeline in src/UmbracoSample.ServiceDefaults/Extensions.cs
- [ ] T065 [US3] Declare the alert rule beside the uptime alert in infra/UmbracoSample.Infra/SiteInfrastructure.cs, confirming the resource type in the pinned Pulumi Azure Native provider (research R11)
- [ ] T066 [US3] Update docs/architecture.md where it shows the alerts
- [ ] T067 [P] [US3] Write the 1,500-page scale test in tests/UmbracoSample.Integration.Tests/Governance/ScaleTests.cs (`Category=Scale`): its own database, about 1,500 synthetic pages in sections, with owners on the home page and a few dozen sections and folders only; no page is counted as ownerless (SC-001), and the summary and the export each finish in under 10 seconds (SC-004; research R15)
- [ ] T068 [US3] Add `make test-scale` to Makefile (if the safe schema evolution feature has not), list it in CLAUDE.md's command table, and run it in its own job in .github/workflows/mutation.yml
- [ ] T069 [US3] Run quickstart.md check 5 on dev after CD deploys PR 5 and note the result in the pull request
- [ ] T070 [US3] Run `make validate`, `make test-integration`, `make infra-test` and `make test-scale`; open the pull request with review in a separate context (ES-028)

---

## Phase 8: Polish (Evidence and Handoff, every pull request)

**Purpose**: The lasting documents and the definition of done (ES-037)

- [ ] T071 [P] Keep docs/traceability.md and docs/engineering-conformance.yml current in each pull request: a status changes only with evidence, and, in the export's pull request (PR 4), add the governance export to DEV-020's actions (confirmed by the owner in T005)
  - PR 4: DEV-020 names the governance list's downloads; GOV-03 stays partly, with the list's tests as evidence
- [ ] T072 [P] Keep specs/20261206-234234-page-owner-review-cycle/research.md's implementation-time checks honest: when a check (R4, R7, R10, R11, R13) is settled, say so in the pull request that settles it, without editing the spec
  - PR 4 settles R13's open point: 17.9.0 renders `ReadMoreLink` as a button, so the address is a link in the message text, opening in a new tab (T041). It also refines R2: the issue time is compared at whole seconds, and the audit goes on each site's home page with its text in the entry's parameters; and ADR 0034 replaces R2's half-time-out rule (see T053)
- [ ] T073 Re-approve visual baselines with `make e2e-update-snapshots` only if a public page changes, which this feature should not do (spec, "Any change to what visitors see" is out of scope)
  - PR 4: not needed, no public page changed
- [x] T074 Run `make e2e` in PR 3 and PR 4 to show public pages are unchanged
  - PR 4: 570 passed, 33 skipped, no baseline changed
- [ ] T075 In each pull request, link the spec, give the reviewer the spec with the diff, and check the change against the acceptance scenarios it covers
  - PR 4 (#181): done; its table maps US4's scenarios to tests; scenario 7 holds for an idle back office under ADR 0034

---

## Phase 9: Retiring Review date (FR-022, PR 6, a contraction release of its own)

**Purpose**: Remove the old field after a release in which nothing uses it, under ADR 0031.
Starts only when PR 3 is in an earlier release (production, or `pre-production` while no `prod/*` tag exists) and the ADR 0031 declaration list and fast checks exist (specs/20261211-095656-safe-schema-evolution, T006 to T027); if they do not, this phase waits.

- [ ] T076 Write an integration test in tests/UmbracoSample.Integration.Tests/Governance/ReviewDateRemovalTests.cs: after the removal, every page keeps its owner, cycle and last-reviewed values, and the editor no longer offers Review date (spec US1 scenario 10, SC-008)
- [ ] T077 Under `make schema`, remove `reviewDate` (FR-022) from `contentGovernance` and commit the exported file in src/UmbracoSample.Schema/uSync/Root/ContentTypes/contentgovernance.config
- [ ] T078 Add the contraction to the shared schema's declaration list, naming the earlier release, as ADR 0031 requires
- [ ] T079 Remove `reviewDate` from scripts/sample-content.mjs and scripts/multisite-content.mjs and regenerate the hosts' content files
- [ ] T080 Remove `reviewDate` from tests/UmbracoSample.Flagship.Tests/Governance/GovernanceSchemaTests.cs and tests/UmbracoSample.Repository.Tests/GovernancePolicyTests.cs, and the "no longer used" paragraph from docs/editors.md
- [ ] T081 Set specs/20261206-234234-page-owner-review-cycle/spec.md to Implemented with the pull request numbers, and update docs/traceability.md (ARC-03 evidence)
- [ ] T082 Run `make validate` and `make test-integration`; open the pull request, containing only this contraction, with review in a separate context (ES-028)

---

## Test map

Every acceptance scenario and success criterion, and the task that tests it.

| Spec item | Task |
|---|---|
| US1 scenarios 1 to 6, 8, 9 | T025 (and T008 for the rule) |
| US1 scenario 7 | T017 (schema), quickstart.md check 1 |
| US1 scenario 10 | T076 |
| US1 scenarios 11, 12 | T027, T028 |
| US2 scenarios 1, 3, 5, 6 | T031 (and T010, T012 for the rules) |
| US2 scenario 2 | T010 |
| US2 scenario 4 | T010 (spread), T033 (stability) |
| US2 scenario 7 | T032 |
| US3 scenarios 1 to 6 | T036, T037 |
| US3 scenario 7 | T038 |
| US3 scenarios 8, 9 | T059, T060 |
| US4 scenarios 1 to 7 | T048, T049, T050 |
| Edge cases: start date in the past, future last-reviewed, no content, unpublished parent, folder with no pages | T010, T012, T036, T026, T022 |
| SC-001 | T025 (section owners leave no page ownerless), T067 (at 1,500 pages) |
| SC-002 | T010 |
| SC-003 | T051 |
| SC-004 | T067 |
| SC-005 | T025 |
| SC-006 | T050 |
| SC-007 | T036 |
| SC-008 | T076 |
| SC-009 | T027 |
| SC-010 | T060 |

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: T005, the owner's approval, blocks everything else
- **Foundational (Phase 2)**: Domain tasks (T006 to T015) depend on Phase 1; schema, reader and settings (T016 to T024) depend on the Domain tasks
- **US1, US2, US3 summary (Phases 3 to 5)**: depend on Phase 2 and ship together in PR 3, because the old check must stop reading Review date in the release that adds the new fields (FR-007)
- **US4 (Phase 6)**: depends on PR 3 (the evaluator and the link in the summary)
- **Scheduled check (Phase 7)**: depends on PR 3; independent of US4
- **Polish (Phase 8)**: in every pull request
- **Retirement (Phase 9)**: depends on PR 3 being in an earlier release and on the ADR 0031 checks

### Within Each User Story

- Tests are written with the story; where the story is built test-first, the failure is seen before the implementation (ES-008)
- Schema before the reader, the reader before the outlets, outlets before seed content
- A story is complete, with its tests green, before the next pull request starts

### Parallel Opportunities

- T006, T008, T010, T012 and T014 are separate test files and can be written in parallel
- T017, T018 and T021 touch different files from T016 and each other
- Within US1: T025 to T028; within US4: T048 to T051; within Phase 7: T059 to T061 and T067
- PR 4 (US4) and PR 5 (scheduled check) can be built in parallel after PR 3
- A schema change is never parallel: it is made in one place, under `make schema`

### Parallel Example: User Story 4

```text
T048 GovernanceCsvTests.cs (Domain)     | T049 ExportAuthorizationTests.cs (unit)
T050 ExportTests.cs (integration)       | T051 ExportFilterTests.cs (integration)
then T052 → T053 → T054 in order
```

---

## Implementation Strategy

1. Phase 1 ends with the owner's approval (T005); nothing is built before it
2. PR 2 delivers the Domain rules alone, with properties and mutation testing
3. PR 3 is the MVP: the fields, inheritance, due dates, the summary and the publish warning, with Review date unused from that release
4. PR 4 adds the list; PR 5 adds the scheduled signal and the scale test
5. PR 6 removes Review date in a contraction release of its own and completes the feature

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps a task to its user story for traceability
- Commit after each task or logical group
- A task that needs a rule waived stops: record the ledger entry and ask the owner (constitution, principle III)
