# 0030. Dev databases bill past the free allowance

- Status: Accepted by the owner on 2026-12-10 (project thread, "have to pay for it then"), after the sites-dev database paused for the rest of December; amends ADR 0010 and threat model 0002 (T7)
- Date: 2026-12-10
- Decider: owner
- Clauses: ES-019, ES-030, ES-047

## Context

ADR 0010 put each dev database on Azure SQL's free offer: 100,000 vCore-seconds of serverless compute and 32 GB of storage a month, per database.
It set the database to pause when the allowance runs out (`FreeLimitExhaustionBehavior = AutoPause`), so dev could never bill for compute.

A paused free-limit database stays paused until the first day of the next month.
The site cannot boot without its database: Umbraco fails to log in, and the container exits during start-up.

The sites-dev database used its December allowance by 2026-12-07.
From then on sites-dev served nothing.
The daily dev check failed on 2026-12-08, 2026-12-09 and 2026-12-10 (DEV-028), and the CD deploys of 2026-12-10 timed out waiting for a revision that could not start.
The dev database had used 88,179 of its 100,000 vCore-seconds by 2026-12-10 and would have paused in about three days, after which every merge to `main` would fail its deploy until January.

The allowance is small for how dev runs.
Each database runs at no less than 0.5 vCore while awake and pauses only after 60 idle minutes, so every wake-up costs at least 1,800 vCore-seconds.
Deploys, smoke tests, the daily dev check, the weekly restore test and visitors each wake it.

## Alternatives considered

- **Keep pausing at the limit.** No compute bill, but dev stops for the rest of any month in which it runs out, and CD fails on every merge until the month ends.
- **Shorten the auto-pause delay.** Each wake-up would cost less, so the allowance would last longer, but it brings back nothing already paused and does not guarantee the allowance lasts the month. It remains worth doing alongside this decision.
- **Leave the free offer for a paid tier.** Predictable, but every hour is billed, including the many hours a day dev is idle.
- **Bill past the allowance.** The first 100,000 vCore-seconds each month stay free; compute beyond them is billed at the serverless rate, and dev keeps running.

## Decision

Outside prod, the database keeps the free offer and bills compute past it: `FreeLimitExhaustionBehavior = BillOverUsage` in `infra/UmbracoSample.Infra/SiteInfrastructure.cs`.
The mock test `Dev_uses_the_free_database_allowance_and_bills_past_it_instead_of_stopping` asserts it.
Everything else ADR 0010 decided for the database stands: serverless, 0.5 to 1 vCore, auto-pause after 60 minutes, and the default 32 GB maximum size, which the free offer covers.
Prod is unchanged: it never used the free offer.

## Consequences

- Dev no longer stops when the allowance runs out.
- Dev now has a compute bill past the allowance. At the West US 2 list price of about $0.52 per vCore-hour, December's rates (about 4,000 vCore-seconds a day for dev and 10,000 for sites-dev) put the overage at roughly $10 and $30 for the rest of the month. A month in which a database never paused at 1 vCore would cost about $375 for that database.
- Nothing stops spend automatically. The stack's budget (ADR 0010) emails at 80% of actual spend and at 100% of forecast, and only notifies. If the subscription has a spending limit, reaching it disables every resource in the subscription, not only these databases.
- Watch: sites-dev used about 15,000 vCore-seconds a day in early December, which is a lot for a site with no real traffic. Finding and cutting what keeps it awake, and shortening the auto-pause delay, are the follow-ups that bring dev back inside the allowance.
- Revisit if a month's overage passes a stack's budget, or if the free offer's terms change.
