# Contributing

This guide explains how the schema and content move between your machine, CI, the dev environment and production, and where they deliberately do not move.
Every command and repository rule is in [CLAUDE.md](CLAUDE.md), which applies to people and agents alike; the decisions behind this flow are ADR [0025](docs/adr/ADR-0025-shared-schema-through-usync-root-folders.md) (the shared schema), [0013](docs/adr/ADR-0013-continuous-deployment-to-dev.md) (deploying dev) and [0015](docs/adr/ADR-0015-single-server-role-and-one-active-revision.md) (one server imports at startup).

## The short version

- **Git is the only source of the schema.** Document, element, media and data types, templates and languages live in `src/UmbracoSample.Schema/uSync/Root`. You change them only under `make schema` and commit the files uSync writes.
- **Seed content is throwaway.** The content in the hosts' uSync folders exists only to prove components, styles and markup. It is regenerated and overwritten as the site develops; nothing in it is kept for its own sake.
- **Production never imports seed content**, and it never writes anything back. The image it runs carries the sample content, as dev's does, but production imports only the schema at every start, never seeds media and exports nothing.
- **Nothing flows back from a deployed site into Git.** A schema change made in a deployed back office is not exported. If the repository has a file for that item, the change shows as drift on `/health/schema` and is expected to be undone at the next start, when uSync imports the files again (ADR 0015). To keep it, make it again under `make schema` and ship it through a pull request.
- **Production content never enters dev, CI or your machine** (ES-027).

## What lives where

