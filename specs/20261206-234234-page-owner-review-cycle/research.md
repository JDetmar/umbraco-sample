# Research: Page owner and review cycle, inherited down the tree

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-13

Each item records a decision, the evidence behind it, and the alternatives considered.
Labels say how far each finding is proven: **verified** (seen in a run), **source** (read in code at the pinned version, not run), or **unverified**.

Versions: the repository pins Umbraco 17.9.0 (`Directory.Packages.props`), not 17.8.3, which the request named; it moved to 17.9.0 after the spec was written.
Every spike ran on 17.9.0, and source paths are relative to the Umbraco-CMS repository at tag `release-17.9.0` (commit `bc0250f`).
The spikes ran on this checkout's own local stack (`make run ISOLATED=1`, SQL Server in a container, synthetic seed content only, ES-027), on 2026-12-13.
The one piece of spike code, a throwaway controller in the flagship host, was never committed and was deleted after the run (ES-008).
A throwaway editor account made for the spike was disabled in that local database; it holds no real data.

## R1. A signed-in editor's browser cannot open a Management API address directly

This is the spike FR-023 and the spec's assumptions asked for.

**Finding**: ADR 0018's address, `/umbraco/management/api/v1/governance/pages.csv`, would answer 401 to an editor who opens it from the editor guide, even while signed in to the back office.

**Evidence**:

- **Verified with a browser.** Signed in to the back office as an editor (Editors group: Content, Forms and Media, no Settings), the editor's browser opened an existing Management API address, `/umbraco/management/api/v1/tree/document/root`, by navigating to it, and got 401.
- **Verified with curl**, after the back office's own sign-in flow (login, authorize with PKCE, token):
  - with the back-office cookies only, as a browser sends them on navigation: 401;
  - with the same cookies and the header `Authorization: Bearer [redacted]`, as the back-office single-page app sends it: 200.
- **Source**: since Umbraco 17 the back office keeps its tokens in HTTP-only cookies.
  `HideBackOfficeTokensHandler` (`src/Umbraco.Cms.Api.Common/DependencyInjection/HideBackOfficeTokensHandler.cs:215-229`) swaps in the cookie's token only when the request already carries the literal token `[redacted]`.
  A navigation carries no `Authorization` header, so OpenIddict finds no token and refuses the request.

**Consequence**: the export cannot live under the Management API if editors are to open it by address.
The spec says this comes back to the owner before code; ADR 0033, in this pull request, proposes R2 for the owner's approval.

## R2. The export authenticates with Umbraco's "exposed" back-office cookie, and checks the user again on every request

**Decision (proposed to the owner in ADR 0033, which amends ADR 0018)**: the export is `GET /umbraco/governance/pages.csv`, an ordinary ASP.NET Core endpoint in the shared Governance library.
It authenticates with the authentication scheme `UmbracoBackOfficeExposed`, by calling `AuthenticateAsync` itself and writing 401 or 403 itself, as Umbraco's `ProtectRecycleBinMediaMiddleware` does, so the cookie handler's default challenge (a redirect to a sign-in page) never runs.
It refuses a ticket issued more than half the back-office time-out ago, or before the user's last password change.
On every request it then loads the user by id through Umbraco's user service and refuses the request unless the account exists, is not disabled or locked out, and has the Content section.
It lists only the pages under that user's content start nodes.

**Evidence**:

- **Source**: Umbraco registers a cookie scheme "that can be used for authenticating backoffice users outside the scope of the backoffice" (`src/Umbraco.Cms.Api.Management/DependencyInjection/BackOfficeAuthBuilderExtensions.cs:70-71`).
  `ExposeBackOfficeAuthenticationOpenIddictServerEventsHandler` (`src/Umbraco.Cms.Api.Common/Security/`) signs the user in to it every time the back office gets or refreshes an access token, with three claims: user id, user name and allowed sections.
  It signs out when the token is revoked.
  The cookie is `UMB_UCONTEXT_EXPOSED`, HTTP-only, `Secure` always, sliding, and expires after `Umbraco:CMS:Global:TimeOut` (`ConfigureBackOfficeExposedCookieOptions.cs`).
