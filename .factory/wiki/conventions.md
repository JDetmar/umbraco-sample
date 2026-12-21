# Conventions
- CLAUDE.md binds every run: read it before planning. This repository is public, so issues, commits, wiki pages and pull requests stay technical.
- Proof of done: `bash .factory/test.sh`, which runs `make validate` (lock files, formatting, front-end build and tests, Release build, fast tests, infrastructure tests, secret scan). Run `make format` before it when C# changed.
- The sandbox has no Docker: `make test-integration`, `make e2e`, `make image` and `make run` cannot run here. Name the CI jobs that cover the change in the plan instead.
- Factory issues stay below the spec threshold in CLAUDE.md. A change that needs a spec, an ADR, a new dependency (ES-015) or a ledger exception is a decision for the owner: the critique ends with `VERDICT: ask_justin`.
- Package versions live only in `Directory.Packages.props`; lock files are committed and restored in locked mode.
- A run opens a draft pull request and never merges; the owner merges (ADR 0035).
- `make lockfiles-check` (part of `make validate`) runs `git diff` against the index, so a lock file that changes on purpose (a new project reference) must be staged before `bash .factory/test.sh`, or the check fails.
- `docs/traceability.md` mirrors the ledger: a clause's status there must equal its status in `docs/engineering-conformance.yml` (`unknown` once the ledger lists it), and it may name only deviations the ledger still has, so a closed DEV id is removed from the row, not marked closed (`TraceabilityPolicyTests`).