| What | Where it lives | How it is changed | Where it is imported |
|---|---|---|---|
| Shared schema | `src/UmbracoSample.Schema/uSync/Root` | Back office under `make schema`; uSync writes the files on save | Everywhere, first |
| A host's own types | `src/<host>/uSync/v17` | Back office under `make run` (never a shared item; a policy test checks it) | Everywhere, after the shared schema |
| Sample site content and media items | `src/UmbracoSample.Flagship/uSync/v17/{Content,Media}/sample-*`, plus `Content/home.config` and `Content/site-settings.config` | Edit `scripts/sample-content.mjs`, run it, commit both ([sample-site.md](docs/sample-site.md)) | Local, CI and dev |
| Multi-site seed content | `src/UmbracoSample.MultiSite/uSync/v17/{Content,Media}` | Edit `scripts/multisite-content.mjs`, run it, commit both ([multi-site.md](docs/multi-site.md)) | Local, CI and dev |
| Component fixtures | `src/UmbracoSample.Flagship/uSync/v17/{Content,Media}/fixture-*` | Back office under `make run`; commit the export ([components](docs/components/README.md#fixtures)) | Local and CI only; kept out of the image |
| Seed images and downloads | `src/UmbracoSample.Flagship/SeedMedia` | Edit `scripts/seed-images.mjs`, run it, commit ([seed-media.md](docs/seed-media.md)) | Written into the media store wherever `FirstBootGroup` or `ImportAtStartup` is `All` (your machine, `make schema` included, CI and dev); never overwrites a file |
| Editors' content | The production database and media store | Editors, in production's back office | Production only; never copied anywhere |

The generators' tests (`scripts/test/*-content.test.mjs`) fail when a committed file differs from what the script writes.
So a sample page, the home page or the site settings saved in your local back office, which uSync exports over the generated file, cannot be merged: change the script instead.

## How each environment treats uSync

```mermaid
flowchart LR
    subgraph git["Git"]
        schema["Shared schema"]
        sample["Sample content<br/>(generated)"]
        fixtures["Fixtures"]
    end

    subgraph local["Your machine and CI: new database each start"]
        mschema["make schema<br/>schema only"]
        mrun["make run and CI<br/>schema, sample content, fixtures"]
    end

    image[["Site image<br/>schema + sample content"]]
    dev["dev<br/>imports schema and sample content<br/>at every start, exports nothing"]
    prod["production (no stack yet)<br/>imports the schema only<br/>at every start, exports nothing"]

    schema --> mschema
    schema --> mrun
    sample --> mrun
    fixtures --> mrun
    schema --> image
    sample --> image
    image -->|"CD after CI on main"| dev
    image -.->|"owner's release"| prod
```

Every arrow points away from Git. The only back-office saves that write files are on your machine: under `make schema` they rewrite the shared schema, and under `make run` they write fixtures and the host's own types into the host's folder. You commit those files like any other change.

| | `make schema` | `make run` | CI | dev | production |
|---|---|---|---|---|---|
| Database | New every start | New every start | New every run | Kept between deploys | Kept |
| Imports | Shared schema only (Root mode) | Shared schema, then the host's folder (`FirstBootGroup: All`) | As `make run`; the image smoke test imports the image's own files | Shared schema and sample content at every start (`ImportAtStartup: All`, set in `infra/`) | Shared schema and the host's own types at every start (`ImportAtStartup: Settings`) |
| Fixtures | No | Yes | Yes, except the image smoke test | No (not in the image) | No |
| Seed media written | Files only (no media items to show them) | Yes | Yes | Yes (sample only) | No |
| Back-office save writes files | Schema only, into `src/UmbracoSample.Schema` | Everything, into the host's folder; shared types are locked | No one edits | No (`ExportOnSave: None`) | No (`ExportOnSave: None`) |
| `/health/schema` | Not checked; the endpoint answers | Not checked; the endpoint answers | Integration test and image smoke test | Smoke test after every deploy, and the daily dev check once enabled | No stack yet |

The settings are in each host's `appsettings.json` (deployed environments) and `appsettings.Development.json` (your machine and CI), the AppHost (`make schema`) and `UsyncImportGroup` in `infra/UmbracoSample.Infra/SiteInfrastructure.cs` (dev).

## Changing the schema

```mermaid
sequenceDiagram
    actor You
    participant BO as Local back office (make schema)
    participant Repo as Git
    participant CI
    participant Dev as dev
    participant Prod as production

    You->>BO: Change a type or data type
    BO->>Repo: uSync writes src/UmbracoSample.Schema/uSync/Root
    You->>You: Restart under make run to see it with seed content
    You->>Repo: Commit and open a pull request
    Repo->>CI: Build, tests, integration (/health/schema), e2e
    You->>Repo: Merge to main once CI is green and the PR is reviewed
    Repo->>Dev: CD deploys the image, which imports schema and seed content at startup
    CI->>Dev: The deploy job's smoke test checks /health/schema is Healthy
    Repo-->>Prod: Later, the same image, which imports the schema only
```

1. Start `make schema`. It runs the same stack, but the site reads and writes only the shared folder, the lock on shared items is lifted, and only settings are exported. There is no seed content in this mode.
2. Make the change in the back office. Each save rewrites the matching file in `src/UmbracoSample.Schema/uSync/Root`.
3. Stop it, start `make run`, and check the change against the seed content. If seed content needs a new property, change the generator or the fixtures.
4. Commit the schema files with the code that uses them, and open a pull request.

Under `make run` a save of a shared type is refused ("root level items are locked"). A new type you create there becomes that host's own type, in the host's folder; to share it, make it under `make schema` instead.

Removing a property is expected to delete its content wherever the next import runs, production included (ledger DEV-005). Until expand and contract is enforced (ledger DEV-005), remove a property in a later release than the one that stops using it.

## Changing seed content

Seed content exists to exercise components, styles and markup, so it is replaced, not curated.

- **The sample site and the multi-site sites:** edit the data in `scripts/sample-content.mjs` or `scripts/multisite-content.mjs`, run the script, and commit the script and its output together. Run `node scripts/seed-images.mjs` too if you changed images.
- **Fixtures:** edit `fixture-*` pages in the back office under `make run` and commit the files uSync exports. They never leave your machine and CI.
- **The few hand-kept items** (`contact`, `search` and `page-not-found`, and the taxonomy, first four topics and regions listed in `OWNED_BY_HAND` in `scripts/sample-content.mjs`): edit them in the back office under `make run`, as with fixtures, and commit the export. They ship in the image like the sample content.

Dev imports the seed content again at every start, so a seeded page edited in dev's back office is expected to go back to the repository's version at the next deploy or restart. A page created by hand in dev has no file, so it stays until someone deletes it.

## Changes made in a deployed back office

**They are not pulled back into Git.** A deployed site imports from the files in its image and never writes files: `ExportOnSave` and `ExportAtStartup` are `None` there. There is no supported path from a deployed back office into the repository, and none is planned.

```mermaid
flowchart TD
    edit["Someone changes the schema<br/>in a deployed back office"] --> saved["Saved to that database only<br/>no file is written"]
    saved --> file{"Does Git have a file<br/>for this item?"}
    file -->|yes| drift["/health/schema reports Unhealthy,<br/>naming the item in the logs"]
    drift --> restart["Next start (deploy, restart or scale):<br/>the import is expected to put<br/>the Git version back"]
    file -->|"no, it is new"| stays["The import leaves it in place,<br/>and the check, which reads the files,<br/>may not see it"]
    restart --> keep{"Worth keeping?"}
    stays --> keep
    keep -->|yes| redo["Make it again under make schema<br/>and ship it through a pull request"]
    keep -->|no| done["Nothing more for an item with a file;<br/>delete a database-only item by hand"]
```

- The drift check compares the database with the files shipped in the image, in report mode, so it never changes anything. It is not part of readiness: drift is an alert for a person, not a reason to take the site down. The endpoint answers with the status alone; the log line names the items, withholding any name that looks like a URL.
- Drift is only visible between the change and the next start. A start imports the files again, which is how an older revision could roll the database back (ADR 0015), so afterwards the check is expected to read Healthy again. The smoke test after each deploy therefore catches an import that failed, not an old hand change.
- A type created only in a deployed back office has no file, so the import does not remove it, and the drift check, which works from the files, may not report it.
- A schema change made in production's back office is a defect, never a way to ship a change (framework ENV-06). When one is found, decide whether to keep it; if so, make it again under `make schema`.

## Editors' content in production

Editors own production content. Seed content never reaches production, which imports the schema only, and production content never reaches dev, CI or your machine (ES-027).
Copying public production content to a future staging environment is a parked proposal (ledger DEV-002), not something to do.
