# 0018. Page owner and review cycle, inherited down the tree

- Status: Accepted by the owner on 2026-11-26 (project thread), with the 12-month default cycle as written. Amended on 2026-11-26 after review (missing cycle uses the default, first due date from the later of start and creation date, unset start date is an error, no owner fallback), confirmed by the owner on 2026-11-26 (decision card in the project thread)
- Amendment of 2026-12-13 (below): **proposed, waiting for the owner's approval**. It records the owner's decisions of 2026-12-12 and one new decision the planning spike forced; nothing in it applies until the owner approves it
- Date: 2026-11-25; revised 2026-11-26 for a site of about 1,500 pages; amendment proposed 2026-12-13
- Decider: owner
- Clauses: ES-002, ES-019, ES-020, ES-023, ES-025, ES-047, ES-058; the amendment adds ES-014, ES-026, ES-030 and ES-046; framework GOV-02, GOV-03, ARC-03
- Spec: [specs/20261206-234234-page-owner-review-cycle](../../specs/20261206-234234-page-owner-review-cycle/spec.md)

## Context

Every page needs a named content owner and a review or expiry date (GOV-02, Must).
Pages that are ownerless or past review must be flagged automatically (GOV-03, Should).

The site has about 1,500 pages.
That number decides the design:

- On a 12-month cycle, about 125 pages come due each month, about 30 a week.
  Nobody tracks that from memory, so the owner and the due date are what make review happen at all.
- Setting an owner and a date by hand on 1,500 pages will not happen.
  A design that needs it starts with about 1,500 errors and stays there.
- If every page gets the same first date, all 1,500 fall due in the same week.
- A report that names 20 pages per finding is not a work list when 1,400 pages share the finding.
- A check that someone has to remember to open is not automatic.
  Owners need to be told which of their pages are due.

The first version of this ADR (one owner and one review date on each page, flagged by an on-demand health check, naming up to 20 pages) is built on `main`.
It is sound for a handful of pages but fails every point above, so this revision replaces it.

## Alternatives considered

**Where the owner and cycle come from**

- **Set on every page.** Simple, and what the first version does.
  At 1,500 pages the backfill never finishes, and a reorganisation means editing hundreds of pages.
- **Inherited from the nearest ancestor that sets them.** A few dozen section pages cover the site, and a page can still set its own.
  The effective value is no longer visible on the page itself, so the report must show where it came from.
  Chosen.

**What decides when a page is due**

- **A fixed review date on each page.** Needs a date on every page, and the backfill bunches them.
- **A review cycle plus a last-reviewed date.** The cycle is inherited like the owner, the page records when it was last reviewed, and the due date is computed.
  Chosen.
- **The last publish date as the last review.** Needs no new field, but a typo fix would count as a review.
  Rejected.

**How a page that has never been reviewed gets its first due date**

- **Today plus the cycle.** Every page falls due on the same day.
- **Spread across the first cycle by a stable hash of the page key.** Each page gets a fixed first due date somewhere in its first cycle, counted from the later of when governance starts and when the page was created, so on a 12-month cycle about 1/52 of those pages falls due each week, and the date does not move between runs.
  Chosen.

**Where the full list lives**

- **A custom back-office view.** The most usable, but Umbraco 17 back-office extensions are JavaScript, which adds a front-end build to the back office (the reason the first version used a health check).
- **A CSV export behind back-office authorization, linked from the health check.** Opens in a spreadsheet, filters by owner and section, and needs no back-office front-end code.
  Chosen.

**How owners are told**

- **Umbraco's health-check notifications.** Built in, but they send one summary to one address, not each owner's own pages.
- **A weekly digest per owner from a recurring background job.** Each owner gets only their due and overdue pages.
  Deferred: the owner decided on 2026-11-26 to send no email for now, because the site has no mail delivery and adding one needs a new service and either a package or a stored secret. Owners use the health check and the export until then.

## Decision

None of this is built yet.
`main` still has the first version: a fixed review date on each page, `PageReview.Assess`, and a `GovernanceReport` that names up to 20 pages per finding.
The sections below describe what replaces it.

