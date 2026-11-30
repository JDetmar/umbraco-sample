# 0022. Run the MAP stub in dev and turn the lead form on there

- Status: Accepted by the owner on 2026-11-30 (project thread, recorded in the pull request that adds this ADR)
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
- **The stub must be reachable from the site and from nowhere else.** Its test controls (`/stub/leads`, `/stub/outage`) have no authentication.

## Alternatives considered

- **Keep the form off in dev (status quo).** Nothing new is exposed, but the form is never exercised behind a real ingress, and the first deployed run would be on a later environment.
- **A separate stub image.** Cleaner separation, but a second image to build, sign, scan and pin, and a second digest for CD to carry.
- **The stub inside the site process (a discard client).** No extra app, but the site would ship code that pretends to send leads, and the real HTTP path, timeouts and API key would go untested.
- **The stub as an internal-only container app from the site image (chosen).** The site image already carries an extra entry point (`tools/database-user`, ADR 0017); the stub is published beside it as `tools/map-stub`. One image, one digest, and the site talks to it over real HTTPS with a real API key.

## Decision

- The site image includes the stub at `tools/map-stub`.
- A `mapStub` stack setting, true only in `Pulumi.dev.yaml`, declares `<site>-map`. It is a container app from the same image digest, with **internal** ingress only (`External = false`, HTTPS, no plain HTTP). It scales from 0 to 1, as its store is in memory.
- With `mapStub`, the site gets `Leads:Enabled=true`, `Leads:Map:BaseAddress=https://<site>-map.internal.<environment domain>/`, the API key and `Leads:Edge:TrustIngressForwardedFor=true`.
- `SiteSettings.Validate` refuses `mapStub` outside dev or with the edge on. The site refuses to start with both a Front Door ID and `TrustIngressForwardedFor`, because behind an edge the ingress's last entry is the edge.
- With `TrustIngressForwardedFor`, `ClientIdentity` uses the **last** `X-Forwarded-For` entry. The Container Apps ingress appends the address it received the connection from, so a visitor can add entries in front but cannot replace the last one.
- **The API key** is derived from the imaging HMAC key (HMAC-SHA256 with a fixed label), stored in Key Vault as `map-stub-api-key`, and reaches both apps only as a Key Vault reference. This needs no new package and no secret set by hand. The key guards a stand-in that keeps nothing worth taking; a real MAP gets its own key, set by the owner, and the derived key is removed with the stub.
- A seeded **Contact** page carries the form, so the dev site has a form to use. Its intro says messages go to a stand-in and are not kept.

## Consequences

- The form is public in dev without a WAF or HSTS (threat model 0001, R2). The owner accepted this for dev only on 2026-11-30. Dev uses synthetic content only, and the stub keeps only idempotency keys and consent fields, in memory, and forwards nothing, so a submission's personal data is not stored anywhere.
- Rate limiting in dev is per visitor address again, per replica. A visitor behind a shared address (a NAT) shares a bucket, as with Front Door.
- The stub's test controls are reachable from anything inside the Container Apps environment. Only the site runs there.
- Costs: the stub scales to zero; a single 0.25 vCPU replica while in use.
- Revisit when a real MAP is chosen (threat model 0001, D4), when Front Door is added, or before staging or prod: `mapStub` cannot be set there.
