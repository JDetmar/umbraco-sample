# Contract: the scheduled governance signal for operator monitoring

**Spec**: FR-021, US3 scenarios 8 and 9, SC-010 | **Research**: R11 | **Threat model**: 0002, T19

## Producer

A recurring background job in every host, every 24 hours, first run three minutes after start, on the `Single` or `SchedulingPublisher` server role only.
Each run evaluates every site from the published cache, with a two-minute deadline.
The first-run delay is a setting, `Governance:Check:FirstRunDelay` (default three minutes), so the integration tests can shorten it.
On shutdown the run's token is cancelled; the run stops, keeps the previous values and logs no error, and the next start runs it again after the delay (ES-046).

## Metrics (OpenTelemetry meter `UmbracoSample.Governance`)

| Instrument | Kind | Unit | Tags | Value |
|---|---|---|---|---|
| `governance.pages` | Observable gauge | `{page}` | `site` = site root key; `finding` = `no_owner`, `overdue` or `due_soon` | Pages with that finding at the last run |
| `governance.errors` | Observable gauge | `1` | `site` = site root key; `error` = `start_date_unset` or `home_page_no_owner` | 1 while the error holds at the last run, else 0 |

Rules:

- Before the first run, and whenever the last successful run is more than 25 hours old, the gauges report nothing, so a stuck or failing job goes quiet rather than repeating stale values.
- While the start date is unset, no page has a due date (data-model.md *Due date*), so `governance.pages` reports `no_owner` only, and `governance.errors{error=start_date_unset}` is 1 (US3 scenario 9); the summary and the export follow the same rule.
- Tag values are bounded: per site, three findings and two errors (ES-030).
- No tag or value contains an owner name, email address, user id, page name or address (ES-025, SC-010).

## Logs

Per run and site: one Information line, `Governance check for site {SiteKey}: {NoOwner} no owner, {Overdue} overdue, {DueSoon} due soon`, and one Error line per error, `Governance check for site {SiteKey}: {Error}`.
A run that fails or passes its deadline logs one Error line with the exception type and keeps the previous values (ES-034).

## Delivery

`UmbracoSample.ServiceDefaults` adds the meter to the metrics pipeline: Application Insights in Azure (the existing Azure Monitor exporter), the Aspire dashboard locally.
The log lines go to standard output, which Container Apps sends to the Log Analytics workspace, as for every other log line of the site.
No message is sent to owners.

## Alert (infrastructure, stacks with the availability test on)

One log alert rule on the Application Insights metrics, to the existing action group, declared only where that action group is (`uptimeTest: true`, today prod).
A stack that scales to zero, such as dev, runs the job only while the app is awake and gets no governance alert (research R11).

- fires when any `governance.errors` value is 1 in the last hour, or no `governance.pages` value arrived in the last two hours;
- evaluated hourly;
- counts are not alerted on (research R11).

## Tests that hold this contract

- Unit: the job publishes the expected gauge values for a given set of rows, with a hand-written fake `TimeProvider` like `tests/UmbracoSample.Leads.Tests/TestTime.cs`; a failed run keeps the previous values and logs an error; a run cancelled by shutdown keeps the previous values and logs no error; values older than 25 hours are no longer reported.
- Integration: the hosts run out of process, so the test reads what they export.
  The fixture points both hosts' OTLP exporter at the MAP stub's sink (`tests/UmbracoSample.Integration.Tests/SiteFixture.cs`, as it does for the flagship's spans), with a short metric export interval and the job's first-run delay set to a few seconds through `Governance:Check:FirstRunDelay`.
  The test waits for the per-site log line, compares its counts with the seeded state, finds `governance.pages` in the exported metrics, and searches the sink for `@`, each seeded owner's user name and id and each seeded page name, and finds none.
- Infrastructure mock test: the alert rule exists, targets the action group, and its query names both instruments.
