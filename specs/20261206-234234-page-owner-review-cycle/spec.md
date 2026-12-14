# Feature Specification: Page owner and review cycle, inherited down the tree

**Feature Directory**: `specs/20261206-234234-page-owner-review-cycle`

**Created**: 2026-12-06

**Status**: Approved

<!--
  Status is one of: Draft, Approved, Implemented.
  The owner approves a spec before implementation starts (CLAUDE.md, "Spec-driven features").
  On approval, record it under "Owner approval" at the end and set the status to Approved.
-->

**Input**: User description: "Content governance at scale: every page has an effective content owner and review cycle inherited from the nearest ancestor that sets them, a computed due date (last reviewed plus cycle, with first due dates spread across the first cycle), findings for ownerless, overdue and due-soon pages, a health check that summarises findings by section and owner, and a full list editors can export and filter. This implements the accepted revision of ADR 0018 (docs/adr/ADR-0018-page-owner-and-review-date.md) and replaces the first version (one owner and one fixed review date per page). docs/plan.md item 6 also lists a default cycle per document type, scheduled flagging and enforcement at publish, which the ADR does not decide."

**Tests**: Requested for every user story (constitution, principle IV).

This spec turns the accepted revision of [ADR 0018](../../docs/adr/ADR-0018-page-owner-and-review-date.md) into stories and acceptance scenarios. The ADR holds the decision and its reasons; where the two differ, the ADR wins unless the owner decides to amend it before any code. Three points the ADR left open were answered by the owner on 2026-12-12 (see Clarifications and FR-019 to FR-021): FR-019 keeps the ADR's single 12-month default, while FR-020 (publish warning) and FR-021 (scheduled counts for monitoring) extend the ADR and are recorded by amending ADR 0018 before any code.

One point has changed since ADR 0018 was accepted. It says the old review date is removed together with the code. [ADR 0031](../../docs/adr/ADR-0031-schema-changes-under-the-startup-import.md), accepted on 2026-12-11, does not allow a removal in the release that adds new fields. This spec follows ADR 0031: the old date stops being used first and is removed in a later step of its own (FR-007, FR-022). ADR 0018 is amended to say so before any code, with the owner's confirmation.

Terms used below:

- **Page**: content a visitor can open. A site's settings and other content with no page of its own are not pages.
- **Section**: an item directly under a site's home page, together with everything beneath it. It is usually a page. It can also be a folder that holds pages, such as the folder the person pages sit in.
- **Effective owner** and **effective cycle**: the value that applies to a page, whether it is set on the page or comes from a page or folder above it.
- **Finding**: a reason a page needs attention: it has no owner, it is overdue, or it is due soon.
- **Overdue**: the due date is before today. **Due soon**: the due date is today or one of the 30 days after it. A page is never both.

## Clarifications

### Session 2026-12-12

- Q: Should the default review cycle be one 12-month default for every page or differ by kind of page (FR-019)? → A: One default of 12 months for every page, matching ADR 0018; sections already set and inherit their own cycle.
- Q: What should happen when an editor publishes a page with no effective owner (FR-020)? → A: Allow publishing and warn the editor as they publish. ADR 0018 is amended to record this before any code.
- Q: When should findings be produced (FR-021)? → A: On demand and on a schedule, recording per-site counts (with no owner names) where operator monitoring can alert on them, with no message to owners. ADR 0018 is amended to record this before any code.

### Session 2026-12-13 (planning, PR #174)

- Q: Umbraco 17 runs Publish with descendants in the background and scheduled publishing with no editor present, so a warning cannot reach an editor on those paths (plan research R10). How should FR-020 treat them? → A: The warning covers publishing one page; pages published with descendants or on a schedule are found by the summary, the list and the scheduled check. FR-020 and SC-009 are amended to say so.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Name an owner once for a whole section (Priority: P1)

An editor responsible for a section sets a content owner and a review cycle on the section's top page, or on its folder where the section is a folder. Every page beneath it takes those values unless the page sets its own. On a site of about 1,500 pages, a few dozen section pages then cover the whole site, and a reorganisation needs no page-by-page edits.

**Why this priority**: Without inheritance nothing else is usable. Setting an owner by hand on every page does not happen at this size, and a site that starts with every page flagged stays that way.

**Independent Test**: On the seeded site, set an owner on one section page and leave its child pages empty. The governance summary counts none of that section's pages as ownerless, and a child page that names a different owner keeps its own.

