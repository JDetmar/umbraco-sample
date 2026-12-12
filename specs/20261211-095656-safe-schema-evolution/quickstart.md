# Quickstart: manual checks for safe schema evolution

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md)

Automated tests cover the acceptance scenarios (see the plan's test map).
These checks are the ones no automated test can do, because they need the owner, a repository setting or a deployed environment.

## 1. The `prod/*` tag rule (owner, once)

1. The owner adds a tag ruleset for `prod/*` that lets only the owner create, update or delete such tags.
2. Check: from another account, or with a token that lacks bypass, `git push origin prod/2099-01-01.1` is refused.
3. Expected: the push fails with a ruleset message; no tag appears.

## 2. Marking a release (owner, each production deploy)

1. On the commit to deploy, run `scripts/tag-prod-release.sh --dry-run`.
2. Expected for a normal release: it prints the previous release, `kind: normal`, and the tag it would create.
3. Expected for a release that adds a contraction declaration and also changes a view or adds a schema item: it refuses and lists what is not allowed.
4. Expected for a contraction-only release: it asks for the environment and database, prints the restore point it will record, and creates the tag only without `--dry-run`.
5. After the push, the tag workflow's run is green.

## 3. Rollback on dev (owner, once, after the guard is deployed)

1. Merge an additive schema change, let CD deploy it, and enter a value in the new field in the dev back office, on a page you created there rather than a seeded one.
   Dev imports its seed content at every start, which would overwrite a value on a seeded page.
2. The owner deploys the previous image to dev by hand: `SITE_IMAGE` set to that image's digest, then `pulumi up` on the dev stack (`docs/infra-setup.md`).
   Agents do not run this step.
3. Expected: the site is ready and serves pages; `/health/schema` is Unhealthy and names the new field as held back; the field and its value are still in the back office.
4. Deploy the newer release again (the next merge to `main` does it through CD); `/health/schema` returns to Healthy.

## 4. Recovering one field (operator, only after a wrong contraction)

Follow the runbook in `docs/content-flow.md` ("Recovering a removed field").
The weekly restore drill on dev runs the same steps against copies (FR-017); check its latest run in Actions before relying on the runbook.
