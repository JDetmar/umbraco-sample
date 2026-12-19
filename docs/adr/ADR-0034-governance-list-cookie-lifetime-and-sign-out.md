# 0034. The governance list accepts the exposed cookie for its whole life, never renews it, and refuses one issued before the user signed out (amends 0033)

- Status: Accepted by the owner on 2026-12-14 in the governance list pull request ([PR #181](https://github.com/JDetmar/umbraco-sample/pull/181)), chosen over a back-office download button and over a direct reference to OpenIddict. The same day, before merge, two independent reviews changed how it is built within that choice: the list reads the cookie's ticket itself; a sign-out is also recorded on token revocation, from a form post with a cookie the list would accept; and a write that fails is logged. The four consequences those reviews found after the owner's decision were re-confirmed by the owner on 2026-12-18 ([PR #212](https://github.com/JDetmar/umbraco-sample/pull/212))
- Date: 2026-12-14
- Decider: owner
- Clauses: ES-015, ES-019, ES-023, ES-037, ES-058; framework GOV-03
- Amends: [ADR 0033](ADR-0033-governance-export-authentication.md), the age part of its rule 2 and its first two consequences; the rest of ADR 0033 stands, the refusal of a ticket issued before the user's last password change included
- Spec: [specs/20261206-234234-page-owner-review-cycle](../../specs/20261206-234234-page-owner-review-cycle/spec.md), FR-023 and US4 scenario 7; research R2; [contract](../../specs/20261206-234234-page-owner-review-cycle/contracts/governance-export.md), "Authentication and authorization"
- Threat model: [0002](../threat-models/0002-azure-environment.md), T18

## Context

ADR 0033 lets `GET /umbraco/governance/pages.csv` accept Umbraco's exposed back-office cookie only while its ticket is less than half the back-office time-out old.
It assumed that an open back office re-issues the cookie every quarter of the time-out, with each new access token, so that an editor who is signed in always passes.

That assumption is wrong for Umbraco 17.9.0.
The back office asks for a new access token only on its first API call after the last one expired, unless `Umbraco:CMS:Security:KeepUserLoggedIn` is on, and a back office left alone calls nothing.
Reproduced in a browser on 2026-12-14 with a throwaway editor: the list answered 200 at 20:40:10, nothing was requested for eleven minutes, and the list answered 401 at 20:51:18 while the back office still showed the editor signed in; one click in the content tree refreshed the token and the list answered 200 again.
So US4 scenario 7 of the spec did not hold for an editor idle for half the time-out, ten minutes by default (gap DEV-030, opened and closed in PR #181).

These facts about 17.9.0 limit what can replace the rule:

- The exposed cookie holds the user's id, name and sections, and nothing that names the session or token it came from, so the list cannot tie a cookie to one back-office session.
- The cookie has a sliding expiry, and ASP.NET Core's cookie handler renews a ticket past half its life on any request that authenticates the scheme.
  ASP.NET Core's routing also sends other spellings of the list's address, such as one ending in a slash, to the same endpoint.
- Signing out ends the back-office session in the browser that signs out, but does nothing to a copy of the exposed cookie held anywhere else.
- The back office signs out in two steps.
  It first revokes its token with a form post, and Umbraco answers every request to the revocation endpoint by signing the exposed scheme out in it (`ExposeBackOfficeAuthenticationOpenIddictServerEventsHandler`), an error answer included; the request carries the exposed cookie.
  The cookie is `SameSite=Lax`, so a link or redirect from another site to that endpoint also carries it, with a GET, which the endpoint refuses.
  It then opens the end-session endpoint, which raises `UserLogoutSuccessNotification`, the event Umbraco uses to revoke all the user's tokens.
- The end-session endpoint finds the user from the back-office sign-in cookie (`UMB_UCONTEXT`), which lasts one time-out from signing in and is not renewed while the back office works through tokens.
  After that, the notification names no user, and Umbraco revokes only the token the back office revoked itself.
- A session that times out sends no sign-out: the back office only marks it ended, and the exposed cookie expires at the same moment, a time-out after the last token refresh.

## Alternatives considered

- **Keep the rule, and amend scenario 7 to say the address works within a quarter of the time-out of the editor's last action.**
  Nothing to build, but the spec's promise of a fixed address that works while signed in would not hold, and editors would meet a bare 401 while signed in.
- **Turn on `KeepUserLoggedIn`.**
  An open back office then refreshes its token on its own, but it also never times out, which weakens every back-office session to fix one address.
- **Accept the cookie for its whole life, never renewed, with no sign-out check.**
  Scenario 7 holds, but a copied cookie keeps working for up to the whole time-out after the back office's last refresh even after the user signs out, twice ADR 0033's limit.
- **A download button in the back office that makes an API call first, which refreshes the token, and then opens the address.**
  It keeps ADR 0033's limit, but the fixed address would still fail when the back office is idle, so the spec would still need amending.
  The spec's main users cannot open the Settings section where the summary and its link are, so the button would need a dashboard in the Content section: a back-office extension, with its own tests, that each Umbraco upgrade can break.
- **Check that the user still holds a valid back-office token in OpenIddict's token store.**
  It works like the chosen option, per user, because the cookie names no token.
  It needs a direct reference to `OpenIddict.Abstractions`, a new dependency under ES-015, which the owner chose not to add.
- **Keep authenticating the scheme, and stop the handler renewing on the list's path.**
  Tried first: a check on the path missed the address with a trailing slash, which routing sends to the list, and it would stop working silently if anything replaced the scheme's events.
- **Record a sign-out from `UserLogoutSuccessNotification` alone.**
  Tried first: it names no user once the sign-in cookie has expired, which is after twenty minutes of work by default.
- **Accept the cookie for its whole life, read its ticket without the handler, and refuse one issued before the user's last sign-out, recorded at both sign-out steps (chosen).**

## Decision

The age part of rule 2 of ADR 0033 is replaced by these rules; the list's other checks are unchanged.

1. The list accepts a ticket that has not expired and is no older than the back-office time-out, so an idle back office passes for as long as its session lasts.
2. The list never renews the cookie.
   It reads the ticket from the request's exposed cookie with the scheme's own cookie manager and data protection, instead of authenticating the scheme, so nothing on its request renews the cookie, whatever address reaches it.
   It checks the ticket's expiry itself.
   A refused cookie is left in the browser, where it stays refused.
3. The Governance library keeps the time of each user's last sign-out in Umbraco's key-value store, in the site database, under `UmbracoSample.Governance.SignedOut.<user id>`, and every instance of the site reads it.
   It records a sign-out at both of the back office's steps:
   - whenever the exposed scheme is signed out on a form post, as Umbraco does on a token revocation, for the user the request's exposed cookie names, if the list would still accept that cookie on its age (rule 1), through the scheme's `OnSigningOut` event, which the host wraps after Umbraco configures the scheme (Umbraco sets no events on it);
   - on `UserLogoutSuccessNotification`, for the user it names.

   A write that fails is logged as an error and does not fail the sign-out: failing it would stop Umbraco deleting the cookie in the browser that signs out, or revoking the user's tokens in its own handler of the same notification.
4. The list refuses (401) a ticket issued, in whole seconds, at or before the user's last sign-out.
   A value it cannot read refuses every ticket of that user, until their next sign-out rewrites it.

No new dependency is added: the notification and the key-value store are part of `Umbraco.Cms.Core`, which the approved `Umbraco.Cms.Web.Common` brings in, and the cookie types are part of ASP.NET Core.

## Consequences

- An editor gets the list for as long as their back-office session lasts, idle or not: the time-out after the back office's last token refresh, twenty minutes by default.
  After that the back office has timed out as well.
  US4 scenario 7 holds as written, and DEV-030 is closed.
- A copied cookie works until the time-out after the back office's last token refresh, up to twenty minutes by default, twice ADR 0033's limit, unless the user signs out first.
  A sign-out through the back office ends every earlier copy at once, on every instance, whenever the user signed in.
  A session that times out, or a tab closed without signing out, sends no sign-out, so a copy taken before then keeps working until it expires.
  Threat model 0002, T18, records this residual, which the owner accepted with this decision.
- (Re-confirmed by the owner on 2026-12-18.) The check is per user, not per session, because the cookie names no session.
  When the end-session endpoint knows the user, Umbraco also revokes all their tokens, so their other open back offices are signed out at their next call.
  When it does not, their other open back offices stay signed in, and the list refuses those back offices' cookies until their next token refresh re-issues them.
- (Re-confirmed by the owner on 2026-12-18.) Anyone who holds a current copy of a user's exposed cookie can post a token revocation with it and so record a sign-out for that user, which refuses that user's cookies issued before it, the user's own included, until their back offices next refresh their tokens.
  A link or redirect from another site cannot, because the browser sends the cookie there only with a GET, and an expired or stale copy records nothing.
- (Re-confirmed by the owner on 2026-12-18.) A sign-out that cannot be written, such as while the database cannot be reached, is logged as an error, and a copy taken before it then works until it expires, as after a time-out.
- (Re-confirmed by the owner on 2026-12-18.) A clock ahead on the instance that issued a cookie, or behind on the one that records a sign-out, can let a copy issued just before the sign-out pass, by the size of the difference.
- A disabled or locked-out user, a password change and a user without the Content section are still refused on every request, as ADR 0033 decides.
- The key-value store holds one row per user who has signed out, with only the time, replaced on each sign-out (ES-058).
  It is personal data of low sensitivity, a staff member's last sign-out time keyed by their user id, owned like the rest of the site database by the site's owner.
  Umbraco 17 refuses to delete a user who has signed in, so the row lives as long as the user it belongs to.
- Each request for the list reads one more row from the database.
- Recording a sign-out at the revocation step relies on Umbraco signing the exposed scheme out there and on the scheme's events not being replaced.
  An integration test revokes a token on the real host without the sign-in cookie and checks that the earlier cookie is refused; it failed with the event wrapper removed, so an upgrade or package that breaks either fails it.
  Reading the ticket relies on the scheme keeping its ticket in the cookie, not in a session store; a ticket from a session store carries no user id and is refused.
  Reading the ticket also skips the scheme's `OnValidatePrincipal` event.
  Umbraco 17.9.0 sets none on this scheme, and a unit test checks the scheme as Umbraco's own options class configures it; a later Umbraco that validated the principal there would not be asked by the list, so an upgrade that changes `ConfigureBackOfficeExposedCookieOptions` must be checked against this decision.