**Schema.**
The `contentGovernance` composition, on every page type, has three optional properties in the Governance group:

- **Content owner**: a user picker, as before.
- **Review cycle**: a dropdown of 3, 6, 12 or 24 months.
- **Last reviewed**: a date the owner sets when they have checked the page.

The single **Review date** property is removed.
The home page is the root of inheritance; the health check reports an error while the home page has no owner.
A page with no cycle on itself or any ancestor uses the default cycle (12 months, below), so a missing cycle is never an error.

**Rules, in the domain (ES-020).**
`UmbracoSample.Domain.Governance` holds pure functions with no CMS types, property-tested (ES-002) with the clock passed in:

- **Effective owner and cycle**: the value on the page if set, otherwise the nearest ancestor's.
  The result records which page it came from.
- **Due date**: last reviewed plus the effective cycle.
  With no last-reviewed date, the first due date is the later of the governance start date and the page's creation date, plus a fraction of the cycle given by a stable hash of the page key.
  A page created after governance starts therefore gets its first due date inside its own first cycle, not one computed from a start date that preceded it.
  A start date set in the past can still give older pages a first due date that has already passed; that is intended, since those pages are then genuinely due.
  The start date is configuration, so each environment sets when the clock starts; while it is unset the health check reports an error and computes no first due dates.
- **Findings**: no effective owner; the owner's account is disabled or deleted (counted as no owner, because the page is effectively orphaned; the page does not fall back to an ancestor's owner, so the gap stays visible until someone is named); overdue; due within 30 days.

Properties the tests cover include:

- inheritance from the nearest ancestor that sets a value;
- the first due date always falls inside the first cycle after the later of the start date and the page's creation date;
- the spread of first due dates is close to uniform;
- the due date never changes between runs for the same input.

**Reading.**
The check walks the published content cache once, from the root down, passing the inherited owner and cycle to each child.
The walk visits each published page once, so its work is bounded by the size of the tree (ES-047).
It no longer loads pages through the content service.

**Reporting.**

- The health check, under Settings, Health Check, Content, reports counts per finding, the 10 sections and 10 owners with the most findings, and a link to the export.
- The export, `GET /umbraco/management/api/v1/governance/pages.csv`, needs a back-office user with access to the Content section.
  It returns one row per published page: name, URL, section, effective owner and where it came from, cycle, last reviewed, due date and findings.
  Owners appear by name, never by email address.

**Digest (deferred).**
Not built (owner decision, 2026-11-26). When it is, it runs weekly on the scheduling server only (ADR 0015), sends each active owner their overdue pages and those due in the next 30 days (at most 50, with a link to the export), sends ownerless pages to a governance contact per environment, and is off unless delivery is configured. Choosing the delivery channel and the contact is then a new decision.

**Data.**
The owner is a reference to a back-office user that Umbraco already stores.
Nothing new about the user is stored.

**Default cycle.**
12 months, accepted by the owner with this record.

**Before implementation.**
The export endpoint is a new authenticated route.
Threat model 0002 models the back office at the internet boundary (row 1, T6); the export adds an authenticated route behind it, so that model is extended rather than a new one started. The update covers authorization, what each row reveals, and that it lists names but no email addresses (ES-025), and comes before the code (ES-023).

## Consequences

- **GOV-02 is met by construction once the home page has an owner.**
  Every page then has an effective owner and a due date, and the backfill is a few dozen section pages, not 1,500.
- **GOV-03 stays partly met.**
  Once built, findings are computed automatically for the health check and export, but nobody is told unless they look: the digest is deferred.
  `docs/traceability.md` keeps GOV-03 as "partly" until owners are notified.
- An owner leaving shows up immediately: disabling their account makes all their pages ownerless in the next report.
- An inherited owner can surprise the people who own a section.
  The export shows where each owner came from, so a section owner can filter for everything they inherit.
