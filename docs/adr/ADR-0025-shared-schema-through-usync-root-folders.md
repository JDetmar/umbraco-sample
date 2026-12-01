# 0025. The shared schema through uSync root folders (implements 0024)

- Status: Accepted (implements ADR 0024, which decided on one shared schema folder and left the import mechanism to a spike)
- Date: 2026-12-01
- Decider: agent, within ADR 0024 (accepted by the owner on 2026-11-30); the owner can reject it on the pull request
- Clauses: ES-008, ES-013, ES-014, ES-018, ES-019, ES-052, ES-053; framework ARC-03, ENV-06

## Context

ADR 0024 decided that the document and data types both hosts use live in one schema folder that both hosts import.
It left the mechanism to a short spike: uSync's multi-folder import, or a copy made at build time.
It also required a test that fails if two hosts' copies of a shared type differ.

Until now the flagship kept its whole schema in `src/UmbracoSample.Flagship/uSync/v17`.
uSync 17 reads a list of folders (`uSync:Settings:Folders`) in order and merges them, with the last folder winning.
A document type merges property by property, so a later folder can hold a partial file that changes one property.
Three more settings shape the behaviour:
- `LockRoot`, true by default, refuses a back-office save of any item that has a file in an earlier folder.
- `FolderMode: Root` makes uSync read and write only the first folder.
- `IsRootSite: true` is the same as `FolderMode: Root`.

The spike, on uSync 17.6.3, found the following:
- **A folder outside the site's folder works.** `../UmbracoSample.Schema/uSync/Root/` is resolved against the content root and normalised. A fresh database imported the same 344 items and 298 changes as before the move, and `/health/schema` was Healthy.
- **An absolute path does not work on Linux or macOS.** uSync strips a leading `/` from every folder, so the path becomes relative.
- **Publishing copies only the project's own folder.** With `../` alone, the published site and the image have no schema. A linked `Content` item with `LinkBase="uSync\Root"` publishes the files as `uSync/Root/`.
- **Under `dotnet run`, the content root is the project folder.** The link copies files only at publish, so Development must read the shared folder in place through `../`.
- **With the lock on (the default),** a back-office save of a shared type is refused with "You cannot make this change, root level items are locked".
- **With the lock off, in the normal mode,** a save writes a partial file into the host's folder. The shared file is untouched, and the host now quietly differs from the shared schema.
- **In Root mode,** a save rewrites the shared file in place. But uSync then reads only that folder, so the host's content is never imported.

## Alternatives considered

1. **A copy of the schema in each host, with a test that the copies are identical.** This needs no uSync feature, but every schema change is made twice. A test can only catch drift after it happens, and the copies grow with each host.
2. **A build-time copy from the shared folder into each host's uSync folder.** Both Development and publish see one folder, but the copy is a generated file in the source tree or a build step that `dotnet run` must not skip. Back-office exports then land in the copy, not in the source.
3. **uSync root folders, unlocked, with partial overrides per host.** Hosts could change a shared type locally. But each override is a silent fork of the shared schema, which is what ADR 0024 set out to prevent.
4. **Root mode everywhere.** Every save writes the shared file. But Root mode reads only the first folder, so no host would import its own content.
5. **uSync root folders, locked, with a separate editing mode (chosen).**

## Decision

**One shared folder.** `src/UmbracoSample.Schema/uSync/Root/` holds the content, element, media and member types, the data types, relation types, templates and languages. It has no project file. A host's uSync folder (`src/<host>/uSync/v17/`) holds its content, its media and, as ADR 0024 allows, any extra types only that host uses. It never holds a file for a shared item.

**Every host imports the shared folder first.**
- `appsettings.json` sets `Folders: ["uSync/Root/", "uSync/v17/"]` and `LockRoot: true`. The host's project file publishes the shared folder as `uSync/Root/` through a linked `Content` item, and its Dockerfile copies `src/UmbracoSample.Schema/` before publishing.
- `appsettings.Development.json` sets `Folders: ["../UmbracoSample.Schema/uSync/Root/", "uSync/v17/"]`, so `make run` and the integration tests read the files in place.
- The drift check (`/health/schema`) already compares against every configured folder.

**The shared schema is locked under `make run`.** A back-office save of a shared type is refused, so no host override can be made by accident.

**`make schema` edits the shared schema.** It runs the same Aspire stack, but the AppHost gives the site `FolderMode: Root`, `LockRoot: false` and `ExportOnSave: Settings`. A save rewrites the file in `src/UmbracoSample.Schema`, and content is never exported into the shared folder. In this mode the site starts with no seed content, because Root mode reads only the shared folder.

**Policy tests keep it shared (ES-018).** `SharedSchemaPolicyTests` fails when:
- a host's uSync folder holds a file with the key or alias of a shared item, which uSync would merge over the shared one;
- a host's `appsettings.json` or `appsettings.Development.json` does not list the shared folder first;
- a host has no view, of its own or in `UmbracoSample.Views`, for a shared template;
- the shared folder holds anything but the schema folders;
- a host's project file does not publish the shared folder as `uSync/Root`, or its Dockerfile does not copy it;
- a property of a shared type uses a colour picker, because colours come from named variants mapped to the design tokens, which are contrast-tested;
- a shared alias starts with a host's name (`flagship`, `multiSite`);
- a shared component view is rendered by nothing, or a component model names a view that neither the shared library nor every host provides.

The override rule replaces ADR 0024's test that two hosts' copies of a shared type are equal: there are no copies to compare, and a host file that shadows a shared item is the only way a host could differ.

`RootFolder` stays `uSync/v17/`: it is where uSync writes on save in the normal mode, so a host's own types and content are exported to the host's folder. `Folders` is only the list uSync reads.

## Consequences

- One schema change is one set of files, reviewed once, and it reaches every host through each host's own release gate (ADR 0020).
- Editing the schema is a separate command. Changing content types and seeing them with seed content takes two steps: save under `make schema`, then restart under `make run`.
- **A host can still have types of its own** (ADR 0024). They are created and edited under `make run` and live in the host's folder. Under `make schema` they are not loaded, because Root mode reads only the shared folder.
- **Folder paths are relative.** A leading `/` is dropped by uSync, so an absolute path cannot be used on Linux or macOS. The Development path assumes the repository layout.
- **The link is the only way the schema reaches publish.** If the link or the Dockerfile `COPY` is lost, the image starts with no schema and no error at build time. The policy test guards both.
- `make run` still exports on save. A save of a shared type is refused there, and a new type created under `make run` becomes that host's own type. To share it, make it under `make schema` instead.
- Revisit this record when uSync changes how it treats folders, `LockRoot` or Root mode, and if hosts' own types grow enough to be shared.
