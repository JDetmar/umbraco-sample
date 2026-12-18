# Conventions
- CLAUDE.md binds every run: read it before planning. This repository is public, so issues, commits, wiki pages and pull requests stay technical.
- Proof of done: `bash .factory/test.sh`, which runs `make validate` (lock files, formatting, front-end build and tests, Release build, fast tests, infrastructure tests, secret scan). Run `make format` before it when C# changed.
- The sandbox has no Docker: `make test-integration`, `make e2e`, `make image` and `make run` cannot run here. Name the CI jobs that cover the change in the plan instead.
- Factory issues stay below the spec threshold in CLAUDE.md. A change that needs a spec, an ADR, a new dependency (ES-015) or a ledger exception is a decision for the owner: the critique ends with `VERDICT: ask_justin`.
- Package versions live only in `Directory.Packages.props`; lock files are committed and restored in locked mode.
- A run opens a draft pull request and never merges; the owner merges (ADR 0035).
- Policy tests live in `tests/UmbracoSample.Repository.Tests` (e.g. `FactoryContractPolicyTests.cs` guards `.factory/test.sh` running `make validate` and `.gitignore` ignoring `.factory/run/`). Such tests should skip commented lines, keep Git-pattern leading whitespace, and say what to restore on failure.
- When an issue asks for proof that a test fails with a line removed, `make validate` does not produce it: remove each line in turn, run the test, and paste both failure outputs into the PR body (the review flags their absence).