**Acceptance Scenarios**:

1. **Given** a section page with an owner and child pages with none, **When** the governance summary is produced, **Then** every child page has that owner as its effective owner and none is counted as ownerless.
2. **Given** a child page that sets its own owner, **When** the summary is produced, **Then** that page's effective owner is its own, and pages beneath it take that owner in turn.
3. **Given** a page of any type with no review cycle on itself or on any page or folder above it, **When** its due date is worked out, **Then** the single default cycle of 12 months applies and no finding is raised for the missing cycle.
4. **Given** a home page with no owner, **When** the summary is produced, **Then** it reports an error for that site, and every page with no owner between itself and the home page is counted as ownerless.
5. **Given** an owner whose account has been disabled or deleted, **When** the summary is produced, **Then** every page that had that person as its effective owner is counted as ownerless, and none of them falls back to an owner further up the tree.
6. **Given** a page moved from one section to another, **When** the summary is next produced, **Then** the page takes its owner and cycle from its new place in the tree.
7. **Given** a page of any type, **When** an editor opens it after the new fields arrive, **Then** it offers the content owner, the review cycle and the last-reviewed date, and the old review date is still there, marked as no longer used.
8. **Given** a folder that holds pages, with an owner and a cycle set on the folder, **When** the summary is produced, **Then** the pages in it take those values, and the folder is named as their section.
9. **Given** a page that still holds an old review date, **When** its due date is worked out, **Then** the old date plays no part in it.
10. **Given** the later step that removes the old review date, **When** an editor opens a page after it, **Then** the old review date is gone and the three new fields and their values are unchanged.
11. **Given** a page with no effective owner (including one whose effective owner's account is disabled or deleted), **When** an editor publishes that page on its own, **Then** the page publishes and the back office warns the editor that the page has no effective owner; **and when** it is published with its parent's descendants or on a schedule, **Then** it publishes and is counted in the summary.
12. **Given** a page that has an active effective owner (on itself or inherited), **When** an editor publishes it, **Then** the page publishes with no missing-owner warning; **and given** a page with no effective owner saved as a draft, **When** an editor saves it, **Then** no missing-owner warning is shown.

---

### User Story 2 - A due date on every page without entering dates (Priority: P2)

A content owner never enters a due date. Each page's due date is its last-reviewed date plus its effective cycle. A page that has never been reviewed gets a first due date somewhere inside its first cycle, so the whole site does not fall due in the same week. When the owner has checked a page, they set the date they reviewed it and publish.

**Why this priority**: Owners need a date to work to, and a backlog that arrives all at once is not worked through. On a 12-month cycle about 30 pages should come due each week, not 1,500 in one.

**Independent Test**: With a governance start date set and no page reviewed, list the first due dates of the seeded pages: each falls inside its first cycle, the dates are spread across it, and a second run gives the same dates. Then mark one page reviewed and see its due date move to one cycle after that date.

**Acceptance Scenarios**:

1. **Given** a page last reviewed on a known date with a 6-month effective cycle, **When** its due date is worked out, **Then** it is six months after that date.
2. **Given** a page that has never been reviewed and was created before governance started, **When** its first due date is worked out, **Then** it falls within one cycle after the governance start date.
3. **Given** a page created after governance started, **When** its first due date is worked out, **Then** it falls within one cycle after the page was created.
4. **Given** many pages that have never been reviewed, **When** their first due dates are worked out, **Then** the dates are spread close to evenly across the cycle, and the same page always gets the same date.
5. **Given** a page whose due date is before today, **When** the summary is produced, **Then** the page is counted as overdue and not as due soon.
   **Given** a page whose due date is today or one of the 30 days after it, **Then** it is counted as due soon and not as overdue.
   **Given** a page due 31 days from today, **Then** it has neither finding.
6. **Given** an owner who sets the last-reviewed date on a page and publishes it, **When** the summary is next produced, **Then** the page's due date is one cycle after that date and it is no longer overdue or due soon.
7. **Given** an environment where the governance start date has not been set, **When** the summary is produced, **Then** it reports an error that says so, and no first due dates are worked out.

---

### User Story 3 - See the state of the site at a glance (Priority: P3)

An administrator who looks after content quality opens the governance summary in the back office and sees how many pages have each finding, which sections and which owners have the most, and a way to the full list. The summary stays readable when 1,400 pages share a finding, because it counts pages and never lists them one by one.

**Why this priority**: The summary shows whether governance is working and where to look first. It depends on the first two stories for its numbers.

**Independent Test**: On the seeded site with a mix of ownerless, overdue and due-soon pages, open the summary and compare its counts and its two top-ten lists with the known seeded state.

**Acceptance Scenarios**:

1. **Given** published pages with a mix of findings, **When** the summary is opened, **Then** it shows the number of pages for each finding: no owner, overdue, due soon.
2. **Given** more than ten sections with findings, **When** the summary is opened, **Then** it names the ten sections with the most findings and the ten owners with the most findings, each with its count.
3. **Given** a site where every page has an effective owner and none is overdue or due soon, **When** the summary is opened, **Then** it reports success.
4. **Given** any state of the site, **When** the summary is opened, **Then** it offers a way to the full list of pages.
5. **Given** a page that is not published, **When** the summary is produced, **Then** the page is not counted.
6. **Given** an instance that serves more than one site, **When** the summary is opened, **Then** it gives the counts and the two top-ten lists for each site separately, each under the site's name.
7. **Given** a back-office user with no access to the settings area, **When** they look for the summary, **Then** they cannot open it and see no owner names from it.
8. **Given** published pages with findings and nobody opening the summary or the list, **When** the scheduled check runs, **Then** the per-site counts for each finding (no owner, overdue, due soon) are recorded where operator monitoring can alert on them, with no owner names and no message sent to owners.
9. **Given** an environment where the governance start date has not been set, **When** the scheduled check runs, **Then** it records the configuration error for operator monitoring and records no due-date counts.

---

### User Story 4 - Work from a list of my pages (Priority: P4)

A content owner opens the full list at an address the editor guide gives, while signed in to the back office. They need no access to the settings area, where the summary lives. They open the download in a spreadsheet and filter it to their own name or their section. Each row shows where the owner came from, so a section owner can find every page they own only because it sits under their section.

**Why this priority**: The summary says how much there is to do; the list says which pages. Until owners are told by message, the list is how they find their work.

**Independent Test**: Signed in to the back office as an editor, download the list for the seeded site, open it in a spreadsheet and filter by one owner: the rows match the pages that owner is known to own, directly or by inheritance.

**Acceptance Scenarios**:

1. **Given** a signed-in back-office user with access to content, **When** they download the list, **Then** it holds one row for each published page with its name, address, section, effective owner, the page or folder the owner came from, review cycle, last-reviewed date, due date and findings.
2. **Given** a page whose owner is inherited, **When** it appears in the list, **Then** its row names the page or folder that set the owner.
3. **Given** any row in the list, **When** it names an owner, **Then** it gives the owner's name and never an email address.
4. **Given** someone who is not signed in to the back office, or a back-office user with no access to content, **When** they ask for the list, **Then** they are refused and receive no page data.
5. **Given** an instance that serves more than one site, **When** an editor of one site downloads the list, **Then** it holds only pages of the sites that editor may edit.
6. **Given** the downloaded list, **When** it is opened in a common spreadsheet program, **Then** each value sits in its own column and a cell that starts with a formula character is shown as text and not run.
7. **Given** an editor who can open content but not the settings area, **When** they open the list's address while signed in, **Then** they get the list for their sites.

---

### Edge Cases

- What happens when the governance start date is set in the past? Pages older than it can get a first due date that has already passed. That is intended: those pages are due.
- What does the editor see when a last-reviewed date is in the future? The page saves with no warning and the list shows the date as entered. For the due date it counts as today, so it cannot push a due date further than one cycle from now.
- What happens when a page under an unpublished parent is itself published? A visitor cannot open it, so it is not a page for this feature and is not counted or listed. The plan confirms whether the CMS lets this state arise at all.
- What happens when a site has no content yet? The summary reports that there is nothing to check, and the list is empty apart from its headings.
- What happens when owners review hundreds of pages on the same day? Their next due dates bunch together. The even spread applies only to a page's first cycle.
- What happens to the single review date that pages carry today? It stops being used when the new fields arrive and stays visible, marked as no longer used, until a later step removes it. Only synthetic seed content holds such dates, so no value is carried over.
- What happens to a folder that holds no pages, such as a folder of topics? It needs no owner and is never a section.

## Requirements *(mandatory)*

### Functional Requirements

Owner and cycle

- **FR-001**: An editor MUST be able to set, on any page, a content owner chosen from the back-office users, a review cycle of 3, 6, 12 or 24 months, and the date the page was last reviewed. All three are optional. On a folder that holds pages, an editor MUST be able to set the owner and the cycle.
- **FR-002**: The site MUST give every page an effective owner: the owner set on the page, otherwise the owner set on the nearest page or folder above it that has one.
- **FR-003**: The site MUST give every page an effective cycle in the same way, and MUST use a default of 12 months where no page or folder in that line sets one.
- **FR-004**: The site MUST record, for each effective owner and cycle, which page or folder it came from.
- **FR-005**: The site MUST treat an owner whose account is disabled or deleted as no owner, without falling back to an owner further up the tree.
- **FR-006**: The site MUST report an error while a site's home page has no owner.
- **FR-007**: From the release that adds the new fields, the site MUST NOT use the old review date for any due date, finding, summary or list. The old field MUST stay on every page type in that release, marked for editors as no longer used.
- **FR-022**: The old review date MUST be removed from every page type and from the seed content in a later step of its own, which follows the repository's rule for removing schema (ADR 0031) and leaves the new fields and their values untouched. That step completes this feature.

Due dates

- **FR-008**: The site MUST work out a page's due date as its last-reviewed date plus its effective cycle.
- **FR-009**: For a page that has never been reviewed, the site MUST work out a first due date that falls within one cycle after the later of the governance start date and the day the page was created.
- **FR-010**: First due dates MUST be spread close to evenly across the cycle, and the same page MUST always get the same first due date.
- **FR-011**: The governance start date MUST be set for each environment. While it is not set, the site MUST report an error and work out no first due dates.
- **FR-012**: An owner MUST be able to mark a page as reviewed by setting its last-reviewed date and publishing it.

Findings, summary and list

- **FR-013**: The site MUST raise these findings for published pages: no effective owner; overdue, when the due date is before today; and due soon, when the due date is today or one of the 30 days after it. A page MUST NOT be counted as both overdue and due soon.
- **FR-014**: The back office MUST show a summary with the number of pages for each finding, the ten sections and the ten owners with the most findings, and a way to the full list. On an instance with more than one site it MUST give these for each site separately. The summary MUST be open only to back-office users with access to the settings area.
- **FR-015**: The site MUST offer the full list as a download that opens in a spreadsheet, with one row for each published page: name, address, section, effective owner and the page or folder it came from, review cycle, last-reviewed date, due date and findings.
- **FR-016**: The list MUST be available only to a signed-in back-office user with access to content, and on an instance with more than one site it MUST hold only pages of the sites that user may edit.
- **FR-023**: A signed-in user with access to content but not to the settings area MUST be able to open the list at a fixed address, and the editor guide MUST give that address.
- **FR-017**: The summary and the list MUST name owners by name and MUST NOT show an email address.
- **FR-018**: The summary and the list MUST reflect what is published, not drafts.

Decided by the owner on 2026-12-12 (FR-020 and FR-021 extend ADR 0018, which is amended before any code):

- **FR-019**: The default review cycle MUST be a single 12-month default for every page type, applied whenever neither the page nor any page or folder above it sets a cycle (confirming FR-003 and ADR 0018; no per-type default).
- **FR-020**: When an editor publishes a single page with no effective owner (including one whose effective owner's account is disabled or deleted), the site MUST allow the publish and MUST warn the editor in the back office that the page has no effective owner. Saving a draft MUST NOT raise this warning. Publishing with descendants and scheduled publishing MUST succeed and need not warn, because Umbraco gives the editor no response on those paths; the pages they publish are found by the summary, the list and the scheduled check (amended by the owner on 2026-12-13).
- **FR-021**: In addition to running on demand for the summary and the list, the site MUST evaluate findings on a recurring schedule (on the scheduling server only, where server roles are separated) and record the per-site counts for each finding where operator monitoring can alert on them. Scheduled output MUST NOT contain owner names or email addresses, and MUST NOT send messages to owners.

### Content the Editor Manages

- **Content owner**: the person answerable for a page being correct and current. Chosen from the back-office users. Optional on every page; left empty, the page takes the owner from the nearest page or folder above that has one.
- **Review cycle**: how often the page is checked: 3, 6, 12 or 24 months. Optional; left empty, the page takes the cycle from above, or the default.
- **Last reviewed**: the date the owner last checked the page. Optional; left empty, the page is treated as never reviewed and gets a first due date. Pages only; a folder is not reviewed.
- **Review date** (being retired): the single date from the first version. Shown as no longer used until the later step removes it.

## CMS Considerations *(mandatory)*

### Editor Experience (ARC-01, CMP-04)

The three fields sit together in one governance group on every page type; a folder that holds pages has the owner and the cycle. Each has help text in plain language that says what happens when it is left empty, for example "Leave empty to use the owner of the section this page sits in." The review cycle is a choice of four values, so no editor types a number. Nothing is required, so an editor is never blocked from saving a draft or publishing by governance; publishing a page with no effective owner succeeds and warns the editor, while saving a draft shows no warning (FR-020). Until its removal step, the old review date stays in the group with help text that says it is no longer used and that the last-reviewed date replaces it. The editor guide gives the address of the list, because editors cannot open the settings area where the summary lives. The feature adds no component and no image, so alt text guidance is not affected.

### Rendering States (ARC-02, TST-05)

Not affected on the public site: no governance value is shown to a visitor. For the editor, the summary and the list each have three states that are tested: a site with no pages, a site where nothing is set (every page ownerless, every due date a first due date), and a site of about 1,500 pages with every finding present.

### Accessibility (CMP-01, TST-13)

Not affected on the public site. The summary appears in the back office's existing health-check screen and tells findings apart by words and counts, never by colour alone. The list is a plain table with a heading row, which screen readers and spreadsheet programs read as columns.

### Sites and Themes (ARC-05)

Both hosts get the feature, because every page type carries the governance fields. On an instance with more than one site, each site's home page is the top of its own tree: an owner set on one site never applies to another, the home-page error is reported per site, and an editor's list holds only their sites. The summary is for administrators, who may already see every site and every user's name; it reports each site separately. The governance start date is set per environment, not per site; a site added later is covered by the rule that a page's first cycle starts no earlier than the page was created. Themes are not affected.

### Scale (TST-14)

The design is for a site of about 1,500 pages. The backfill is a few dozen sections. On a 12-month cycle about 30 pages come due each week. The summary counts and never lists pages, so it reads the same at 15 pages and at 1,500. The list has one row for each page and must download in a time an editor will wait for at that size (SC-004). On an instance with many sites the same holds per site. Public page speed is not affected.

### URLs and Search (TST-08, TST-15, ARC-08)

Not affected: no public address is added or changed, and there is no change to redirects, metadata, structured data or the sitemap. The list is reached only after signing in to the back office and is never linked from the public site.

### Third Parties and Personal Data (TST-10, CMP-03, ARC-06)

No third party is added: no script, host, frame or tracker. The only personal data involved is the name of a back-office user chosen as an owner. That account already exists; nothing new about the person is stored. The list shows those names to signed-in back-office users and shows no email address. Scheduled finding counts record only numbers per site and never include owner names or email addresses (ES-025). The list is a new way to read who owns which page, so the threat model for the back office is extended before any code is written (constitution, principle V). No form is added and nothing is collected from visitors, so no Legal/Privacy approval of a new form applies.

## Framework Requirements Touched *(mandatory)*

| ID | How this feature affects it |
|---|---|
| GOV-02 | Every page has an effective owner and a due date once each site's home page has an owner, without anyone setting them page by page. Moves the requirement from "partly" towards "met"; the traceability page changes only when the evidence exists |
| GOV-03 | Ownerless, overdue and due-soon pages are worked out on demand for the summary and the list, and on a schedule as per-site counts (no owner names) for operator monitoring alerts (FR-021). While owners themselves are not told, the requirement stays "partly", as ADR 0018 says |
| TST-14 | The summary and the list are sized for about 1,500 pages; public pages and their budgets are untouched |
| ARC-03 | The content model changes in two steps: the new fields are added, and the old review date is removed later under the repository's rule for removing schema |
| CMP-03 | Not triggered: no new form and no personal data collected from visitors. Listed because owner names appear in the list |

## Success Criteria *(mandatory)*

- **SC-001**: On a site of about 1,500 pages, setting an owner on the home page and on each section (a few dozen pages and folders) leaves no page counted as ownerless.
- **SC-002**: For a set of 1,500 pages that have never been reviewed, on a 12-month cycle, no single week holds more than twice the average number of first due dates (about 29 a week), and the dates are identical on a second run. The criterion is measured on a set of that size, not on the seeded site, which is too small for a weekly average to mean anything.
- **SC-003**: An owner finds every page that is theirs, directly or by inheritance, in one download and one filter.
- **SC-004**: At about 1,500 pages, the summary opens and the list downloads in under 10 seconds each.
- **SC-005**: When an owner's account is disabled, all of their pages show as ownerless the next time the summary or the list is produced.
- **SC-006**: A person who is not signed in to the back office gets no page name, address or owner name from the list.
- **SC-007**: For one site, the summary fits on one screen whatever the number of pages with findings.
- **SC-008**: After the step that removes the old review date, no page has lost a content owner, a review cycle or a last-reviewed date.
- **SC-009**: Publishing a single page with no effective owner succeeds and shows a missing-owner warning to the editor, while publishing a page with an active effective owner (or saving a draft without one) shows no warning.
- **SC-010**: On a scheduled run with nobody opening the back office, operator monitoring receives the per-site counts for each finding, with zero owner names or email addresses in the emitted output.

## Assumptions

- ADR 0018's accepted revision is the source for every rule here that it decides. This spec adds acceptance scenarios, the multi-site behaviour and the three owner decisions from 2026-12-12 (FR-019, FR-020, FR-021).
- FR-020 (warning on publish with no effective owner) and FR-021 (scheduled per-site counts for operator monitoring) extend ADR 0018. ADR 0018 gets an amendment recording both owner decisions before any code, alongside the two-step retirement below.
- The cadence of the scheduled check and the monitoring signal it emits are chosen in the plan; the spec requires only that per-site counts are recorded on a schedule without owner names or email addresses.
- The old review date is retired in two steps, as ADR 0031 requires, and not with the code, as ADR 0018 says. ADR 0018 gets an amendment that says so before any code.
- A folder that holds pages can carry an owner and a cycle, so that pages such as person pages have a section. ADR 0018 puts the fields "on every page type" and does not mention folders.
- Editors reach the list by its address, given in the editor guide. No menu entry is added for it, because ADR 0018 chose to add no front-end code to the back office. The plan confirms that a signed-in editor's browser can open that address directly; if it cannot, that comes back to the owner before code.
- The summary is seen only by administrators, who can open the settings area. It names owners; the people who can see it can already see every back-office user.
- A day is a calendar day in UTC, as in the first version.
- On an instance with more than one site, the list is limited to the sites the signed-in user may edit. ADR 0018 was written before the multi-site host and says only "access to the Content section"; this follows the per-site editor groups of ADR 0027.
- A published page under an unpublished parent is not counted, because a visitor cannot open it. The first version counted it. The plan confirms whether this state can arise.
- A last-reviewed date in the future counts as today, and the editor gets no warning. ADR 0018 does not say.
- The summary and the list are in English, like the rest of the back-office additions.
- "Due soon" means due within the next 30 days, as the ADR says, and is not configurable.
- Only synthetic seed content exists, so retiring the single review date needs no carry-over of real dates.

## Out of Scope

- Telling owners by message which pages are due (the weekly digest). Deferred by the owner on 2026-11-26 in ADR 0018; choosing how it is delivered is a new decision.
- A one-click "mark reviewed" action in the back office. ADR 0018 leaves it until editors find the field awkward.
- A page of its own in the back office for the list. ADR 0018 chose the download.
- Carrying real review dates over from the first version. A site with real dates would need them converted when it takes the first step of the retirement (ADR 0018, amended item 3, decided by the owner on 2026-12-13); this repository has none.
- Any change to what visitors see.

## Owner Approval

- **Approved**: 2026-12-12, [PR #143](https://github.com/JDetmar/umbraco-sample/pull/143)
- The owner approved this spec in the authoring session on 2026-12-12, after answering FR-019 (A), FR-020 (B) and FR-021 (B); the approval covers the assumptions and the two-step retirement of the old review date under ADR 0031 (FR-007, FR-022).
- Recorded by the authoring agent at the owner's instruction; the agent did not approve it.
- **Amended**: 2026-12-13, [PR #174](https://github.com/JDetmar/umbraco-sample/pull/174): the owner narrowed FR-020 and SC-009 to publishing a single page (Clarifications, session 2026-12-13), and aligned the out-of-scope note on carrying review dates over with ADR 0018's amended item 3.
- Recorded by the planning agent at the owner's instruction; the agent did not approve it.
