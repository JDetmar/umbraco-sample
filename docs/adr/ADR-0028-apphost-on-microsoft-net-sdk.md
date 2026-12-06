# 0028. The AppHost on Microsoft.NET.Sdk, and the SQL Server image on a fixed tag (amends 0012)

- Status: Accepted by the owner on 2026-12-06 (project thread: the owner asked for the AppHost migration and the SQL Server re-pin in one pull request). This record says how they were done.
- Date: 2026-12-06
- Decider: owner
- Clauses: ES-013, ES-015, ES-019, ES-052
- Amends: ADR 0012 (the AppHost SDK and the version locations it lists)

## Context

ADR 0012 moved to Aspire 17 on `Aspire.AppHost.Sdk/17.0.0` and left a follow-up: the SDK is obsolete in favour of `Microsoft.NET.Sdk` with an explicit `Aspire.Hosting.AppHost` reference, and every build warns ASPIRE012. Tools that load the solution through MSBuild, such as Roslyn-based code navigation, report that warning as a failed AppHost load.

Separately, the AppHost and CI pinned SQL Server as `2022-latest` with a digest. Microsoft's registry moved `2022-latest` to a newer cumulative update and the pinned digest stopped resolving, so the integration tests and CI's container smoke test could no longer create the database container.

## Alternatives considered

- **Suppress ASPIRE012:** silences the warning, but the SDK stays obsolete and the migration is only deferred.
- **Move the AppHost to `Microsoft.NET.Sdk` (chosen):** the project references `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet`. The sites already start through `AddDotnetProject`, which builds them itself, so the old project references to the sites go.
- **SQL Server: re-pin `2022-latest` to its current digest:** works today and breaks again at the next cumulative update.
- **SQL Server: pin a cumulative-update tag and its digest (chosen):** `2022-CU27-GDR2-ubuntu-22.04` names the build it runs and is not re-pointed when the next update ships.

## Decision

The AppHost is a `Microsoft.NET.Sdk` project with explicit `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` references and no project references. The Aspire CLI stays a pinned local tool, found through `AspireCliPath` as in ADR 0012; the package still builds through the CLI bundle. `global.json` no longer pins an Aspire SDK.

The AppHost and CI pin the same SQL Server image, a cumulative-update tag with its digest. A policy test fails if the two differ or the tag is a `latest` tag.

## Consequences

- Aspire versions now live in three places instead of five: the tool manifest, `AspireCliVersion` and the `Aspire.*` package versions. The AppHost `Sdk` attribute and `global.json` no longer carry one. The policy test from ADR 0012 checks that the three agree and that the AppHost stays on `Microsoft.NET.Sdk`.
- `Aspire.Hosting.AppHost` was already restored implicitly by the old SDK and is covered by the approved Aspire AppHost entry in the dependency register; it is now listed in `Directory.Packages.props` like the other Aspire packages.
- A SQL Server update is a deliberate change: pick the new cumulative-update tag, take its digest from the registry, and change both files together. Dependabot does not propose it.
