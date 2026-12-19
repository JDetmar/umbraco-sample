# Rules for the deps review in this repository

`deps` merges a Dependabot pull request here when you answer `VERDICT: safe` and its update is a patch or minor (ADR 0038). Your verdict.md is posted on the pull request as the review record.

## In verdict.md

Before the VERDICT line, add this section, with the evidence filled in from the diff and the checks:

## Engineering standard
- ES-016 (update discovery): proposed by Dependabot; release notes read in this review.
- ES-013 (pinned versions): <which lock files, global.json lines or image digests changed, and which lock files the deps fix-up commit regenerated>; CI restores in locked mode.
- ES-028 (separate reviewer): this review ran in a separate context from the change's author (Dependabot).

## Answer VERDICT: risky, whatever the checks say, when

- The update bumps the Spec Kit lock (tools/spec-kit): it also needs `make spec-kit-refresh` on the same branch.
- It bumps @playwright/test or the Playwright image (e2e/Dockerfile) alone: both must land in one pull request.
- It bumps the dotnet/sdk image without the same SDK version in global.json.
- It changes a package's major version, even where Dependabot calls it minor.
- The release notes mention a security fix that needs a configuration change here, or a breaking change in an API this repository calls.