- **Source**: Umbraco uses the same scheme itself for a direct browser request: `ProtectRecycleBinMediaMiddleware` (`src/Umbraco.Web.Common/Middleware/ProtectRecycleBinMediaMiddleware.cs:47`) authenticates a back-office user who opens a trashed media file's address.
- **Verified with a browser**: a throwaway endpoint with `[Authorize(AuthenticationSchemes = "UmbracoBackOfficeExposed")]`, at `/umbraco/governance-spike/whoami.csv`, returned the editor's claims when the signed-in editor's browser navigated to it; the browser saved the `text/csv` response as a download.
  Anonymous requests got 401.
  The path under `/umbraco/` routes to the endpoint; Umbraco's back-office routes do not capture it.
  The browser accepted the `Secure` cookie over `http://localhost`, because browsers treat localhost as a secure context.
- **Verified with curl, and the reason for the per-request check**: after an administrator disabled the editor, the editor's exposed cookie still authenticated (200), while the Management API refused the same session (401).
  The cookie carries a snapshot of the user's claims until it expires, so the export must not trust it beyond the user id.
- **Source, and the reason for the ticket-age limit**: the exposed cookie is sliding and carries no security stamp, so on its own a copied cookie keeps working, and renews itself, for as long as someone keeps using it, even after a password reset or a sign-out in another browser.
  The back office's access tokens live a quarter of the time-out (`src/Umbraco.Cms.Api.Common/DependencyInjection/UmbracoBuilderAuthExtensions.cs:97`, 5 of 20 minutes by default), and every new access token signs in to the exposed scheme again with a fresh issue time (`ExposeBackOfficeAuthenticationOpenIddictServerEventsHandler.GetAuthenticationProperties`).
  So while the back office is open the ticket is never older than about a quarter of the time-out.
  The export refuses a ticket older than half the time-out: an open back office always passes, and a cookie copied from a closed one stops working within ten minutes by default.
  The cookie handler renews a sliding ticket only once more than half of its life has passed, so a ticket the export accepts is never renewed by the export, and the export cannot keep a copied cookie alive.
  A ticket issued before the user's last password change is refused as well.
- **Not relied on**: the spike's 401 for an anonymous request came from the `[ApiController]` endpoint's metadata; a browser-like request (`Accept: text/html`) to a plain endpoint would get the cookie handler's redirect instead.
  The endpoint writes its own status codes, and an integration test sends a browser-like request.

**Alternatives considered**:

- **Keep the Management API route and add a download button to the back office.**
  It needs back-office JavaScript, which ADR 0018 chose not to add.
- **A link carrying a token in its query string.**
  Tokens in addresses leak into browser history, proxies and logs.
- **A signed, short-lived link shown in the health check.**
  Only administrators can open the health check, so editors would still have no way in.
- **The plain back-office cookie scheme (`UmbracoBackOffice`).**
  That cookie belongs to the sign-in page and the authorize step, and Umbraco does not document it for use outside them; the exposed scheme exists for this purpose.

**Consequences**:

- An editor must have the back office open, or have had it open in the last ten minutes by default, for the address to work; otherwise the export answers 401 and the editor guide says to open the back office first.
- The endpoint is outside the Management API, so Umbraco's Swagger document does not list it, and the Management API's own policies do not apply; the endpoint enforces its own (R12, threat model 0002 T18).

## R3. A published page under an unpublished parent can exist, and the published cache never returns it

The spec's edge case asked whether this state can arise.

**Finding**: it can.
Umbraco refuses to publish a page under an unpublished parent, but unpublishing a parent leaves its published children marked as published and unreachable.

**Evidence (verified through the Management API on the local stack)**:

| Step | Parent state | Child state | Child's address |
|---|---|---|---|
| Before | Published | Published | 200 |
| Unpublish the parent (`Careers`) | Draft | Published | 404 |
| Publish the child | Draft | Published | 404; the request is refused with 400 "Parent not published", `PathNotPublished` |
| Publish the parent again | Published | Published | 200 |

**Source**: `ContentService` checks the path only when publishing (`src/Umbraco.Core/Services/ContentService.cs:3904-3918`).
The published cache returns no node whose ancestors are not all published (`src/Umbraco.PublishedCache.HybridCache/Services/DocumentCacheService.cs:372` and `:523`, `HasPublishedAncestorPath`).

**Decision**: the check reads pages by walking the published cache down from each site's root (R4), so such a page is never visited.
It is not counted and not listed, as the spec says, and the same holds for pages in an unpublished folder.
An integration test reproduces the state above and checks that the section's pages leave the counts and the list, and come back when the parent is published again.

