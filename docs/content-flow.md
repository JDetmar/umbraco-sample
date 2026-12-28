# How schema and content flow

This page explains how the schema and content move between your machine, CI, the dev environment and production, and where they deliberately do not move.
It is part of the [contributor guide](../CONTRIBUTING.md).
Every command and repository rule is in [CLAUDE.md](../CLAUDE.md), which applies to people and agents alike.
The decisions behind this flow are ADR [0025](adr/ADR-0025-shared-schema-through-usync-root-folders.md) (the shared schema), [0013](adr/ADR-0013-continuous-deployment-to-dev.md) (deploying dev) and [0015](adr/ADR-0015-single-server-role-and-one-active-revision.md) (one server imports at startup).

## uSync in brief

Umbraco keeps everything in its database: document types, element types, data types, templates, content and media items.
A database cannot be reviewed in a pull request, so this repository uses uSync, an Umbraco package that writes each of those items to its own `.config` file and reads the files back.

uSync works in two directions:

- **Export (database to files)** happens when you save in the back office, and only on your machine.
  Each save rewrites the file for the item you saved.
- **Import (files to database)** happens when the site starts, everywhere.

On your machine the database is new at every start of `make run` or `make schema`.
So the files are what lasts: a change that uSync did not export is gone at the next start.
An exported file stays in your working copy, and is imported again at the next start, until you commit it or throw it away.
After a save, `git status` shows the files uSync wrote, and you commit them like any other change.

There are two kinds of folder:

- **The shared schema**, `src/UmbracoSample.Schema/uSync/Root`: the types every host uses.
  You change it only under `make schema`; under `make run` its items are locked.
- **A host's own folder**, such as `src/UmbracoSample.Flagship/uSync/v17`: that host's seed content, fixtures and any type only that host uses.
  `make run` writes to it.

`make schema` changes only the flagship site.
The multi-site host starts beside it as it does under `make run`, so make schema changes in the flagship's back office, never in the multi-site host's (site-a and site-b).

## The short version

- **Git is the only source of the schema.**
  Document, element, media and data types, templates and languages live in `src/UmbracoSample.Schema/uSync/Root`.
  You change them only under `make schema` and commit the files uSync writes.
- **Seed content is throwaway.**
  The content in the hosts' uSync folders exists only to prove components, styles and markup.
  It is regenerated and overwritten as the site develops; nothing in it is kept for its own sake.
- **Production never imports seed content**, and it never writes anything back.
  The image it runs carries the sample content, as dev's does, but production imports only the schema at every start, never seeds media and exports nothing.
- **Nothing flows back from a deployed site into Git.**
  A schema change made in a deployed back office is not exported.
  If the repository has a file for that item, the change shows as drift on `/health/schema` and is expected to be undone at the next start, when uSync imports the files again (ADR 0015).
  To keep it, make it again under `make schema` and ship it through a pull request.
- **Production content never enters dev, CI or your machine** (ES-027).

## Which workflow do I use?

