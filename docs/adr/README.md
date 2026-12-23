# Architecture decision records

Lightweight records of significant decisions (ES-019). Each records context, alternatives, decision and consequences. Accepted records are superseded by a new record, not rewritten.

| ADR | Decision | Status |
|---|---|---|
| [0001](ADR-0001-umbraco-17-lts.md) | Umbraco 17 LTS on .NET 10 | Accepted |
| [0002](ADR-0002-aspire-local-orchestration.md) | .NET Aspire for local orchestration and integration tests | Accepted |
| [0003](ADR-0003-pulumi-infrastructure.md) | Pulumi (C#) with Pulumi Cloud state for all Azure infrastructure | Accepted |
| [0004](ADR-0004-azure-container-apps-hosting.md) | Azure Container Apps for hosting | Accepted |
| [0005](ADR-0005-test-stack.md) | Test stack | Accepted |
| [0006](ADR-0006-dependency-policy.md) | Dependency policy | Accepted |
| [0007](ADR-0007-front-end-build.md) | Front-end build: design tokens and one stylesheet, built outside the image | Accepted |
| [0008](ADR-0008-security-headers-and-third-party-allowlist.md) | Security headers, content security policy and the third-party allowlist | Accepted; upload consequence amended for MP4 by 0039 |
| [0009](ADR-0009-redirect-map-and-domain-project.md) | Redirect map as a parsed file, and a domain project for real logic | Accepted |
| [0010](ADR-0010-azure-environment-design.md) | Azure environment design: Container Apps, Azure SQL, Key Vault and managed identity per environment | Accepted |
| [0011](ADR-0011-stay-on-lts-releases.md) | Stay on long-term support releases of .NET and Umbraco | Accepted |
| [0012](ADR-0012-aspire-17-and-cli.md) | Move to Aspire 17 with the CLI as a pinned local tool | Accepted |
| [0013](ADR-0013-continuous-deployment-to-dev.md) | Continuous deployment to dev | Accepted |
| [0014](ADR-0014-no-property-diff-in-ci-logs.md) | No Pulumi property diff in CI logs (amends 0013) | Accepted |
| [0015](ADR-0015-single-server-role-and-one-active-revision.md) | Single Umbraco server role and one active revision (amends 0004) | Accepted |
| [0016](ADR-0016-admin-bypass-for-a-single-maintainer.md) | Admin bypass of required checks for a single maintainer | Accepted; main-2 description amended by 0036 |
| [0017](ADR-0017-database-user-job-in-the-network.md) | Create the site's database user from a job inside the network (amends 0010) | Accepted |
| [0018](ADR-0018-page-owner-and-review-date.md) | Page owner and review cycle, inherited down the tree | Accepted; amended 2026-12-13 (publish warning, scheduled counts, two-step retirement of Review date, folders); export address amended by 0033 |
| [0019](ADR-0019-scheduled-restore-test-in-dev.md) | Scheduled restore test in dev | Accepted |
| [0020](ADR-0020-one-repository-for-a-standalone-site-and-a-shared-instance.md) | One repository for a standalone site and a later shared multi-site instance | Accepted |
| [0021](ADR-0021-shared-data-protection-key-ring.md) | One Data Protection key ring in Blob storage, wrapped by a Key Vault key (amends 0010) | Accepted |
| [0022](ADR-0022-map-stub-in-dev.md) | Run the MAP stub in dev and turn the lead form on there (amends 0010 and threat model 0001) | Accepted |
| [0023](ADR-0023-observable-startup-index-rebuild.md) | Make the start-up index rebuild observable (`/health/index`) | Accepted |
| [0024](ADR-0024-multi-site-host-and-hostnames-without-an-edge.md) | A multi-site host, and hostnames in dev without an edge (amends 0020) | Accepted |
| [0025](ADR-0025-shared-schema-through-usync-root-folders.md) | The shared schema through uSync root folders (implements 0024) | Accepted |
| [0026](ADR-0026-per-site-settings-keyed-by-site-name.md) | Per-site settings keyed by site name (amends 0020) | Accepted |
| [0027](ADR-0027-per-site-editor-groups-from-configuration.md) | Per-site editor groups from configuration (implements 0024) | Accepted |
| [0028](ADR-0028-apphost-on-microsoft-net-sdk.md) | The AppHost on Microsoft.NET.Sdk, and the SQL Server image on a fixed tag (amends 0012) | Accepted |
| [0029](ADR-0029-spec-kit-for-feature-specs.md) | Spec Kit as the per-feature spec workflow, under the standard and the framework | Accepted |
| [0030](ADR-0030-dev-databases-bill-past-the-free-allowance.md) | Dev databases bill past the free allowance instead of pausing (amends 0010) | Accepted |
| [0031](ADR-0031-schema-changes-under-the-startup-import.md) | Schema changes under the startup import: a guard, declared contractions in their own release, and field recovery (amends 0013, 0015 and 0019) | Accepted |
| [0032](ADR-0032-local-stacks-in-aspire-isolated-mode.md) | Local stacks beside each other in Aspire's isolated mode, found through the Aspire CLI (amends 0012) | Accepted |
| [0033](ADR-0033-governance-export-authentication.md) | The governance list's address, and authentication with Umbraco's exposed back-office cookie (amends 0018) | Accepted; ticket-age rule replaced by 0034 |
| [0034](ADR-0034-governance-list-cookie-lifetime-and-sign-out.md) | The governance list accepts the exposed cookie for its whole life, never renews it, and refuses one issued before the user signed out (amends 0033) | Accepted |
| [0035](ADR-0035-issue-driven-factory-runs.md) | Issue-driven factory runs, gated on `make validate`, opening draft pull requests the owner merges | Accepted; merging of safe Dependabot updates amended by 0038; no Docker in runs amended by 0040 once accepted |
| [0036](ADR-0036-required-checks-without-the-up-to-date-rule.md) | Required checks without the up-to-date rule, so pull requests merge without updating from `main` (amends 0016) | Accepted |
| [0038](ADR-0038-unattended-merge-of-safe-dependabot-updates.md) | The factory's `deps` workflow merges safe patch and minor Dependabot updates once their checks pass (amends 0035) | Accepted |
| [0039](ADR-0039-editor-uploaded-video-checked-at-upload.md) | Editors upload short MP4 video, checked at upload and served from the site's own origin (amends 0008) | Accepted |
| [0040](ADR-0040-docker-inside-factory-runs.md) | Factory runs have their own Docker, through Sysbox, for baselines, schema exports and integration tests (amends 0035) | Proposed |

New records copy [template.md](template.md) and are named `ADR-NNNN-short-title.md`; a policy test checks the name and that this index lists the file.

## Numbering

Records 0001 to 0899 belong to the reference implementation, and a new one in it takes the next free number below 0900.
A repository built on the reference implementation, such as a fork or a clone that pulls from it, numbers its own records from 0900.
A catch-up from the reference implementation then never brings in a record with a number that repository already uses.
A repository that numbered its own records below 0900 before this rule renumbers them from 0900 once, with every citation of them.
That repository lists its records in a table of its own under the last heading of this file, never in the first table.
A record of that repository that supersedes or amends a record of the reference implementation says so in its own row, and leaves that record and its row unchanged.
The reference implementation adds rows only to the first table and never edits the last heading or anything below it, so a catch-up does not conflict in this file.
The range covers one level: a repository built in turn on such a repository agrees its part of the range from 0900 with the repository it builds on.
A policy test checks that records below 0900 are indexed above the last heading, and records from 0900 only below it.
A per-repository prefix was rejected because it breaks the `ADR-NNNN` name and every citation, and a separate folder or index for downstream records because every check would need a second place to look.

## Records of repositories built on the reference implementation

The reference implementation leaves this section empty; a repository built on it adds its own index table below this line.
