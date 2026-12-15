# 0033. The governance list's address, and authentication with Umbraco's exposed back-office cookie (amends 0018)

- Status: Accepted by the owner on 2026-12-13 in the planning session ([PR #174](https://github.com/JDetmar/umbraco-sample/pull/174))
- Amended by [ADR 0034](ADR-0034-governance-list-cookie-lifetime-and-sign-out.md) on 2026-12-14: rule 2 below (the ticket's age) and the first two consequences are replaced, because an idle back office does not re-issue the cookie
- Date: 2026-12-13
- Decider: owner
- Clauses: ES-019, ES-023, ES-025, ES-026, ES-030, ES-043; framework GOV-02, GOV-03
- Amends: [ADR 0018](ADR-0018-page-owner-and-review-date.md), its export address and the policy that guards it
- Spec: [specs/20261206-234234-page-owner-review-cycle](../../specs/20261206-234234-page-owner-review-cycle/spec.md), FR-016, FR-017 and FR-023; research R1 and R2; [contract](../../specs/20261206-234234-page-owner-review-cycle/contracts/governance-export.md)
- Threat model: [0002](../threat-models/0002-azure-environment.md), T18

## Context

ADR 0018 puts the governance list at `GET /umbraco/management/api/v1/governance/pages.csv`, behind the Management API's Content-section policy.
The spec requires that an editor without the Settings section can open it at a fixed address while signed in (FR-023), because editors cannot open the health check where the summary lives.

The planning spike showed this cannot work (research R1).
Since Umbraco 17 the back office keeps its tokens in HTTP-only cookies, and the Management API accepts them only with the header `Authorization: Bearer [redacted]` that the back office's own JavaScript adds.
A browser that opens an address directly sends no such header, so in a real browser a signed-in editor got 401 from a Management API address.

Umbraco has a second cookie for exactly this case.
Whenever the back office gets or refreshes an access token, Umbraco signs the user in to the `UmbracoBackOfficeExposed` scheme, a cookie (`UMB_UCONTEXT_EXPOSED`) that Umbraco's source describes as one "that can be used for authenticating backoffice users outside the scope of the backoffice".
Umbraco uses it itself for direct requests to trashed media files (`ProtectRecycleBinMediaMiddleware`).
The cookie holds the user id, the user name and the allowed sections, is HTTP-only and `Secure`, and has a sliding expiry of the back-office time-out.

The spike also showed two weaknesses of that cookie on its own (research R2):

- It is a snapshot: after an administrator disabled the user, the cookie still authenticated, while the Management API refused the same session.
- It is sliding and carries no security stamp, so a copied cookie that keeps being used keeps renewing itself, even after a password reset or a sign-out in another browser.

## Alternatives considered

- **Keep the Management API address and add a download button to the back office.**
  It needs back-office JavaScript and a client build, which ADR 0018 chose not to add.
- **A link carrying a token in its query string.**
  The token leaks into browser history, proxies and logs.
- **A signed, short-lived link in the health check.**
  Only administrators can open the health check, so editors would still have no way in.
- **The plain back-office cookie (`UmbracoBackOffice`).**
  It belongs to the sign-in page and the authorize step, and Umbraco does not document it for use outside them.
- **The exposed cookie, trusted as it is.**
  A disabled user keeps access until the cookie expires, and a copied cookie can be kept alive indefinitely.
- **The exposed cookie, with the user checked on every request and a limit on the ticket's age (chosen).**

## Decision

The governance list is `GET /umbraco/governance/pages.csv`, an endpoint of the shared Governance library, outside the Management API.
It replaces the address and policy in ADR 0018.

On every request the endpoint:

1. Authenticates the `UmbracoBackOfficeExposed` scheme itself and writes 401 or 403 itself, with an empty body and no redirect, as Umbraco's own middleware does.
2. Refuses (401) a ticket issued more than half the back-office time-out ago, or before the user's last password change.
   The back office's access tokens live a quarter of the time-out and each one re-issues the cookie, so an open back office always passes.
   The cookie handler renews a sliding ticket only after half its life, so the endpoint never renews the cookie, and a copied cookie stops working within half the time-out of the back office's last token refresh: ten minutes with the default time-out.
3. Trusts the cookie for the user id only: it loads the user and refuses (403) a user that is deleted, disabled or locked out, or whose groups do not now give the Content section.
4. Lists only pages under the user's content start nodes, as Umbraco calculates them from the user and the user's groups; on the multi-site host these are the user's sites (ADR 0027).
5. Stops when the client goes away or after 30 seconds.
6. Writes one entry to Umbraco's audit trail and one log line with the outcome and row count, without the user.

The health check links to this address, and the editor guide gives it.

## Consequences

- Editors open the list by address while the back office is open, or within ten minutes of closing it by default; otherwise they get 401, and the guide says to open the back office first.
- A copied cookie is worth at most the same window as a copied access token; threat model 0002, T18, records that residual.
- The endpoint is outside the Management API: Umbraco's API documentation does not list it, and its authorization is this repository's code, covered by unit tests for each refusal and integration tests through the back office's real sign-in.
- If a later Umbraco release changes or removes the exposed cookie or its issue time, the export's integration tests fail, and this record is revisited.