**Side effect found during the spike**: in Development, uSync exports content on every save or publish, so the spike's unpublish wrote four new files into `src/UmbracoSample.Flagship/uSync/v17/Content/`.
They were deleted.
Tests that change content must run against the integration fixture's own database, as they already do, never against a developer's `make run` stack.

## R4. Reading the tree: one pass over the published cache

**Decision**: a reader in the Governance library walks each root's published descendants once, from the root down, through Umbraco's navigation query service and the published content cache.
It hands the Domain one framework-free node per published item: key, parent, name, kind (page, folder that holds pages, or other), creation date, address and the governance values it sets.
The Domain then works out inheritance, due dates and findings in memory.

**Evidence**: the published cache serves only published nodes with a published path (R3), and published values, not drafts (FR-018).
The current check loads every page through the content service in pages of 500, which reads the database and draft-aware models; ADR 0018 already decided to replace it with this walk.

**Bound (ES-047)**: the walk is a traversal of a finite tree, each node visited once; its work is the number of published nodes, about 1,500 per site.

**Implementation-time check**: the exact 17.9.0 calls (`IDocumentNavigationQueryService.TryGetChildrenKeys` with `IPublishedContentCache.GetByIdAsync`, or the `Children()` extension with the publish-status filter) are chosen when the reader is written test-first; either gives the same nodes.

## R5. A page's kind: page, folder that holds pages, or neither

**Decision**:

- A **page** has a template (the rule the current check and `GovernanceSchemaTests` already use).
- A **folder that holds pages** is a document type with no template whose allowed children include a page type.
  Today that is `peopleFolder` only; `taxonomy` holds topics and regions, which are not pages, and `siteSettings` holds nothing.
- Anything else passes the inherited values to its children unchanged and is never listed.

The rule is checked on the schema files by a policy test, so a new folder type that holds pages cannot be added without the governance fields.

## R6. Schema: two fields added to `contentGovernance`, and a small composition for folders

**Decision**:

- `contentGovernance` (every page type) gains **Review cycle** (`reviewCycle`) and **Last reviewed** (`lastReviewed`) in its Governance group.
  **Content owner** (`contentOwner`) stays where it is, with new help text.
- **Review date** (`reviewDate`) stays, renamed in the editor to "Review date (no longer used)", with help text that says Last reviewed replaces it (FR-007).
  Its alias, key, data type and editor do not change, so ADR 0031 counts nothing here as a removal, rename or reshape.
- A new composition, `folderGovernance`, holds **Content owner** and **Review cycle**, with the same aliases and data types, and `peopleFolder` composes it.
  No type composes both compositions; a policy test checks it.
- **Review cycle** uses a new single-choice dropdown data type with four values: 3, 6, 12 and 24 months.
- **Last reviewed** uses Umbraco's date-only editor, `Umbraco.DateOnly` (source: `src/Umbraco.Core/Constants-PropertyEditors.cs:132`), so no time or time zone is involved.

All of this is made under `make schema` and exported to `src/UmbracoSample.Schema/uSync/Root` (ADR 0025).

**Alternatives considered**:

- **Move Content owner to a new shared composition used by pages and folders.**
  Moving a property between types removes it from `contentGovernance`, which ADR 0031 treats as a contraction and which deletes its values.
- **Add the two properties straight onto `peopleFolder`.**
  It works for one folder type; the composition keeps a second folder type to one line and lets the policy test name one composition.
- **Put `contentGovernance` on `peopleFolder`.**
  It would give a folder Last reviewed, Hide from site search and Leave out of the sitemap, none of which mean anything for a folder.

## R7. Who counts as an owner

**Decision**: the user picker stores a user id.
The check reads every distinct owner id from the walk and loads those users in one call to Umbraco's user service.
An owner is **no owner** (FR-005) when the user does not exist (deleted) or its state is `Disabled`.
`LockedOut`, `Invited` and `Inactive` (approved but never signed in) count as owners: each is a person who can still be asked to review, and the spec names only disabled and deleted accounts.

**Name, never email (FR-017)**: the summary and the list show the user's name.
Umbraco lets an administrator type an email address as a user's name, so a name that contains `@` is shown as "User *id*" instead.
A Domain test checks it.

**Source**: `UserState` has the values `Active`, `Disabled`, `LockedOut`, `Invited` and `Inactive` (`src/Umbraco.Core/Models/Membership/UserState.cs`).
No published value converter exists for the user picker in 17.9.0, so the reader takes the stored id; the reader's tests pin the exact shape.