- Removing **Review date** is a schema change.
  Only the synthetic seed content uses it today, so the change needs no data migration script: the uSync files and seed content change with the code.
  A site with real review dates would need them copied into **Last reviewed** (review date minus the page's effective cycle) before the property is removed.
- Marking a page as reviewed means setting **Last reviewed** and publishing.
  A one-click "mark reviewed" action would need back-office front-end code; revisit it if editors find the field awkward.
- The hash spread applies only to a page's first cycle.
  After that, due dates follow when each page was actually reviewed, so they stay spread unless editors review in large batches.
- The check is bounded by the tree size.
  At ten times the current site it is still one pass over the cache, but the export should be measured again before the site grows that much.

## Amended 2026-12-13 (proposed; owner decisions of 2026-12-12 and the export's address)

**Status of this section: proposed, waiting for the owner's approval.**
Items 1 to 4 record what the owner decided on 2026-12-12 in [PR #143](https://github.com/JDetmar/umbraco-sample/pull/143), when approving the [spec](../../specs/20261206-234234-page-owner-review-cycle/spec.md) (FR-020, FR-021, FR-007 and FR-022, and the assumption about folders); approving this section confirms that the record is right.
Item 5 is a new decision the planning spike forced, proposed here for the first time.
Where this section and the text above differ, this section wins once approved.
The plan, research and contracts behind it are in the spec's folder.

### 1. A warning when a page is published with no effective owner (FR-020)

**Context.** The decision above makes every field optional and enforces nothing at publish, so an ownerless page is found only when someone runs the health check.

**Alternatives.** Block the publish until an owner is set: stops editors on a site where most sections have no owner yet, and a backfill of a few dozen sections should not hold up content. Do nothing at publish: the gap is invisible to the person who can fix it.

**Decision.** Publishing a page with no effective owner, including one whose effective owner's account is disabled or deleted, succeeds, and the back office shows the editor a warning that names the page.
Saving a draft shows no warning.
The warning is a message added by a handler of Umbraco's published notification, which the back office already shows as a notification (research R10); it adds no back-office front-end code.

**Consequences.** Editors learn about a missing owner at the moment they can fix it.
Nothing is enforced: a page can still be published without an owner, and the health check still counts it.

### 2. A scheduled check with per-site counts for operator monitoring (FR-021)

**Context.** "A check that someone has to remember to open is not automatic" (Context, above), and the digest that would tell owners stays deferred.

**Alternatives.** Umbraco's scheduled health-check notifications: they send the whole summary, owner names included, to one address. Alert on every non-zero count: a real site always has pages due soon, so it would always fire.

**Decision.** In addition to running on demand for the health check and the list, the check runs once a day as an Umbraco recurring job, on the scheduling server only (ADR 0015).
It records, per site, the number of pages with each finding, and the two configuration errors (unset start date, home page without an owner), as OpenTelemetry metrics and log lines.
They reach Application Insights through the existing exporter.
They carry site keys, finding names and counts only: no owner name, email address, user id, page name or address (ES-025).
Nothing is sent to owners.
An alert rule, declared with the existing alert action group, fires on a configuration error or when the counts stop arriving; counts themselves are not alerted on (research R11).

**Consequences.** Operators see the trend and are told when governance itself is broken, without anyone opening the back office.
GOV-03 stays "partly": owners are still not told which pages are theirs.
A stack that scales to zero (dev) runs the job only while it is awake and has no action group, so it gets no governance alert.

### 3. Review date retired in two steps (FR-007, FR-022)

**Context.** The decision above removes the single Review date "with the code", in the same change that adds the new fields.
[ADR 0031](ADR-0031-schema-changes-under-the-startup-import.md), accepted on 2026-12-11, does not allow a removal in the release that adds new fields: a removal is a contraction, in a release of its own, after nothing uses the old field (ES-014).

**Decision.** This replaces "The single **Review date** property is removed" in the Decision and the matching consequence.

- **Step 1**, the release that adds Review cycle and Last reviewed: Review date stays on every page type, relabelled "Review date (no longer used)", with help text saying Last reviewed replaces it.
  No code reads it, and a policy test keeps it that way.
- **Step 2**, a later release: Review date is removed from the schema and the seed content as a declared contraction under ADR 0031, in a release that contains nothing else, leaving the new fields and their values untouched.
  It waits for the ADR 0031 checks to exist.

**Consequences.** Editors see an unused field for at least one release.
The removal costs one more release.
A site with real review dates would copy them into Last reviewed between the two steps; this repository has only empty synthetic values.

### 4. Folders that hold pages carry an owner and a cycle

**Context.** The Decision puts the fields "on every page type" and treats the home page as the root of inheritance.
Some sections are not pages: the person pages sit in a People folder (`peopleFolder`), which has no template.
Without fields there, every person page inherits from the home page, and the folder cannot be anyone's section.

**Alternatives.** Put the whole `contentGovernance` composition on the folder: it would offer Last reviewed, Hide from site search and Leave out of the sitemap, which mean nothing for a folder. Move Content owner to a new composition shared by pages and folders: moving a property off `contentGovernance` is a removal under ADR 0031 and deletes its values.

**Decision.** A small composition, `folderGovernance`, holds Content owner and Review cycle with the same aliases, and every folder type whose allowed children include a page type composes it (today `peopleFolder`).
A folder is never reviewed, so it has no Last reviewed.
Inheritance passes through folders like pages; a folder directly under the home page is a section; a folder that holds no pages (such as the topics folder) needs no owner and is never a section.
Policy tests on the schema files keep both compositions where they belong and stop a type from having both.

**Consequences.** Every page, including person pages, can have a section owner.
A new folder type that holds pages fails the policy test until it composes `folderGovernance`.

### 5. The export's address and how it authenticates (new; for the owner's decision)

**Context.** The Decision puts the export at `GET /umbraco/management/api/v1/governance/pages.csv`, behind the Management API's Content-section policy, and the spec requires that an editor without the Settings section can open it at a fixed address while signed in (FR-023).
The planning spike showed this cannot work (research R1).
Since Umbraco 17 the back office keeps its tokens in HTTP-only cookies and accepts them only with the header `Authorization: Bearer [redacted]` that its own JavaScript adds.
A browser that opens an address directly sends no such header, so a signed-in editor got 401 from an existing Management API address in a real browser.

**Alternatives.**

- Keep the Management API route and add a download button to the back office: needs back-office JavaScript, which this ADR chose not to add.
- A link carrying a token in its query string: the token leaks into browser history, proxies and logs.
- A signed, short-lived link in the health check: only administrators can open the health check.
- Umbraco's "exposed" back-office cookie (chosen): Umbraco sets it whenever the back office gets or refreshes a token, documents it for authenticating back-office users outside the back office, and uses it itself for direct requests to trashed media files.
  In the spike, a signed-in editor's browser opened an endpoint behind it directly and downloaded the file.

**Decision (proposed).** The export is `GET /umbraco/governance/pages.csv`, an endpoint of the shared Governance library, outside the Management API.
It authenticates with the `UmbracoBackOfficeExposed` scheme.
The spike also showed that this cookie keeps working after an administrator disables the user, until it expires, so the endpoint trusts the cookie for the user id only.
On every request it loads that user and refuses (403, no data) a user that is deleted, disabled or locked out, or whose groups do not give the Content section.
It lists only pages under the user's content start nodes, which on the multi-site host are their sites (ADR 0027).
Each export writes an entry to Umbraco's audit trail.
The health check links to this address, and the editor guide gives it.
Threat model 0002, T18, covers it.

**Consequences.**

- Editors open the list by address while the back office is open, or within the back-office time-out after; otherwise they get 401 and the guide says to sign in first.
- The endpoint is not part of the Management API: it does not appear in Umbraco's API documentation, and its authorization is this repository's code, covered by integration tests for every refusal.
- If a later Umbraco release changes or removes the exposed cookie, the export stops working and its integration tests fail; this is revisited then.

### Clarifications that follow from the spec

These follow from the decision above and the multi-site host; they are recorded so the code has one source.

- A published page under an unpublished parent is not counted or listed, because no visitor can open it; the first version counted it.
  The state does arise: unpublishing a parent leaves its children published but unreachable (research R3).
- On an instance with more than one site, each site's home page is its own root, the summary reports each site separately, and the list holds only the sites the user may edit (ADR 0027).
- A last-reviewed date in the future counts as today.
- An owner's name that contains `@` is shown as "User *id*", so no email address appears even when an administrator typed one as a name.
