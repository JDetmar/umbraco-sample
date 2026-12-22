# Two docs still say the lead form is off on every deployed environment, but ADR 0022 turned it on in dev; issue 241's review found this and left it outside the change.
Kind: known-failure
Source: https://github.com/JDetmar/umbraco-sample/issues/241 ; .factory/run/review.md ("Outside this change"); docs/components/form.md:15; docs/traceability.md:85 (ARC-06); infra/UmbracoSample.Infra/SiteInfrastructure.cs:905; infra/UmbracoSample.Infra.Tests/SiteInfrastructureTests.cs:137; docs/adr/ADR-0022-map-stub-in-dev.md

- Line 15 of `docs/components/form.md` says `Leads:Enabled` is "off by default and on every deployed environment until the edge exists". The ARC-06 row in `docs/traceability.md` says "The form stays off on deployed environments until the edge exists".
- On `main`, the Pulumi program sets `Leads__Enabled=true` for the dev stack, pointed at the internal MAP stub, and an infra test asserts it. ADR 0022 accepted R2 for dev only. Threat model 0001's step-4 paragraph already says "so the form is on in dev".
- ADR 0022's own context line ("is off on every deployed environment") is history in an accepted ADR, so leave it alone.
- No test reads these docs, so `make validate` and CI both pass with the wrong text.
- What a later run should do: fix both lines in one small docs pull request, or in any run that already edits `form.md` or ARC-06. Say "on in dev with the MAP stub (ADR 0022), off in prod until the edge exists". Don't fix it inside an unrelated issue unless that issue allows it. Issue 241's review kept it out of scope as a Consider (ES-037).
