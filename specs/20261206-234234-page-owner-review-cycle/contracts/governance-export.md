# Contract: the governance list (CSV export)

**Spec**: FR-015, FR-016, FR-017, FR-018, FR-023 | **Research**: R2, R12 | **Threat model**: 0002, T18

## Request

`GET /umbraco/governance/pages.csv`

No parameters, no body.
The address is fixed and given in the editor guide (FR-023).
It replaces the Management API address in ADR 0018, which a browser cannot open directly (research R1); the ADR 0018 amendment proposes the change to the owner.

## Authentication and authorization

Checked in this order; the first that fails decides the answer.

| Check | Fails with |
|---|---|
| The request carries a valid `UMB_UCONTEXT_EXPOSED` cookie (scheme `UmbracoBackOfficeExposed`) | 401, empty body |
| The user id in the cookie names a user that exists | 403, empty body |
| That user's state is not `Disabled` and not `LockedOut` | 403, empty body |
| The user's groups, loaded now, give the Content section | 403, empty body |

The cookie's own section claims are never trusted: a disabled user's cookie keeps working until it expires (research R2), so the user is loaded on every request.
The response for a refused request contains no page name, address or owner name (SC-006).

## Scope

Rows for every published page under the user's content start nodes, loaded now; all sites when a start node is the content root (FR-016, data model "Export scope").
A user of two sites' groups gets both.

## Response (200)

Headers:

- `Content-Type: text/csv; charset=utf-8`
- `Content-Disposition: attachment; filename="governance-pages-YYYY-MM-DD.csv"` (UTC date)
- `Cache-Control: no-store`
- The site's security headers, as on every response.

Body: UTF-8 with a byte-order mark, RFC 4180, CRLF line ends, a heading row, then one row per page in tree order.

| # | Column | Example | Notes |
|---|---|---|---|
| 1 | Site | Home | Site root's name |
| 2 | Page | Graduate programme | |
| 3 | Address | https://example.test/careers/graduate-programme/ | Absolute |
| 4 | Section | Careers | Data model, Page row |
| 5 | Owner | Sam Editor | Display name, never an email address; empty when none |
| 6 | Owner set on | Careers | Page or folder name; empty when none |
| 7 | Review cycle (months) | 12 | |
| 8 | Cycle set on | (default) | Page or folder name, or "(default)" |
| 9 | Last reviewed | 2026-11-02 | `yyyy-MM-dd`, as entered; empty when never reviewed |
| 10 | Due | 2027-11-02 | `yyyy-MM-dd`; empty while the start date is unset |
| 11 | Findings | no owner; overdue | Words separated by "; "; empty when none |

Encoding rules:

- A field containing a comma, quote, CR or LF is quoted, and quotes inside are doubled.
- A field that starts with `=`, `+`, `-`, `@`, a tab or a CR is prefixed with `'` (US4 scenario 6).
- A site with no pages gives the heading row only (spec edge case).

## Side effects

- One audit entry in Umbraco's audit trail: user, row count, sites (ES-026; DEV-020 covers its tamper evidence).
- One Information log line with the outcome and the row count, without the user (ES-025).

## Tests that hold this contract

- Domain: CSV encoding, formula guard and quoting are property-tested (any string round-trips through a CSV reader; no cell starts with a formula character).
- Integration: anonymous 401; editor 200 with only their site's rows; a user without Content 403; a disabled user with a live cookie 403; a deleted user 403; a user in two site groups gets both sites; headers as above; no `@` in any owner cell.
