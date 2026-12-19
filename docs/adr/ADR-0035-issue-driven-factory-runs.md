# 0035. Issue-driven factory runs, gated on make validate

- Status: Accepted
- Date: 2026-12-18
- Decider: owner
- Clauses: ES-019, ES-028, ES-040, ES-053, ES-054

## Context

The owner runs a self-hosted Fabro workflow, the factory, outside this repository. A run takes the oldest open issue labelled `factory:ready`, has one agent write a plan and a second agent, in a separate context, critique it for up to three rounds, and hands unresolved disagreements to the owner. Once they agree, the first agent builds the change, a command decides whether it is done, the second agent reviews the diff, and the run opens a draft pull request.

The workflow is shared across repositories, so each repository supplies a small contract: the command that proves the work is done, an optional setup command, a place for the notes runs leave for later runs, and the labels. The runs execute in a container without Docker.

## Alternatives considered

- **No factory runs here.** Agents keep working only in interactive sessions. Nothing changes, and small, well-specified issues keep waiting for the owner to start a session.
- **Gate on the whole CI suite inside the sandbox.** Integration, image and e2e tests need Docker, so the sandbox would need Docker-in-Docker or the host's socket: heavier, and a larger blast radius than the envelope allows for an unattended run.
- **Gate on `make validate`.** The same fast check CLAUDE.md requires before any handoff (ES-053); the Docker suites run in GitHub Actions on the pull request, as they do for every other change.

## Decision

Gate on `make validate`.

- `.factory/test.sh` runs `make validate` and is the run's proof of done; `.factory/setup.sh` runs `make restore`.
- `.factory/wiki/` holds the notes a run writes for later runs, committed in the same pull request as the change, so the owner reviews them with it. `.factory/run/` holds a run's scratch files and is ignored.
- The labels are `factory:ready` (the owner queues an issue), `factory:running` (a run took it) and `factory:needs-justin` (the agents disagree and the owner decides).
- Runs act inside the delegation envelope in CLAUDE.md (ES-040, ES-054): they push a branch and open a draft pull request, and never merge. The author and the reviewer are separate agent contexts (ES-028), and the owner merges.
- Factory issues stay below the spec threshold; anything that needs a spec, an ADR, a new dependency or a ledger exception goes back to the owner.

## Consequences

- Small issues can reach a reviewed, validated pull request without the owner starting a session.
- The factory's container must carry the toolchain this repository pins: the .NET SDK in `global.json`, the Node version in `.nvmrc` and gitleaks for `make secrets`. A pull request that changes any of them also needs the factory's image rebuilt before the next run.
- Integration, image and e2e failures appear only in CI after the pull request opens, so the owner checks CI before merging a factory pull request.
- The wiki is agent-written and can drift; it is reviewed in each pull request and edited like any other file.
- Issues in this public repository are read by the agents as their task, so they carry the same content limits as the code: technical only.
