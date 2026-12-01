# Dependency register

Each dependency records the ES-015 justification: maintenance health, transitive footprint, licence, security and exit cost. Nothing is added to the repo until it is approved here.

Health and licence notes are from current knowledge and are re-verified when each package is pinned (ES-013). Versions are pinned in lock files, `global.json` and SHA-pinned Actions (ES-017). Dependabot and vulnerability scanning cover all of them (ES-016).

Status key: **Approved** (owner approved 2026-11-24), **Rejected**. New dependencies are added as **Proposed** until approved.

## Runtime (ships in the site image)

| Dependency | Purpose | Licence | Health | Footprint | Security | Exit cost | Status |
|---|---|---|---|---|---|---|---|
| Umbraco CMS 17 (LTS) | The CMS itself | MIT | Commercially backed, LTS supported into 2028 | Large (ASP.NET Core, EF Core, ImageSharp, etc.). The shared libraries reference two of its own packages directly, `Umbraco.Cms.Core` and `Umbraco.Cms.Web.Common`, kept at its version by a policy test; both were already in the graph through `Umbraco.Cms`, so the lock files gain no package (ADR 0020; owner approved 2026-11-26 in the project thread, recorded in pull request 53) | Vendor security advisories, regular patch releases | Very high: it is the platform (ADR-0001) | Approved |
| uSync | Content types and data types in source control; drift check (ARC-03, ENV-06) | MPL-2.0 | Long-running, single main maintainer, tracks each Umbraco major | Small (17.6.4 adds its own uSync.FolderChecks package) | Runs in back office only | Medium: schema files would need re-export to another tool; Umbraco's own deploy product is the paid alternative | Approved |
| Umbraco.StorageProviders.AzureBlob | Media in Blob storage | MIT | Maintained by Umbraco HQ | Small (Azure.Storage.Blobs; since 12.30, which 17.2.0 brings, that adds Apache.Arrow, Apache-2.0, an Apache Software Foundation project) | Uses managed identity, no keys | Low | Approved |
| .NET Aspire ServiceDefaults (OpenTelemetry, health checks, Microsoft.Extensions.Http.Resilience) | Telemetry, health endpoints, timeouts and retries (ES-030, ES-043, ES-044) | MIT / Apache-2.0 | Microsoft and CNCF projects, active | Moderate (OpenTelemetry packages, Polly via resilience) | Well-scrutinised | Low: standard OpenTelemetry and ASP.NET Core APIs | Approved |
| Azure.Monitor.OpenTelemetry.Exporter | Send telemetry to App Insights | MIT | Microsoft, active | Small | Managed identity auth | Low: swap exporter, instrumentation unchanged | Approved |
| Azure.Identity | Managed identity credential for Blob media and Application Insights (ES-024) | MIT | Microsoft, active, the standard Azure SDK auth library | Moderate (Azure.Core, MSAL) | Microsoft security response; only `ManagedIdentityCredential` is used, never developer or interactive credentials | Low: any `TokenCredential` fits the same seams | Approved by the owner on 2026-11-24 (decision in the project thread, recorded in pull request 29). Already transitive via Microsoft.Data.SqlClient; now a direct pin |
| Azure.Extensions.AspNetCore.DataProtection.Blobs and .Keys | One Data Protection key ring shared by every replica and revision, stored as a blob and wrapped by a Key Vault key (threat model 0001, R3; ADR 0021; DEV-015) | MIT | Microsoft (Azure SDK for .NET), active, the documented ASP.NET Core pattern for Azure | Small (Azure.Storage.Blobs, already present through the media provider; Azure.Security.KeyVault.Keys) | Managed identity only; keys at rest are wrapped by a key that never leaves Key Vault | Low: any `IXmlRepository` and `IXmlEncryptor` fit the same seams | Approved by the owner on 2026-11-27 (decision in the project thread, recorded in pull request 63) |

## Local orchestration and infrastructure (not in the site image)

