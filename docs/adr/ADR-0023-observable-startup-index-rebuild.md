# 0023. Make the start-up index rebuild observable

- Status: Proposed
- Date: 2026-11-30
- Decider: owner (chose this option in the project thread on 2026-11-30; accepts this record on merge)
- Clauses: ES-019, ES-030, ES-043, ES-007

## Context

About a minute after a cold boot, Umbraco rebuilds every Examine index (`RebuildOnStartedHandler`). The rebuild clears
each index before it fills it again, so for a few seconds listings, the office finder and search come back empty.
Umbraco queues that rebuild on a background thread and returns, and nothing outside its rebuilder can tell when it
has finished.

The integration tests and the Playwright global setup handled this by sleeping 75 seconds after the site started. That
is safe on a fresh site, but it is pure waiting on a site that has been up for a while, and local verification paid it
6 to 8 times per pull request. After a deploy, nothing reports when listings are complete either.

## Alternatives considered

- **Keep the fixed sleep.** Simple, but it wastes time on every warm run, and it is a guess that larger content could
  outgrow.
- **A test-only opt-out for warm sites.** Fast, but it relies on whoever runs the tests knowing the site's age. Getting
  it wrong gives a failing run, and nothing is gained for deploys.
- **Poll Umbraco's `IIndexRebuilder.IsRebuildingAsync`.** Not reliable. It is false during the one-minute delay and
  before the rebuild starts, and a small site rebuilds faster than any poll.
- **Replace Umbraco's handler with one that does the same rebuild and records its phase (chosen).**

## Decision

`StartupIndexComposer`, which runs after Umbraco's Examine composer, removes `RebuildOnStartedHandler` and registers
`TrackedStartupIndexRebuildHandler`. The new handler keeps Umbraco's behaviour:
- the same guards: the site must be running, and the rebuild runs once per process;
- the same one-minute delay;
- every index rebuilt on a cold boot, only empty ones otherwise.

The difference is that it awaits the rebuild on its own background task and records the phase: waiting, rebuilding,
complete, skipped or failed.

`/health/index` reports that phase: 200 once the rebuild has finished (or the instance does not rebuild), 503 before.
Like readiness, it returns only the overall status. It is tagged `not-for-readiness`, so readiness ignores it. A
cold-starting instance keeps serving pages during the rebuild, as before. Holding it out of rotation for that minute
would turn every scale-from-zero start into an outage.

If Umbraco stops registering `RebuildOnStartedHandler` (an upgrade renames or moves it), the composer throws at start-up
instead of leaving two rebuilds or none. A unit test pins that behaviour.

The integration tests and `e2e/global-setup.mjs` wait for `/health/index`, then for their fixture conditions. Neither
uses a fixed sleep any more.

## Consequences

- A warm local site starts tests at once. CI is unchanged, since its site is always fresh.
- This repository now owns a copy of Umbraco's start-up rebuild policy. Revisit it on every Umbraco upgrade: the
  composer fails loudly if the handler it replaces disappears, but a change to Umbraco's policy (for example its delay)
  would not be picked up automatically.
- The deploy smoke test could wait for `/health/index` before checking listings after a deploy. That is not done here,
  because it would add about a minute to every deploy, and it is worth deciding together with the post-deploy
  empty-listing behaviour.
