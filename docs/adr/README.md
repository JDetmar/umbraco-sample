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
| [0008](ADR-0008-security-headers-and-third-party-allowlist.md) | Security headers, content security policy and the third-party allowlist | Accepted |
| [0009](ADR-0009-redirect-map-and-domain-project.md) | Redirect map as a parsed file, and a domain project for real logic | Accepted |
| [0010](ADR-0010-azure-environment-design.md) | Azure environment design: Container Apps, Azure SQL, Key Vault and managed identity per environment | Accepted |
| [0011](ADR-0011-stay-on-lts-releases.md) | Stay on long-term support releases of .NET and Umbraco | Accepted |
| [0012](ADR-0012-aspire-17-and-cli.md) | Move to Aspire 17 with the CLI as a pinned local tool | Accepted |
| [0013](ADR-0013-continuous-deployment-to-dev.md) | Continuous deployment to dev | Accepted |
| [0014](ADR-0014-no-property-diff-in-ci-logs.md) | No Pulumi property diff in CI logs (amends 0013) | Accepted |
| [0015](ADR-0015-single-server-role-and-one-active-revision.md) | Single Umbraco server role and one active revision (amends 0004) | Accepted |
| [0016](ADR-0016-admin-bypass-for-a-single-maintainer.md) | Admin bypass of required checks for a single maintainer | Accepted |
| [0017](ADR-0017-database-user-job-in-the-network.md) | Create the site's database user from a job inside the network (amends 0010) | Accepted |
| [0018](ADR-0018-page-owner-and-review-date.md) | Page owner and review cycle, inherited down the tree | Accepted |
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

New records copy [template.md](template.md) and are named `ADR-NNNN-short-title.md`; a policy test checks the name and that this index lists the file.

## Numbering

Records 0001 to 0899 belong to this repository, and a new one here takes the next free number below 0900.
A repository built on this one, such as a fork or a clone that pulls from `main`, numbers its own records from 0900, so a catch-up from this repository never brings in a record with the same number as one of its own.
It lists them in a table of its own under a heading of its own at the end of this file, not in the first table, so a catch-up that adds a row to the first table does not conflict with its rows.
A policy test checks that the first table lists no record numbered 0900 or higher.
