# 0022. Run the MAP stub in dev and turn the lead form on there

- Status: Accepted by the owner on 2026-11-30 (project thread decision card: deploy the stub to dev with the form on, accepting threat model 0001 R2 for dev only; recorded in pull request 70). The owner also accepted, on 2026-11-30, the cold-start amendment and the derived API key (project thread; recorded in pull requests 71 and 83).
- Date: 2026-11-30
- Decider: owner
- Clauses: ES-019, ES-024, ES-025, ES-027, ES-030
- Amends: threat model 0001 (R2 is accepted for dev only), ADR 0010 (one more container app in dev)

## Context

The lead form (threat model 0001) is built and tested locally against an in-memory MAP stand-in, `tests/UmbracoSample.MapStub`, and is off on every deployed environment.
Threat model 0001 kept it off until the edge (Front Door with WAF and HSTS, R2) and a shared key ring (R3) exist.
The key ring is built (ADR 0021). The owner does not intend to put Front Door in front of dev, and there is no real MAP: section 6 of the threat model already limits dev to a stub or a sandbox.
Without a deployed form, nothing shows the form working behind the Container Apps ingress: real TLS termination, the forwarded headers, the shared key ring across revisions, and a cold start.

Two things change without an edge:
- **The client address for rate limiting.** `ClientIdentity` trusts `X-Azure-ClientIP` only behind Front Door. Without it, the site sees the ingress as the peer, so every visitor would share one rate-limit bucket.
- **The stub must be reachable from the site and from nowhere else.** Locally it also serves unauthenticated test controls (`/stub/leads`, `/stub/outage`) and an OTLP sink (`/v1/{signal}`, `/stub/telemetry/search`) for the integration tests.

## Alternatives considered

- **Keep the form off in dev (status quo).** Nothing new is exposed, but the form is never exercised behind a real ingress, and the first deployed run would be on a later environment.
- **A separate stub image.** Cleaner separation, but a second image to build, sign, scan and pin, and a second digest for CD to carry.
- **The stub inside the site process (a discard client).** No extra app, but the site would ship code that pretends to send leads, and the real HTTP path, timeouts and API key would go untested.
- **The stub as an internal-only container app from the site image (chosen).** The site image already carries an extra entry point (`tools/database-user`, ADR 0017); the stub is published beside it as `tools/map-stub`. One image, one digest, and the site talks to it over real HTTPS with a real API key.

## Decision

- The site image includes the stub at `tools/map-stub`.
- A `mapStub` stack setting, true only in `Pulumi.dev.yaml`, declares `<site>-map`. It is a container app from the same image digest, with **internal** ingress only (`External = false`, HTTPS, no plain HTTP). It scales from 0 to 1: at most one, as its store is in memory; cold starts are accepted (see Consequences).
- The deployed stub serves only `/leads`, `/leads/lookup` (both need the API key) and `/stub/health`. The test controls and the OTLP sink are mapped only when `MapStub:TestControls` is true, which only the AppHost sets. Its store holds at most 10,000 keys.
- The stub has **its own managed identity**, granted *Key Vault Secrets User* on its API-key secret only. It cannot reach the site's database, media, key ring or other secrets.
- With `mapStub`, the site gets `Leads:Enabled=true`, `Leads:Map:BaseAddress=https://<site>-map.internal.<environment domain>/`, the API key and `Leads:Edge:TrustIngressForwardedFor=true`.
- `SiteSettings.Validate` refuses `mapStub` outside dev or with the edge on. The site refuses to start with both a Front Door ID and `TrustIngressForwardedFor`, because behind an edge the ingress's last entry is the edge.
- With `TrustIngressForwardedFor`, `ClientIdentity` uses the **last** `X-Forwarded-For` entry. The Container Apps ingress appends the address it received the connection from, so a visitor can add entries in front but cannot replace the last one.
- **The API key** (chosen by the owner on 2026-11-30 over a generated value from a new package or a secret set by hand, on the basis that the stub is used only for dev and testing) is derived from the imaging HMAC key (HMAC-SHA256 with a fixed label), stored in Key Vault as `map-stub-api-key`, and reaches both apps only as a Key Vault reference. This needs no new package and no secret set by hand. The key guards a stand-in that keeps nothing worth taking; a real MAP gets its own key, set by the owner, and the derived key is removed with the stub.
- A seeded **Contact** page carries the form, so the dev site has a form to use. Its intro says messages go to a stand-in and are not kept.
- The dev smoke test (after each deploy and in the daily check) posts one synthetic lead from the Contact page and requires the thank-you, which proves the stub's internal address, TLS and API key. It tries up to three times, 45 s apart, so a cold stub does not fail it.

## Consequences

- The form is public in dev without a WAF or HSTS (threat model 0001, R2). The owner accepted this for dev only on 2026-11-30. Dev uses synthetic content only, and the stub keeps only idempotency keys and consent fields, in memory, and forwards nothing, so a submission's personal data is not stored anywhere.
- Rate limiting in dev is per visitor address again, per replica. A visitor behind a shared address (a NAT) shares a bucket, as with Front Door.
- The stub's API is reachable from anything inside the Container Apps environment: the site, the stub and the database user job during `up`. It needs the API key.
- **Checked on dev on 2026-11-30, after the first deploy:**
  - *Forged `X-Forwarded-For`:* four posts from one browser within about a minute, each with a different forged header of valid documentation addresses (`203.0.113.x`, one with a second address `198.51.100.x` after it): the first three got the thank-you and the fourth got 429. So the last entry is set by the ingress, not the visitor, and a forged header does not move a visitor to a new bucket. Two separate header lines, which a browser cannot send, were left open then and checked with curl on 2026-12-22, on dev and sites-dev, through the search rate limit, which reads the client with the same `ClientIdentity`: once a client was over the limit, a search with two forged `X-Forwarded-For` lines still got 429.
  - *Cold start:* after about 30 minutes idle, the first page load took 30 s (the site's own cold start), and the next two posts each ran out the site's 10-second MAP budget and showed "We may already have your details. Please wait a few minutes before you send them again." That is the "outcome unknown" result: the site could not tell whether the stub got the lead. A post about 30 s later took 0.1 s. Most likely the stub was still starting; no platform logs were read to separate that from a slow first outbound call from the cold site.
  - *Amended 2026-11-30, accepted by the owner (project thread decision card, recorded in pull request 71):* the stub keeps scaling to zero, and cold starts are accepted. The first one or two posts after idle can show the wait notice while the stub starts. The alternative, one replica always running, would cost roughly $4-6 a month at the Consumption idle rate before the free allowance (which the site shares; confirm with the pricing calculator), a fifth to a quarter of the $20 dev budget.
- Costs: nothing while idle; one 0.25 vCPU, 0.5 GiB replica while in use.
- Revisit when a real MAP is chosen (threat model 0001, D4), when Front Door is added, or before staging or prod: `mapStub` cannot be set there.
