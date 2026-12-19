# 0038. Unattended merge of safe Dependabot updates

- Status: Accepted
- Date: 2026-12-18
- Decider: owner
- Clauses: ES-019, ES-016, ES-028, ES-040, ES-054. Amends ADR 0035, which says factory runs never merge.

## Context

Dependabot proposes updates daily for NuGet and the site's base images and weekly for npm and Actions (ES-016). Each pull request waits until the owner merges it, so routine patch releases sit for days and arrive in batches. The owner runs his other systems by GitOps, where routine image updates land without a person, and wants this repository to work the same way.

Since ADR 0036, a pull request merges once its own required checks pass. The factory's `deps` workflow, which runs outside this repository as the My-Fabro GitHub App, already reviews each Dependabot pull request: it reads the result of the required checks, and an agent in a separate context from the change's author reads the release notes, the diff and how this repository uses the package, then answers `VERDICT: safe`, `risky` or `breaking`. ADR 0035 lets factory runs open pull requests but never merge.

## Alternatives considered

- **The owner merges every Dependabot pull request, with `deps` labelling the safe ones `deps:safe`.** Nothing merges without the owner, and routine updates keep waiting for him.
- **GitHub auto-merge from an Actions workflow, using `dependabot/fetch-metadata` for patch and minor updates.** No agent, but nobody reads the release notes. A merge made with `GITHUB_TOKEN` starts no workflow, so `main`'s own CI run and the dev deploy (ADR 0013) would not run for it unless the workflow held another App token.
- **A GitHub Actions workflow that regenerates lock files on Dependabot's branches with its own GitHub App key** (pull request 200, drafted as ADR 0037). It covers lock files only, needs a second App key stored in this repository, and races `deps` when both push to the same branch. Not taken: `deps` already checks out every Dependabot branch, so it does the rebuilding too.
- **`deps` merges safe patch and minor updates, within stated conditions, and does the fix-ups those updates need.** Chosen.

## Decision

The factory's `deps` workflow may merge a Dependabot pull request without asking when all of these hold:

1. Its author is `dependabot[bot]`, every commit on its branch is either Dependabot's own (signed by GitHub) or a `deps` fix-up commit, and Dependabot's commit metadata marks every update in it as a patch or minor version, or as a digest-only image update. Majors are never merged this way: they go to the owner, or become a `factory:ready` issue when they break the build.
2. It changes nothing under `.github/workflows/`. The App has no Workflows permission, and Actions updates stay with the owner.
3. Every required check is green on its head commit, and the merge is pinned to that commit (`--match-head-commit`), so nothing pushed after the checks can land.
4. The separate-context review answered `VERDICT: safe`, and is posted as a comment on the pull request that lists the ES clauses with evidence. The comment takes the place of the PR-body condition in CLAUDE.md, because Dependabot writes the body.
5. It is none of the cases `.factory/deps-rules.md` sends to the owner.

Dependabot only finds updates; `deps` does the rebuilding they need. It runs `.factory/deps-fixup.sh`, always the copy on `main`, in the pull request's checkout, and pushes what it changes to the Dependabot branch as one commit marked `[dependabot skip]`, so Dependabot keeps rebasing the branch. The script regenerates every NuGet lock file in both solutions (Dependabot rewrites only those of the projects that reference a package directly, and CI restores in locked mode) and sets the AppHost's Aspire CLI version. It may change nothing but `packages.lock.json` files and the AppHost project; anything else is reverted and the pull request goes to the owner. When an update moves the .NET SDK or Node past what the factory's sandbox image carries, the script hands the pull request to the owner, who rebuilds the image first. The fix-up push starts CI again, and `deps` decides on a later run, from the checks on the new head. Merges are squash merges.

## Consequences

- Routine patch and minor updates land within a day of their checks passing, without the owner.
- Each merge deploys dev through CD (ADR 0013), as any merge to `main` does. Prod is not affected.
- An update that passes every check but misbehaves reaches dev without a person looking. It is reverted with one commit, and `deps` stops on the same update next time only if the reviewer is told why, through the repository's factory wiki.
- Majors, Actions updates and the listed special cases still reach the owner, labelled `deps:needs-justin` with the reason in a comment.
- No lock-file workflow and no second App key live in this repository. The rebuilding runs in the factory's sandbox, with the My-Fabro App's token.
- Revisit when a `deps` merge has to be reverted, when Dependabot changes its commit metadata, or when a staging or prod environment deploys from `main`.