## R8. Due dates and the even spread of first due dates

**Decision** (ADR 0018 decides the rule; this fixes the arithmetic):

- A day is a calendar day in UTC.
- **Reviewed page**: due = last reviewed, plus the effective cycle in calendar months (`DateOnly.AddMonths`, which clamps to the end of a shorter month).
  A last-reviewed date after today counts as today.
- **Never reviewed**: anchor = the later of the governance start date and the page's creation date (UTC).
  The first cycle runs from the anchor to the anchor plus the cycle in months, `n` days.
  The first due date is the anchor plus `floor(f × n)` days, where `f` is the first eight bytes of SHA-256 of the page key, read as an unsigned integer and divided by 2^64.
  So it always falls in `[anchor, anchor + n)`, and the same page always gets the same date.
- **Overdue**: due date before today.
  **Due soon**: today to today plus 30 days, inclusive.

**Evidence that the spread meets SC-002**: with uniform `f`, 1,500 pages over 52 weeks average about 29 a week, and a week with more than 58 is far out in the tail.
The property test uses a fixed, seeded set of 1,500 keys, so it is deterministic (ES-003), and a second property checks that the dates do not change between runs.

**Alternatives considered**: .NET's `string.GetHashCode` changes between processes; the GUID's own bytes are not uniform for every GUID version.

## R9. The governance start date

**Decision**: one setting per environment, `Governance:StartDate`, an ISO date (`yyyy-MM-dd`).

- Unset or empty: the summary reports an error for each site and works out no due dates at all, so no page is overdue or due soon (FR-011); the export leaves Due empty and the scheduled check records the configuration error and no due-date counts (R11, US3 scenario 9).
  Reviewed pages lose their due dates too while the setting is missing, so the summary, the export and the scheduled check always agree; the state is a configuration error that the site reports, not a normal one.
- Present but not a valid date: the site refuses to start, through options validation, because that is a typing mistake rather than a missing decision.
- Set by the AppHost for local stacks and the integration tests, and by a stack setting for each Azure environment (infrastructure mock test).

Dev uses the date the code first deploys there; production's date is the owner's to choose when production exists.

## R10. The warning on publish (FR-020)

**Decision**: a handler for Umbraco's `ContentPublishedNotification` works out the effective owner of each page just published: its own owner, else the nearest ancestor's published owner, read through the content service for that page's ancestors only.
For every page with no effective owner (including a disabled or deleted owner, R7) it adds one warning message to the notification's messages.
Publishing several pages at once gives one message with the count and up to five page names.
Saving a draft raises no published notification, so it gives no warning.

**Source**: Management API controllers carry `[AppendEventMessages]` (`src/Umbraco.Cms.Api.Management/Controllers/ManagementApiControllerBase.cs:30`), which writes a request's event messages to the `Umb-Notifications` response header for any request other than GET (`src/Umbraco.Cms.Api.Management/Filters/AppendEventMessagesAttribute.cs`).
The back office reads that header and shows each message as a notification (`src/Umbraco.Web.UI.Client/src/packages/core/resources/api-interceptor.controller.ts:281-315`).
**Unverified** end to end: an integration test asserts the header on the publish response, and the quickstart's manual check confirms the editor sees it.

**What this reaches, and what it does not (an open question for the owner)**:

- **Reaches the editor**: publishing one page, from its Publish, Save and publish, or Create and publish action (`PublishDocumentController`, `UpdateAndPublishDocumentController`, `CreateAndPublishDocumentController`), in one or several cultures.
  These publish inside the request, so the warning rides on that request's `Umb-Notifications` header.
- **Does not reach the editor: Publish with descendants.**
  `PublishDocumentWithDescendantsController` (`src/Umbraco.Cms.Api.Management/Controllers/Document/PublishDocumentWithDescendantsController.cs:73-78`) always passes `useBackgroundThread: true` to `ContentPublishingService.PublishBranchAsync`, which queues the publish as a long-running operation and answers at once with a task id.
  The back office then polls `PublishDocumentWithDescendantsResultController`, a GET, and `[AppendEventMessages]` writes no header on a GET.
  The published notification still runs, on the background thread, but its messages reach no one.
- **Does not reach the editor: scheduled publishing.**
  The scheduled publisher runs with no editor present.