| Dependency | Purpose | Licence | Health | Footprint | Security | Exit cost | Status |
|---|---|---|---|---|---|---|---|
| .NET Aspire AppHost (+ SQL Server, Azurite hosting integrations) | One-command local environment (ES-052, ES-053) | MIT | Microsoft, fast release cadence | Dev-time only; needs Docker or Podman | Dev only, no production credentials | Low: replaceable by docker compose | Approved |
| Aspire.Hosting.Testing | Integration tests start the real AppHost (ES-006) | MIT | Microsoft | Dev/test only | n/a | Low | Approved (chosen over Testcontainers to avoid two orchestration tools) |
| Aspire CLI (`aspire.cli` local tool, pinned in `.config/dotnet-tools.json`) | Aspire 17 AppHost builds require the CLI; pinned as a local tool so builds never use a machine-wide install (ES-013) | MIT | Microsoft, same release train as Aspire | Dev-time only | Dev only, no production credentials | Low: version moves with the Aspire packages; a policy test keeps them equal | Approved (owner, 2026-11-24, "Adopt Aspire 17 and the CLI") |
| Aspire.Hosting.Dotnet | `AddDotnetProject` replaces the obsolete `AddProject<T>` in Aspire 17 | MIT | Microsoft | Dev-time only (AppHost) | n/a | Low: part of the approved Aspire AppHost | Approved (owner, 2026-11-24, with Aspire 17) |
| Pulumi CLI (3.275.0 in CI, pinned by `pulumi-version`) + Pulumi.AzureNative (C#) | All Azure infrastructure (ENV-01) | Apache-2.0 | Commercially backed, active | Provider is large but build-time only | Preview on PR, OIDC to Azure | Medium: rewrite to Bicep or Terraform | Approved |
| Pulumi.Command (C#) | Runs the script that starts the database user job inside the network during `up` (ADR 0017), because Azure has no API for database users (ADR 0010) | Apache-2.0 | Pulumi-maintained, active | Build-time only; no transitive packages beyond Pulumi | Commands run only where `up` runs (the owner's machine, or the dev CD job); the job's tool validates every value before SQL; no firewall rule is opened. Since ADR 0024, a stack with custom hostnames also runs `scripts/certificate-state.sh` through the `local:run` invoke on every preview and deploy: one read-only `az rest` GET per hostname's managed certificate, with the identity that runs the preview | Low: run the job by hand | Approved by the owner on 2026-11-24 (decision in the project thread, recorded in pull request 15); read-only use in preview approved by the owner on 2026-12-01 (project thread, pull request 112) |
| Microsoft.Data.SqlClient (direct, infra tool only) | The database user tool connects to SQL with the deployer's short-lived Entra token, from a job inside the network (ADR 0017); the same driver the site already uses through Umbraco, pinned to the site's version (6.1.6), with System.Security.Cryptography.Pkcs pinned to the site's patched 10.0.13 | MIT | Microsoft, active | Ships in the site image; runs only in the database user job, started by `up` | Entra-only sign-in; inputs validated and passed as SQL parameters | Low | Approved by the owner on 2026-11-24 (decision in the project thread, recorded in pull request 15) |
| az CLI | The database user script gets the deployer's SQL token and starts and polls the job with `az`; for custom hostnames (ADR 0024), the scripts read a managed certificate's state (also in preview) and bind it during `up` | MIT | Microsoft, active | Already on the machine that runs `up` and on GitHub-hosted runners | The token goes only into a private temporary file sent as the request body; nothing is sent outside Azure (curl and api.ipify.org are no longer used) | Low | Approved with Pulumi.Command (owner, 2026-11-24) |
| dig (BIND utilities) | `scripts/check-dns-records.sh` checks each custom hostname's CNAME and `asuid` TXT record against a public resolver before `up` adds the hostname (ADR 0024) | MPL-2.0 | ISC, active | Already on GitHub-hosted runners and macOS; not shipped | Sends only DNS queries for the configured hostnames to the resolver | Low: check the records by hand | Approved with the hostname scripts (owner, 2026-12-01, pull request 112) |
| openssl | `scripts/init-stack.sh` generates a new stack's admin password and imaging key | Apache-2.0 | OpenSSL project, active | Already on macOS and Linux; not shipped | Values go to Pulumi config through standard input, never the command line | Low: generate them another way | Approved with the hostname scripts (owner, 2026-12-01, pull request 112) |
| Pulumi Cloud | State, config secrets, deployment history | SaaS (existing account) | Commercial service | n/a | Secrets encrypted by the service; access by token scoped to the repo's stacks | Low: `pulumi stack export` to a self-managed backend | Approved |

## Test and quality (dev/CI only)

| Dependency | Purpose | Licence | Health | Footprint | Security | Exit cost | Status |
|---|---|---|---|---|---|---|---|
| xUnit v3 (`xunit.v3.mtp-v2`) | Unit and integration test runner on Microsoft.Testing.Platform | Apache-2.0 | Active, .NET Foundation | Small | n/a | Low | Approved |
| Shouldly | Readable assertions | BSD-3 | Active | Small | n/a | Low | Approved (FluentAssertions rejected: v8 moved to a commercial licence) |
| CsCheck | Property-based tests for redirect rules and form validation (ES-002, ES-008) | Apache-2.0 | Active, small maintainer team | Tiny | n/a | Low | Approved |
| Stryker.NET | Mutation testing on critical domain logic, scheduled lane (ES-002) | Apache-2.0 | Active | Dotnet tool, CI only | n/a | Low | Approved |
| coverlet.MTP | Collects line and branch coverage of the fast tests through the Microsoft Testing Platform, reported as a diagnostic with a floor only on the domain (ES-002, TST-02) | MIT | coverlet, a .NET Foundation project, active (10.1.0 pinned, released 2026-09-27) | Small (Microsoft.Testing.Platform, already used, plus Microsoft.Extensions Configuration, Configuration.Json, DependencyInjection, FileProviders.Physical and FileSystemGlobbing) | Test projects only; never in the site image. It rewrites the measured assembly in the test project's `bin/` for the run and restores it afterwards, so a killed run can leave an instrumented copy there until the next build | Low: Microsoft.Testing.Extensions.CodeCoverage fits the same switch, but it is closed source under a Microsoft licence | Approved by the owner by name on 2026-11-26 (decision card in the project thread) |
| dotnet-coverage (18.12.0 pinned, released 2026-10-06) | Measures the sites' coverage, Razor views included, while the integration tests drive them (`make test-integration`): it follows the test host into the processes Aspire starts. A diagnostic with no floor (ES-002) | Closed source, under a Microsoft licence that allows use to develop and test applications. Telemetry is on by default; the Makefile turns it off with `DOTNET_COVERAGE_TELEMETRY_OPTOUT=1` | Microsoft, active, released with Visual Studio's code coverage | Dotnet tool, local and CI only; never in the site image or the test projects. Run with `dotnet tool exec` at the version pinned in the Makefile, not from the tool manifest (restoring it beside aspire.cli fails with SDK 10.0.404), so Dependabot does not propose its updates: check for a new release when the Aspire or SDK pins move | n/a | Low: the report is standard Cobertura. coverlet.console (MIT) is the open alternative, but it instruments assemblies on disk and writes its results only when each site process exits, which Aspire's shutdown does not promise | Approved by the owner on 2026-12-01 (decision card in the project thread, before this entry recorded the licence) |
| WireMock.Net (2.30.0 pinned, released 2026-11-07) | MAP stub with documented fidelity limits (`docs/map-api.md`), used by the MAP client contract tests (TST-07, ES-006) | Apache-2.0 | Active | Small in use, but about 180 transitive packages in the test project; it asks for ASP.NET Core 2.3 packages, which the shared framework replaces through package pruning (the test project references `Microsoft.AspNetCore.App` for that) | Local and CI tests only; never in the site image | Low | Approved |
| NetArchTest.Rules | Executable layering rule: domain never references Umbraco (ES-018) | MIT | Last release 1.3.2 in May 2021; works, but effectively unmaintained. ArchUnitNET is the fallback | Tiny | n/a | Low: a few tests | Approved (watch health) |
| @playwright/test | End-to-end tests (TST-12) and visual regression (TST-11) | Apache-2.0 | Microsoft, active | Runs against the browsers in the Playwright image below | n/a | Medium: test rewrite | Approved |
| Playwright container image (`mcr.microsoft.com/playwright`, `e2e/Dockerfile`) | The browsers and fonts for `@playwright/test`, pinned by digest and run as linux/amd64, so visual baselines match on every machine (TST-11, ES-006) | Apache-2.0 | Microsoft, published with each Playwright release | Large image (about 2 GB); used only by `make e2e` and CI, never shipped | Pulled from MCR by digest; Dependabot (docker) proposes updates; a policy test keeps its tag equal to `@playwright/test`. Dependabot opens separate npm and docker pull requests for one Playwright release; each fails the policy test alone, so combine them into one pull request | Low: `npx playwright install` with the same version | Approved (owner, 2026-11-24) |
| @axe-core/playwright | Accessibility scans in the gate (TST-13, ES-036) | MPL-2.0 | Deque, active | Small | n/a | Low | Approved |
| @lhci/cli (Lighthouse CI) | Performance budgets (TST-14) | Apache-2.0 | Google, moderate activity | Moderate; runs only in the Playwright image with its Chromium | Results stay on disk (`upload.target: filesystem`), never public storage. Its transitive basic-ftp (FTP is never used) is pinned to a patched version with an npm `override`; remove the override when upgrading to @lhci/cli 0.16.1 or later, which no longer needs it | Low | Approved |

## Front end build

| Dependency | Purpose | Licence | Health | Footprint | Security | Exit cost | Status |
|---|---|---|---|---|---|---|---|
| Style Dictionary | Design tokens JSON to CSS variables (ARC-05) | Apache-2.0 | Active | Small | Build time only. Its transitive glob and minimatch are pinned to patched versions with npm `overrides` (ADR 0007) | Low | Approved |
| HtmlSanitizer (Ganss.Xss) | Server-side allowlist sanitizing of rich-text markup (ES-026, ledger DEV-007) | MIT | Long-running, widely used, single main maintainer, regular releases | Small (AngleSharp) | Its purpose is security; tracks AngleSharp advisories | Low: the sanitizer sits behind Umbraco's IHtmlSanitizer interface | **Proposed: needs owner approval** |
| Vite | Bundle and minify CSS/JS, bundle-size limits (TST-03) | MIT | Very active | Moderate npm tree | Build time only; lockfile pinned | Low: Rolldown and Lightning CSS (what Vite 8 uses) can run directly | Approved |

## CI tooling (Actions pinned to commit SHAs, least-privilege permissions)

| Dependency | Purpose | Licence | Notes | Status |
|---|---|---|---|---|
| actions/checkout, setup-dotnet, setup-node | Standard build steps | MIT | GitHub-maintained | Approved |
| github/codeql-action | Static analysis (TST-04) | MIT | Free for public repos | Approved |
| gitleaks (CLI binary, checksum-verified) | Secret scanning gate (ES-024) | MIT | CLI rather than gitleaks-action, which needs a licence for organisation accounts | Approved |
| pulumi/actions | Preview on PR, up after merge | Apache-2.0 | | Approved |
| azure/login | OIDC sign-in, no stored secrets | MIT | | Approved |
| pulumi/auth-actions | Exchange the GitHub OIDC token for a short-lived Pulumi Cloud token, so CI stores no Pulumi token (ES-024, closes DEV-016) | Apache-2.0 | Pulumi-maintained; used only in the infra preview job | Approved by the owner on 2026-11-24 (decision in the project thread, threat model 0002 R2, recorded in pull request 15) |
| anchore/syft | SBOM for the container image (ES-049) | Apache-2.0 | | Approved |
| actions/upload-artifact, download-artifact | Hand the smoke-tested image to the separate publish job, so only that job holds a registry write token (ES-017, ES-049) | MIT | GitHub-maintained | Approved by the owner on 2026-11-24 (decision in the project thread, recorded in pull request 28) |
| Dependabot | Update discovery (ES-016) | GitHub built-in | | Approved |

## Deliberately not used

| Candidate | Why not |
|---|---|
| Umbraco Forms | Commercial licence; native forms posting to the MAP keep the separation in ARC-06 |
| Moq / NSubstitute | ES-004 prefers behavioural fakes; add only if a seam genuinely needs one |
| FluentAssertions | Commercial licence from v8 |
| Testcontainers | Duplicates Aspire.Hosting.Testing |
| SQLite provider | SQL Server everywhere matches production (ES-006) |
| Pulumi ESC | Not needed yet; Pulumi config secrets cover current needs |
