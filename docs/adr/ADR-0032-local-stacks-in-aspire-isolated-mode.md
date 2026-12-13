# 0032. Local stacks beside each other in Aspire's isolated mode, found through the Aspire CLI (amends 0012)

- Status: Accepted by the owner on 2026-12-12 (project thread, "i approve adr 32", on PR #171)
- Date: 2026-12-12
- Decider: owner
- Clauses: ES-019, ES-052, ES-053, ES-001, ES-024
- Amends: ADR 0012 (the consequence that CI and `make run` both start the stack with plain `dotnet run`)

## Context

Several checkouts of this repository, such as git worktrees for parallel agent sessions, need their own local stack at the same time.
Every port of a stack was fixed: the sites' from their launch profiles and the dashboard's from the AppHost's, so a second checkout could not start one (issue #162).
The e2e, Lighthouse and smoke targets assumed the default stack's ports, so in a second checkout they silently tested the first checkout's site (issue #163).
The admin password for the unattended install comes from the AppHost's user secret and must never be passed on a command line or in the environment, which would override the owner's password.

## Alternatives considered

- **A port base in the AppHost (`make run PORT_BASE=<base>`):** the AppHost computes six ports from one number, checks them for clashes and writes the dashboard's settings into its own configuration, and the test targets derive their target from the same number.
  It worked, but it is custom code for what the Aspire CLI already does, and every user has to pick a free base and give the same one to every target.
- **Aspire's isolated mode for every start:** `aspire run --isolated` randomises every port and copies the user secrets.
  Nothing to choose, but the first checkout also loses the stable URLs that bookmarks, the documentation and CI's readiness loop use.
- **Isolated mode on request, and the test targets find the stack through the Aspire CLI (chosen).**

## Decision

`make run` and `make schema` call the Aspire CLI directly, `dotnet aspire run --apphost src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj`, which is what Aspire 17's `dotnet run` delegates to.
With `ISOLATED=1` they add `--isolated`: the sites, the dashboard and its endpoints get random ports on each start, and the AppHost reads a temporary copy of its user secrets, so the admin password is the owner's with nothing on a command line; stopping the stack removes the copy.
Without it, the launch profiles' fixed ports apply as before.
Any other value of `ISOLATED` stops make.

The e2e, Lighthouse and smoke targets find the stack this checkout runs with `aspire describe --apphost <this checkout's AppHost>` (`scripts/local-stack.mjs`).
The CLI answers only for an AppHost started from that path, and prints nothing when none runs, so the targets fail and name the checkout instead of falling back to a default port.
Every run prints the stack it tests.
`E2E_BASE_URL` with `E2E_MULTISITE_PORT`, or `make smoke URL=`, names another stack explicitly.

CI keeps starting its stack with `dotnet run --launch-profile http`, which goes through the same `aspire run`, because it passes a throwaway admin password and needs the plain-HTTP profile; its `make e2e` and `make lighthouse` find that stack the same way.

## Consequences

- No port arithmetic, clash check or dashboard override in the AppHost: the vendor-supported mechanism does that job.
- An isolated stack's URLs change on every start; the CLI prints the dashboard's, and the dashboard lists the sites'.
- A second stack started without `ISOLATED=1` fails on the fixed ports, as before; nothing silently tests the wrong stack.
- The test targets now need the pinned Aspire CLI (`make restore`) and fail if run before the stack has started.
- The targets depend on the JSON that `aspire describe` prints (Aspire CLI 17.0.1); an Aspire upgrade that changes it fails them loudly, and `scripts/test/local-stack.test.mjs` holds the shape read.
- One checkout runs one stack: the CLI stops a running instance from the same path before it starts another, isolated or not.
