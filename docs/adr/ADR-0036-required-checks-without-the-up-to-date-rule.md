# 0036. Required checks without the up-to-date rule

- Status: Accepted by the owner on 2026-12-18 (project thread, "Turn it off")
- Date: 2026-12-18
- Decider: owner
- Clauses: ES-019, ES-011, ES-012. Amends how ADR 0016 describes ruleset main-2.

## Context

Ruleset main-2 requires the six CI checks on `main`, and until now it also required each pull request to be up to date with `main` before it could merge (GitHub's strict status checks). Every merge therefore left every other open pull request out of date: each had to be updated, wait for CI again (about 7 minutes, longer with the e2e suite) and only then merge, one at a time.

Dependabot opens NuGet and image pull requests daily, and the factory opens its own (ADR 0035), so the owner was walking that update, wait and merge loop by hand several times a day. GitHub's merge queue, which tests each pull request against the latest `main` automatically, is available only for repositories owned by an organization, and this one is owned by a personal account.

## Alternatives considered

- **Keep the up-to-date rule.** `main` is only ever the exact commit a pull request tested, at the cost of the manual loop above.
- **Keep the rule and automate the loop.** A workflow updates the oldest pull request with auto-merge enabled after each push to `main`. Updates pushed with `GITHUB_TOKEN` start no workflow, so it needs a GitHub App token, with its own keys to manage (ES-024), and pull requests still merge one per CI cycle.
- **Move the repository to an organization** to get the merge queue. This changes the repository's address, which the Azure federated credentials, the container image paths and links depend on.
- **Drop the up-to-date rule and keep the six required checks.** Chosen.

## Decision

Ruleset main-2 keeps its six required checks and its admin bypass (ADR 0016), with the up-to-date setting turned off (`strict_required_status_checks_policy: false`). A pull request merges when its own head commit has passed the checks. The owner may turn on GitHub auto-merge for a pull request, so it merges as soon as its checks pass.

## Consequences

- Merges no longer wait for updates, and auto-merge works without anyone watching.
- Two pull requests that each pass on their own can combine into a failing `main`, for example a renamed method and a new caller of the old name. Changes to the same lines still conflict in Git and cannot merge.
- CI runs on every push to `main`, so such a break shows as a red `main` run within one CI cycle. Dev deploys only from a `main` commit whose validate, integration, image and e2e jobs passed, and only while it is the head of `main` (ADR 0013), so a combined break does not reach dev. It is fixed forward or reverted.
- Revisit if `main` goes red after a merge whose own checks were green more than rarely, or if the repository moves to an organization, where the merge queue gives back the guarantee without the manual loop.
