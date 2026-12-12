# 0030. Dev databases bill past the free allowance (amends 0010)

- Status: Accepted by the owner on 2026-12-10 (project thread, "have to pay for it then"), after the sites-dev database paused until January; amends ADR 0010 and threat model 0002 (T7)
- Date: 2026-12-10
- Decider: owner
- Clauses: ES-019, ES-023, ES-030, ES-047

## Context

ADR 0010 put each dev database on Azure SQL's free offer: 100,000 vCore-seconds of serverless compute and 32 GB of storage a month, per database.
It set the database to pause when the allowance runs out (`FreeLimitExhaustionBehavior = AutoPause`), so dev could never bill for compute.

A paused free-limit database stays paused until the first day of the next month.
The site cannot boot without its database: Umbraco fails to log in, and the container exits during start-up.

The sites-dev database used its December allowance by 2026-12-07.
From then on sites-dev served nothing.
The daily dev check failed on 2026-12-08, 2026-12-09 and 2026-12-10 (DEV-028), and the CD deploys of 2026-12-10 timed out waiting for a revision that could not start.
The dev database had used 88,179 of its 100,000 vCore-seconds by 2026-12-10 and would have paused in about three days.
After that, every merge to `main` would have failed its deploy until January.

The allowance is small for how dev runs.
Each database runs at no less than 0.5 vCore while awake and pauses only after 60 idle minutes, so every wake-up costs at least 1,800 vCore-seconds.
Deploys, smoke tests, the daily dev check, the weekly restore test and visitors each wake it.

## Alternatives considered

- **Keep pausing at the limit.** No compute bill, but dev stops for the rest of any month in which it runs out, and CD fails on every merge until the month ends.
- **Shorten the auto-pause delay.** Each wake-up would cost less, so the allowance would last longer.
  It brings back nothing already paused and does not guarantee the allowance lasts the month.
  It remains worth doing alongside this decision.
- **Leave the free offer for a paid tier.** Predictable, but every hour is billed, including the many hours a day dev is idle.
- **Bill past the allowance.** The first 100,000 vCore-seconds each month stay free; compute beyond them is billed at the serverless rate, and dev keeps running.

## Decision

Outside prod, the database keeps the free offer and bills compute past it: `FreeLimitExhaustionBehavior = BillOverUsage` in `infra/UmbracoSample.Infra/SiteInfrastructure.cs`.
The mock test `Dev_uses_the_free_database_allowance_and_bills_past_it_instead_of_stopping` asserts it.
Everything else ADR 0010 decided for the database stands: serverless, 0.5 to 1 vCore, auto-pause after 60 minutes, and Azure's default maximum size of 32 GB, which the free offer covers.
Prod is unchanged: it never used the free offer.

## Consequences

- Dev no longer stops when the allowance runs out.
  The first deploy after this change must show that the paused sites-dev database comes back: the CD smoke test of `sites-dev` passing is the evidence.
- Dev now has a compute bill past the allowance.
  The list price is $0.521758 per vCore-hour (Azure Retail Prices API, meter "General Purpose - Serverless - Compute Gen5", West US 2, read on 2026-12-10).
  Measured rates from the databases' `free_amount_consumed` metric: dev used about 4,200 vCore-seconds a day from 2026-12-06 to 2026-12-10; sites-dev used about 10,900 a day from 2026-12-04 to 2026-12-06, and about 15,000 a day over 2026-12-01 to 2026-12-07, which includes its first deploys.
  At those rates the rest of December costs roughly $10 for dev and $30 to $45 for sites-dev.
- That forecast is above the sites-dev budget of $10 a month (`Pulumi.sites-dev.yaml`), so its budget alert is expected to fire this month.
  The budgets stay as they are until the owner decides otherwise: the alert firing is the signal to cut consumption (below) or raise the budget.
- Nothing stops spend automatically.
  The stack's budget (ADR 0010) emails at 80% of actual spend and at 100% of forecast, and only notifies.
  The bound is the database's 1 vCore maximum: a month in which a database never paused would cost about $375 for that database.
  If the subscription has a spending limit, reaching it disables every resource in the subscription, not only these databases.
- Watch: sites-dev's usage is high for a site with no real traffic.
  Finding and cutting what keeps it awake, and shortening the auto-pause delay, are the follow-ups that bring dev back inside the allowance.
- Revisit if a month's overage passes a stack's budget, or if the free offer's terms change.