So FR-020 and SC-009 hold for publishing one page, and not for publishing a section with its descendants or on a schedule.
Pages published those ways are still counted by the summary (US3), listed by the export (US4) and counted by the daily check (FR-021), so no ownerless page goes unseen; what is lost is the warning at the moment of publishing.
The plan does not decide whether that is enough: it is the owner's to decide before implementation starts (tasks T005), among:

1. Accept that the warning covers single-page publishing, and amend FR-020 and SC-009 to say so.
2. Keep FR-020 as written, and add a back-office extension that, after a branch publish finishes, asks the site for the ownerless pages under the published section and shows a warning.
   ADR 0018 chose no back-office JavaScript, so this needs an ADR of its own, and it adds a client build the repository does not have today.
3. Record the branch and scheduled paths as a gap in the ledger, to be closed if Umbraco later returns messages from the result endpoint.

Tasks T027 and T029 build and test what this design reaches; option 2 would add tasks to the user story 1 phase, and option 3 a ledger entry, before that phase starts.

**Alternatives considered**: blocking the publish (rejected by the owner, FR-020); a `ContentPublishingNotification` handler, which runs before the publish is known to succeed.

## R11. The scheduled check and its signal for operator monitoring (FR-021)

**Decision**:

- **Job**: an Umbraco recurring background job in the Governance library, every 24 hours, first run three minutes after start (a setting, `Governance:Check:FirstRunDelay`, so the integration tests can shorten it).
  On shutdown the host cancels the run's token: the run stops, keeps the previous values and logs no error, and the next start runs it again (ES-046).
  Umbraco runs recurring jobs only on the `Single` and `SchedulingPublisher` server roles by default (source: `RecurringBackgroundJobBase.cs:35`), and the hosts always declare `Single` (ADR 0015), so where roles are ever separated it runs on the scheduling server only.
  Each run has a two-minute deadline through its cancellation token (ES-043).
  A missed run (the site was down) is simply the next run after start; runs of one job never overlap, because the job runner awaits each run before it waits for the next (source: `src/Umbraco.Infrastructure/BackgroundJobs/RecurringBackgroundJobHostedService.cs:138`).