| I want to | Run | Do this | Commit |
|---|---|---|---|
| Add or change a document type, element type, data type or property | `make schema` | Save in the back office's Settings section. Then stop it, start `make run` and check the change with seed content | The files under `src/UmbracoSample.Schema/uSync/Root`, with the code that uses them |
| Add a template | `make schema`, then code | Create the template and assign it to its document type in the back office. Write its markup in `src/UmbracoSample.Views/Views`, in a view named after the template such as `ContentPage.cshtml`, not in the back office ([ADR 0024](adr/ADR-0024-multi-site-host-and-hostnames-without-an-edge.md)). Delete any `.cshtml` the back office writes into the host's `Views` folder | The template's uSync file and the view |
| Change a template's markup | Neither | Edit its view in `src/UmbracoSample.Views/Views` | The view |
| Add a component | `make schema`, then `make run` | The element type under `make schema`; then its fixtures under `make run`. Follow [Adding a component](components/README.md#adding-a-component) | Both sets of files, with the code |
| Change a sample-site page, the home page's blocks or the site settings' links, notice and copyright | Neither | Edit the data in `scripts/sample-content.mjs` and run `node scripts/sample-content.mjs` ([sample-site.md](sample-site.md)). Their other fields are kept by hand under `make run`, like the fixtures below | The script and its output |
| Change the multi-site hosts' seed content | Neither | Edit the site's module in `scripts/sites/` and run `node scripts/multisite-content.mjs` ([multi-site.md](multi-site.md)) | The module and the script's output |
| Change seed images, downloads or videos | Neither | Edit `scripts/seed-images.mjs`, or `scripts/seed-video.mjs` for a video, and run it with `node` ([seed-media.md](seed-media.md)) | The script and `SeedMedia` |
| Change a fixture page (`fixture-*`), or a hand-kept item: `contact`, `search`, `page-not-found`, or a taxonomy item listed in `OWNED_BY_HAND` | `make run` | Edit it in the back office and save | Its files in the host's folder |
| Add a type that only one host uses | `make run` | Create it in the back office. Allowing it somewhere shared, such as in the `Page blocks` data type or under `home`, changes a shared item, so that part is a shared schema change under `make schema` | Its file in the host's folder |
| Keep a schema change someone made on dev or production | `make schema` | Make it again; a deployed site never writes files ([below](#changes-made-in-a-deployed-back-office)) | As for any schema change |

Mistakes that are easy to make:

- **"Root level items are locked"** on save means you are under `make run` and changing a shared type.
  Stop, start `make schema`, and make the change there.
- **Content edited under `make schema` disappears** at the next start, because in that mode the flagship exports only settings and imports no seed content.
- **A sample page saved in the back office** overwrites its generated file, and `make test` fails until the file matches the script again.
  Put the file back with `git restore`, then change the script instead.
- **A template saved in the back office** writes a view into the host's `Views` folder, and the view override policy test fails.
  Delete that file and edit the shared view instead.
- **A file you did not mean to change** in `git status` means the back office exported it.
  Restore it with `git restore` unless you meant the change.
- **Removing a property, or renaming one on an element type, loses its content** wherever the next import runs, production included.
  Stop using it in one release and remove it in a later one ([below](#schema-changes-reach-into-content)).

## What lives where

| What | Where it lives | How it is changed | Where it is imported |
|---|---|---|---|
| Shared schema | `src/UmbracoSample.Schema/uSync/Root` | Back office under `make schema`; uSync writes the files on save | Everywhere, first |
| A host's own types | `src/<host>/uSync/v17` | Back office under `make run` (never a shared item; a policy test checks it) | Everywhere, after the shared schema |
| Sample site content and media items | `src/UmbracoSample.Flagship/uSync/v17/{Content,Media}/sample-*`, plus `Content/home.config` and `Content/site-settings.config` | Edit `scripts/sample-content.mjs`, run it, commit both ([sample-site.md](sample-site.md)) | Local, CI and dev |
| Multi-site seed content | `src/UmbracoSample.MultiSite/uSync/v17/{Content,Media}` | Edit the site's module in `scripts/sites/`, run `node scripts/multisite-content.mjs`, commit both ([multi-site.md](multi-site.md)) | Local, CI and dev |
| Component fixtures | `src/UmbracoSample.Flagship/uSync/v17/{Content,Media}/fixture-*` | Back office under `make run`; commit the export ([components](components/README.md#fixtures)) | Local and CI only; kept out of the image |
| Seed images, downloads and videos | `src/UmbracoSample.Flagship/SeedMedia` | Edit `scripts/seed-images.mjs` or `scripts/seed-video.mjs`, run it, commit ([seed-media.md](seed-media.md)) | Written into the media store wherever `FirstBootGroup` or `ImportAtStartup` is `All` (your machine, `make schema` included, CI and dev); never overwrites a file |
| Editors' content | The production database and media store | Editors, in production's back office | Production only; never copied anywhere |

The generators' tests (`scripts/test/*-content.test.mjs`) fail when a committed file differs from what the script writes.
So a sample page, or a generated field of the home page or the site settings, saved in your local back office, which uSync exports over the generated file, cannot be merged: change the script instead.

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

Every arrow points away from Git.
The only back-office saves that write files are on your machine: under `make schema` they rewrite the shared schema, and under `make run` they write fixtures and the host's own types into the host's folder.
You commit those files like any other change.

The `make schema` column describes the flagship; the multi-site host runs as under `make run`.

| | `make schema` | `make run` | CI | dev | production |
|---|---|---|---|---|---|
| Database | New every start | New every start | New every run; the upgrade check keeps one between two images | Kept between deploys | Kept |
| Imports | Shared schema only (Root mode) | Shared schema, then the host's folder (`FirstBootGroup: All`) | As `make run`; the image smoke test imports the image's own files | Shared schema and sample content at every start (`ImportAtStartup: All`, set in `infra/`) | Shared schema and the host's own types at every start (`ImportAtStartup: Settings`) |
| Fixtures | No | Yes | Yes, except the image smoke test | No (not in the image) | No |
| Seed media written | Files only (no media items to show them) | Yes | Yes | Yes (sample only) | No |
| Back-office save writes files | Schema only, into `src/UmbracoSample.Schema` | Everything, into the host's folder; shared types are locked | No one edits | No (`ExportOnSave: None`) | No (`ExportOnSave: None`) |
| `/health/schema` | Not checked; the endpoint answers | Not checked; the endpoint answers | Integration test, image smoke test and upgrade check | Smoke test after every deploy, and the daily dev check | No stack yet |

The settings are in each host's `appsettings.json` (deployed environments) and `appsettings.Development.json` (your machine and CI), the AppHost (`make schema`) and `UsyncImportGroup` in `infra/UmbracoSample.Infra/SiteInfrastructure.cs` (dev).

## What uSync manages in production

There is no production stack yet; this is what its configuration sets.
Production imports the `Settings` group at every start (`UsyncImportGroup` in `infra/UmbracoSample.Infra/SiteInfrastructure.cs`).
For every item that has a file, Git wins: a change made to it in production's back office shows as drift and is expected to be put back at the next start.

It manages:

- Document types and element types.
- Data types.
- Templates: the records, while their markup is code in `src/UmbracoSample.Views`.
- Media types, member types and languages.
- Any type only that host uses, in the host's folder (none today).

It never touches:

- **Content and media items.**
  The image carries the sample content, but production does not import it, so editors' pages are never overwritten.
- **Media files.**
  No seed images are written.
- **Anything without a file.**
  The import does not remove an item that has no file, such as a type created by hand in production.
  Deleting a type's file from Git does not delete the type either.
- **Dictionary items, domains, content templates and relation types.**
  uSync puts them in its `Content` group, not `Settings`.
  The shared schema's one relation type file is Umbraco's built-in member relation, so nothing depends on importing it.
- **The repository.**
  Production exports nothing.

Some things that look like uSync's job are handled elsewhere:

| What | Managed by |
|---|---|
| Editor groups' access | The multi-site host's startup code, which puts each site's group's access back from configuration at every start; who is in a group is a back-office record (ADR 0027) |
| Hostnames | Configuration, `Site:Hostnames`; the multi-site host's startup code binds them to each site's root as Umbraco domains (ADR 0024, ADR 0026) |
| Redirects | `redirects.csv` in code for addresses the site never had (ADR 0009), and Umbraco's URL tracker in the database for moved and renamed pages |
| The flagship's not-found page | Configured by content key, but the page is content, so production needs either that page's file imported there or the key set to a page created in its back office (ledger DEV-012) |

### Schema changes reach into content

uSync never imports content in production, but the schema changes it imports can change or delete content data:

- **Removing a property from a document type** deletes its stored values on every page at the next start.
  uSync removes a property that is missing from the type's file unless deletes are turned off, and they are not.
- **Removing or renaming a property of an element type** leaves its values in each page's block data under the old alias, where nothing reads them.
  Whether Umbraco later cleans that data up is not verified.
  Renaming a document type's property keeps its values, because uSync matches properties by key, not alias.
- **Deleting a type** in the back office makes uSync write a delete marker in place of the type's file.
  If that marker is committed, the import deletes the type in production, and deleting a document type in Umbraco deletes every page of that type.
- **Narrowing a data type**, such as removing a dropdown option, can leave existing values that the type no longer allows.
- **Starting an older image** imports its older schema (ADR 0015), with the same effects.

Rolling back the image does not bring a deleted document-type property's values back; only a database restore can, and it loses every edit made since.
Nothing yet stops one pull request from removing a property in the same release that stops using it (ledger DEV-005).
Until that is closed, remove a property in a later release than the one that stops using it.
It also helps the reviewer to name, in the pull request, every removed property or type, renamed element-type property and narrowed data type.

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
    Repo->>CI: Build, tests, integration (/health/schema), upgrade check, e2e
    You->>Repo: Merge to main once CI is green and the PR is reviewed
    Repo->>Dev: CD deploys the image, which imports schema and seed content at startup
    CI->>Dev: The deploy job's smoke test checks /health/schema is Healthy
    Repo-->>Prod: Later, the same image, which imports the schema only
```

1. Start `make schema`.
   It runs the same stack, but the flagship reads and writes only the shared folder, the lock on shared items is lifted, and only settings are exported.
   The flagship has no seed content in this mode.
2. Make the change in the flagship's back office.
   Each save rewrites the matching file in `src/UmbracoSample.Schema/uSync/Root`.
   Put a new property last on its tab, after every property that is already deployed.
   One placed between others can get the wrong sort order when uSync first imports it into a database that already has the type, because another property still holds its place: `/health/schema` then reports drift and the deploy's smoke test fails, until the next start imports the files again.
   CI's upgrade check fails on this before the merge: it imports your change into a database made by the last published image (`make image`, then `make upgrade-check`, runs it on your machine; its limits are in ledger DEV-031).
3. Stop it, start `make run`, and check the change against the seed content.
   If seed content needs a new property, change the generator or the fixtures.
4. Commit the schema files with the code that uses them, and open a pull request.

Under `make run` a save of a shared type is refused ("root level items are locked").
A new type you create there becomes that host's own type, in the host's folder; to share it, make it under `make schema` instead.

Removing a property loses its content wherever the next import runs, production included; see [Schema changes reach into content](#schema-changes-reach-into-content) before you remove, rename or narrow anything.

### Without a browser

`scripts/backoffice.mjs` makes the same save through the Management API that the back office uses, so a script or an agent can change the schema.
Fetch the type, edit the JSON, and put it back while `make schema` runs:

```sh
node scripts/backoffice.mjs GET /data-type/<key> > /tmp/type.json
node scripts/backoffice.mjs PUT /data-type/<key> /tmp/type.json
git diff src/UmbracoSample.Schema
```

- The key is the `Key` in the item's uSync file. Document and element types are under `/document-type/<key>`; `POST /data-type` or `POST /document-type` creates one, with an `id` you generate.
- It signs in to this checkout's own stack with the password in user secrets, and signs that user out of a back office you have open there.
- Under `make run` a save of a shared type is refused, as in the browser.
- `contactCard` and `quoteBlock` cannot be saved: Umbraco 17 refuses their property alias `name` ("Invalid property type alias").
- Read the whole diff before you commit. A save writes the whole item, so it can drop something Umbraco no longer keeps, such as an empty group.

## Changing seed content

Seed content exists to exercise components, styles and markup, so it is replaced, not curated.

- **The sample site and the multi-site sites:** edit the data in `scripts/sample-content.mjs`, or the site's module in `scripts/sites/`, run `node scripts/sample-content.mjs` or `node scripts/multisite-content.mjs`, and commit what you edited and the output together.
  Run `node scripts/seed-images.mjs` too if you changed images.
- **Fixtures:** edit `fixture-*` pages in the back office under `make run` and commit the files uSync exports.
  They never leave your machine and CI.
- **The few hand-kept items** (`contact`, `search` and `page-not-found`, and the taxonomy, first four topics and regions listed in `OWNED_BY_HAND` in `scripts/sample-content.mjs`): edit them in the back office under `make run`, as with fixtures, and commit the export.
  They ship in the image like the sample content.

Dev imports the seed content again at every start, so a seeded page edited in dev's back office is expected to go back to the repository's version at the next deploy or restart.
A page created by hand in dev has no file, so it stays until someone deletes it.

## Changes made in a deployed back office

**They are not pulled back into Git.**
A deployed site imports from the files in its image and never writes files: `ExportOnSave` and `ExportAtStartup` are `None` there.
There is no supported path from a deployed back office into the repository, and none is planned.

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

- The drift check compares the database with the files shipped in the image, in report mode, so it never changes anything.
  It is not part of readiness: drift is an alert for a person, not a reason to take the site down.
  The endpoint answers with the status alone; the log line names the items, withholding any name that looks like a URL.
- Drift is only visible between the change and the next start.
  A start imports the files again, which is how an older revision could roll the database back (ADR 0015), so afterwards the check is expected to read Healthy again.
  The smoke test after each deploy therefore catches an import that failed, not an old hand change.
- A type created only in a deployed back office has no file, so the import does not remove it, and the drift check, which works from the files, may not report it.
- A schema change made in production's back office is a defect, never a way to ship a change (framework ENV-06).
  When one is found, decide whether to keep it; if so, make it again under `make schema`.

## Editors' content in production

Editors own production content.
Seed content never reaches production, which imports the schema only, and production content never reaches dev, CI or your machine (ES-027).
Copying public production content to a future staging environment is a parked proposal (ledger DEV-002), not something to do.
