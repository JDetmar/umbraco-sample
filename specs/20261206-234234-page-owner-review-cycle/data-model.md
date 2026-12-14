# Data model: Page owner and review cycle, inherited down the tree

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md)

Two layers: the content model editors fill in (Umbraco schema, shared by every host), and the framework-free model the Domain computes from it.
Nothing new about a person is stored: an owner is a reference to a back-office user Umbraco already keeps (ADR 0018, "Data").

## Content model (shared schema, `src/UmbracoSample.Schema/uSync/Root`)

Made under `make schema` (ADR 0025); every change in the first release is an addition, which ADR 0031 lets through.

### `contentGovernance` composition (every page type)

| Property | Alias | Editor | Required | Change | Help text (plain language) |
|---|---|---|---|---|---|
| Content owner | `contentOwner` | `Umbraco.UserPicker` (data type Content owner, unchanged) | No | Help text only | "The person answerable for this page being correct. Leave empty to use the owner of the section this page sits in." |
| Review cycle | `reviewCycle` | Dropdown, single choice (new data type Review cycle) | No | **Added** | "How often the owner checks this page. Leave empty to use the cycle of the section this page sits in, or 12 months." |
| Last reviewed | `lastReviewed` | `Umbraco.DateOnly` (new data type Last reviewed) | No | **Added** | "The date you last checked this page. Set it to today and publish when you have reviewed the page." |
| Review date (no longer used) | `reviewDate` | `Umbraco.DateTime` (unchanged) | No | Label and help text only (FR-007); removed in Step 2 (FR-022) | "No longer used. Last reviewed replaces it, and this field will be removed." |
| Hide from site search, Leave out of the sitemap | unchanged | | | None | |

### `folderGovernance` composition (new; folders that hold pages)

| Property | Alias | Editor | Required |
|---|---|---|---|
| Content owner | `contentOwner` | Same data type as on `contentGovernance` | No |
| Review cycle | `reviewCycle` | Same data type as on `contentGovernance` | No |

Composed by `peopleFolder`.
No type composes both `contentGovernance` and `folderGovernance`.

### Data types

| Data type | Editor | Configuration |
|---|---|---|
| Review cycle (new) | `Umbraco.DropDown.Flexible`, single choice | Items "3 months", "6 months", "12 months", "24 months" |
| Last reviewed (new) | `Umbraco.DateOnly` | Defaults |

**Validation rules**:

- Nothing is mandatory: an editor is never blocked from saving or publishing by governance (spec, Editor Experience).
- A stored cycle that is not one of the four items (for example after an option is removed) counts as not set, so the page inherits.
- Policy tests on the schema files: every page type composes `contentGovernance`; every type with no template whose allowed children include a page type composes `folderGovernance`; no type composes both; the four aliases exist with the editors above.

## Domain model (`src/UmbracoSample.Domain/Governance`)

Pure records and functions, no CMS types (ES-020), with the clock and the start date passed in.

### Governance node (input, one per published item from the walk)

| Field | Type | Notes |
|---|---|---|
| Key | Guid | Stable; hashed for the first due date |
| Parent key | Guid? | Null for a site root |
| Name | string | Shown in the summary and the list |
| Kind | Page, Folder, Other | Research R5 |
| Created | DateOnly | UTC |
| Address | string? | Absolute; pages only |
| Owner id | user id? | As stored by the user picker |
| Cycle | Review cycle? | Null when not set or not one of the four |
| Last reviewed | DateOnly? | Pages only |

### Review cycle

A value type with exactly four values: 3, 6, 12 and 24 months.
`Default` is 12 months (FR-003, FR-019).
Parsing accepts the dropdown's stored item and nothing else.

### Inherited value

`Inherited<T>`: a value and the node it came from (key and name), or "default" for the cycle when no node sets one (FR-004).
Owner: the nearest node on the path, the page included, that sets an owner (FR-002).
An owner who is disabled or deleted stays the effective owner's source but is resolved as **no owner**; the walk does not continue up the tree (FR-005).

### Owner

| Field | Type | Notes |
|---|---|---|
| Id | user id | |
| Display name | string | The user's name; "User *id*" when the name contains `@` (FR-017, research R7) |
| Active | bool | False when deleted or disabled (research R7) |

### Due date

| Case | Rule |
|---|---|
| Start date not set | None for every page, reviewed or not; the site reports the configuration error (FR-011). One rule for the summary, the export and the scheduled check, so the three never disagree (US3 scenarios 7 and 9) |
| Last reviewed set | min(last reviewed, today) plus the effective cycle in months (FR-008; edge case "future date") |
| Never reviewed, start date set | Anchor = max(start date, created); anchor + floor(f × n) days, where n is the days from anchor to anchor plus the cycle, and f is from SHA-256 of the key (FR-009, FR-010, research R8) |

### Finding

A set of flags on a page: **NoOwner**, **Overdue** (due before today), **DueSoon** (due today to today plus 30 days).
Overdue and DueSoon are exclusive (FR-013).
The old `NoReviewDate` finding goes: a page always has a due date once the start date is set.

### Page row (output, one per published page)

| Field | Source |
|---|---|
| Site | Name of the site root |
| Page, Address | Node |
| Section | The node directly under the site root on the page's path; for the home page itself, the home page (spec "Section") |
| Owner, Owner set on | Inherited owner and its source, display name only |
| Cycle, Cycle set on | Inherited cycle and its source, or "default" |
| Last reviewed, Due | Due date rules |
| Findings | Finding flags |

Pages are the only rows; folders and other nodes only pass values down.

### Site summary (output, one per site)

| Field | Rule |
|---|---|
| Site name and key | The root |
| Counts | Pages with NoOwner, with Overdue, with DueSoon |
| Top sections | The ten sections with the most pages that have any finding, with counts; ties by name |
| Top owners | The ten effective owners with the most pages that have any finding, with counts; pages with no owner are not ranked here (they are in the NoOwner count) |
| Errors | `HomePageNoOwner` when the root has no active owner (FR-006); `StartDateUnset` (FR-011) |
| State | Nothing to check (no pages), success (pages, no finding, no error), or findings |

### Export scope

The set of page rows a user may download: rows whose path contains one of the user's content start nodes, or all rows when the user's start nodes include the content root (FR-016, ADR 0027).
The start nodes are Umbraco's own calculation for the user (`CalculateContentStartNodeIds`), which combines start nodes set on the user with those of the user's groups, loaded on each request.

## State transitions

- **Review**: owner sets Last reviewed and publishes → the next summary, list or scheduled run uses the new due date; the page leaves Overdue or DueSoon (FR-012, US2 scenario 6).
- **Owner disabled**: administrator disables the account → every page whose effective owner it is has NoOwner at the next run (SC-005).
- **Page moved**: the next walk computes its values from its new place (US1 scenario 6); nothing is stored per page.
- **Parent unpublished**: the page leaves every count and the list until the parent is published again (research R3).
- **Review date retirement**: Step 1 relabels it and no code reads it; Step 2 removes it and leaves the three new fields' values untouched (FR-007, FR-022, SC-008).