- **Signal**: an OpenTelemetry meter, `UmbracoSample.Governance`, with two observable gauges that report the last run's result:
  - `governance.pages`, tagged `site` (the site root's key) and `finding` (`no_owner`, `overdue`, `due_soon`);
  - `governance.errors`, tagged `site` and `error` (`start_date_unset`, `home_page_no_owner`), 1 while the error holds and 0 otherwise.

  The tags are bounded: three findings and two errors per site.
  No tag or value carries an owner name, email address or user id (ES-025, ES-030).
  Each run also logs one Information line per site with the three counts, and an Error line for each error, with the same values only.
- **Where it goes**: `UmbracoSample.ServiceDefaults` adds the meter to the metrics pipeline, so it reaches Application Insights in Azure and the Aspire dashboard locally, with no new package.
  The log lines go to standard output, which Container Apps sends to the Log Analytics workspace.
- **Alert**: the infrastructure declares one log alert rule on the Application Insights metrics, sent to the existing alert action group:
  it fires when any site reports a governance error, or when no `governance.pages` value has arrived for two hours.
  The gauges stop reporting once the last successful run is more than 25 hours old, so a stuck or failing job goes quiet instead of repeating stale counts, and the second condition catches it.
  The rule is declared with the action group, which exists only in stacks with the availability test on (`uptimeTest`, today prod), because those stacks keep a replica running.
  Dev scales to zero (`minReplicas: 0`), so its job runs only while the app is awake, after the three-minute delay; dev has no action group and no governance alert, and the daily dev check's smoke test is its signal, as for uptime.
  Thresholds on the counts are not declared: a site of 1,500 pages on a 12-month cycle always has about 125 pages due soon, so a fixed threshold would fire every day.
  The counts are there for dashboards, and a threshold alert is a setting an operator can add per environment when someone needs one.

**Alternatives considered**:

- **Umbraco's health-check notifications** (scheduled health checks that email a summary): they send the summary, which names owners, to one address; the spec forbids owner names in scheduled output.
- **Log lines only, with a log-search alert**: works, but a count trend needs parsing text; the metric is the vendor-neutral signal (ES-030), and the log line stays for diagnosis.
- **Alerting on every non-zero count**: always firing on a real site, so it would be ignored.

**Implementation-time checks**: the alert rule's resource type and its query over the workspace's metrics table are confirmed against the pinned Pulumi Azure Native provider by the infrastructure mock test; nothing new is added to `infra/` packages.

## R12. The CSV and the export's limits

**Decision**:

- RFC 4180: comma-separated, fields quoted where needed, CRLF line ends, UTF-8 with a byte-order mark so common spreadsheet programs read accents correctly.
- Columns, in order: Site, Page, Address, Section, Owner, Owner set on, Review cycle (months), Cycle set on, Last reviewed, Due, Findings.
  Dates are `yyyy-MM-dd`; findings are words separated by "; ".
- **Formula guard** (spec US4 scenario 6): a cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return gets a leading apostrophe, so a spreadsheet shows it as text.
- `Content-Type: text/csv; charset=utf-8`, `Content-Disposition: attachment; filename="governance-pages-YYYY-MM-DD.csv"`, `Cache-Control: no-store`.
  The site's existing security headers, including `X-Content-Type-Options: nosniff`, apply.
- Rows are written in tree order; the work is one walk (R4), so the request is bounded by the tree size (ES-047).
  No rate limit is added: only a signed-in back-office user with Content access can start it, and one export at 1,500 rows is one cache walk.
- Every export writes one entry to Umbraco's audit trail: the user, the row count and the sites.
  The operational log gets the outcome and row count only, never the user (ES-025, ES-026).
  The audit trail sits in the site database, which DEV-020 already records as not tamper-evident; this feature does not widen that gap.

## R13. The summary in the health check

**Decision**: the health check keeps its id and its place (Settings, Health Check, Content).
For each site it returns:

- one status per finding with its count (no owner and overdue as errors, due soon as a warning);
- one status naming the ten sections and one naming the ten owners with the most pages that have any finding, with their counts;
- an error for the home page without an owner and for an unset start date;
- success when a site has no finding, and "nothing to check" when it has no pages.

Every status starts with the site's name.
Names are HTML-encoded, as today.
The way to the full list is the status's `ReadMoreLink` set to the export's address (source: `src/Umbraco.Core/HealthChecks/HealthCheckStatus.cs:58`); if the 17.9.0 back office does not render it as a link, the address is written into the message text instead, which the quickstart checks.
Because it counts pages and names at most twenty items per site, it fits on one screen at any size (SC-007).

## R14. Retiring Review date in two steps

**Decision**:

- **Step 1, the release that adds the new fields** (FR-007): Review date stays on every page type, relabelled as no longer used, and no code reads it.
  A policy test fails if any source file outside the schema and seed content names the alias `reviewDate`.
- **Step 2, a later release of its own** (FR-022): Review date is removed from `contentGovernance` and its empty values from the seed content.
  It is a removal under ADR 0031: a declared contraction in the shared schema's declaration list, naming an earlier production release (or `pre-production` while no `prod/*` tag exists), in a release that contains nothing else.
  It depends on the ADR 0031 fast checks and declaration list existing (specs/20261211-095656-safe-schema-evolution, tasks T006 to T027); if they have not shipped when Step 2 is ready, Step 2 waits for them.
  An integration test checks that, after Step 2, every page keeps its owner, cycle and last-reviewed values (SC-008).

**Evidence**: all 152 seed content items hold an empty Review date (`grep` over both hosts' `uSync/v17/Content`), so nothing needs carrying over.

## R15. Proving the size bound (SC-004)

**Decision**: a scale test creates about 1,500 synthetic pages in its own database (one site, with sections, owners on a few dozen of them, and a mix of findings), then times the summary and the export.
Each must finish in under 10 seconds.
It runs as `Category=Scale` through a `make test-scale` target, in its own job of the weekly workflow (`.github/workflows/mutation.yml`, Mondays), so it does not slow `make test-integration`.
The safe schema evolution plan names the same target for its own scale test; whichever feature lands first adds it.

**Alternatives considered**: timing the seeded site, which has about 150 pages and proves nothing about 1,500.

## R16. No new dependency

The Governance library already references `Umbraco.Cms.Core`; the endpoint, the background job and the publish handler need `Umbraco.Cms.Web.Common`, which `docs/dependencies.md` already lists and which another shared library already references, at the version `Directory.Packages.props` pins.
`System.Diagnostics.Metrics` is part of .NET.
The alert rule uses the Pulumi Azure Native provider the infrastructure already uses.
Nothing is added to `docs/dependencies.md` (ES-015).
