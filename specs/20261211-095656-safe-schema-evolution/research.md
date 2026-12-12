# Research: Safe schema evolution under the startup import

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-11

Each item records a decision, the evidence behind it, and the alternatives considered.
Labels say how far each finding is proven: **verified** (seen in a run), **source** (read in code at the pinned version, not run), or **unverified**.
Versions: Umbraco 17.8.3 (`release-17.8.3`) and uSync 17.6.4 (`v17.6.4`); source paths are relative to each repository at that tag.
The spikes ran on a throwaway site outside the repository, on SQLite and on the SQL Server image the AppHost pins (`2022-CU27-GDR2-ubuntu-22.04`), with synthetic content only (ES-027).
Spike code is not carried into the feature; the guard is written again to the production bar (ES-008).

## R1. Cancelling uSync's per-item notification holds back the whole item

**Decision**: The runtime guard handles `uSyncImportingItemNotification` and sets `Cancel` to hold an item back.

**Evidence** (verified on SQLite and SQL Server):

- uSync publishes the notification in one place, `SyncHandlerRoot.cs:495` (`ImportSingleElementAsync`), before it deserialises the item.
- A cancelled item returns `NoChange` with no item (`SyncHandlerRoot.cs:498-499`), so it is never queued for the second pass (`:303-305`, `:549-563`) or the post-import step (`SyncService.cs:254-273`).
- The second pass applies compositions, structure and tab cleanup for content types (`ContentTypeSerializer.cs:172-217`); the first pass applies property removal (`ContentTypeBaseSerializer.cs:629-633`, `:1341-1382`).
- In runs with the same files, the guarded run kept every item it cancelled and the unguarded control destroyed it:
  - a dropped property with stored values;
  - an element-type property alias rename;
  - a dropped composition;
  - a Block List losing its only allowed block;
  - a delete marker for a page type with a page.
- Additive changes in other items in the same run were applied, and the site started and served pages.
- A second start with the same files held back the same items and left the database unchanged.
- Additive changes inside a held-back item are held back with it: a page type that dropped one property and added an allowed child got neither change.

**Consequences for the design**:

- uSync logs nothing for a cancelled item (it reports `NoChange`, `Success = true`, "Change stopped by delegate event"), so the guard logs and records every item it holds back itself.
- The notification carries the merged `XElement` that uSync will import and the handler (`Handler.Alias`), but no pass indicator; the only repeat is a delete marker's last pass, so the guard's decision must be a pure function of the item and the database state, giving the same answer every time.
- An expand change must not share a file with a removal, because the removal holds the whole file back; the fast checks already require removals to be declared, and contraction-only releases keep them apart (FR-013).

**Alternatives considered**:

- uSync's `NoRemove` handler setting: gates property removal and delete markers but not compositions, allowed blocks or alias renames (source: the four `DeleteItems()` checks), and switching it per release takes extra deploys.
- Cancelling `uSyncImportStartingNotification`: its cancel is ignored (source, earlier evaluation).
- Moving the schema import out of start-up into a deploy step: larger change to ADR 0015 and ADR 0025, and rollback would still need the same comparison.

## R2. What the guard can compare, and how

**Decision**: For each item from a schema handler, the guard finds the current item exactly as uSync will, by key and then by alias, and compares it with the incoming `XElement`, through a shared, framework-free surface model (R8).
If the item it finds has another key than the file (or than the declaration, for a delete marker), the guard holds the item back.

**Evidence for the alias fallback** (source, uSync v17.6.4; found by the independent review of 2026-12-11):

- `SyncSerializerRoot.FindItemAsync(XElement)` (lines 371-393) looks up by key, then by alias.
- `ProcessDeleteAsync` (lines 194-217) deletes a marker's target by alias when the key is not found.
- A guard that looked up by key alone would see a file whose key differs from a same-alias type as an addition and let uSync update or delete the other type: it would fail open.

**Evidence** (verified):

- The `Key` attribute is readable on content, media and member type nodes, data type nodes, languages and `Empty` markers (`Delete` and `Clean`); a root clean marker carries `Guid.Empty`.
- `IContentTypeService.Get(Guid)` and `IDataTypeService.GetAsync(Guid)` work inside uSync's import scope on both databases.
- Properties compare by `GenericProperty/Key` and `Alias`; compositions by `Info/Compositions/Composition/@Key`, only when `<Compositions>` is present, because uSync ignores compositions when it is absent (`ContentTypeBaseSerializer.cs:1129-1130`); allowed blocks by `blocks[].contentElementTypeKey` in the data type's configuration JSON.
- uSync keeps a property when either its key or its alias matches (`ContentTypeBaseSerializer.cs:1355-1360`).

**Decision on keys**: The guard matches properties by key, so a file that keeps an alias but changes its key is treated as a removal and held back.
This is stricter than uSync and fails closed; the fast checks report the same change, so the developer sees it before merge.

**Decision on renames**: Any property alias rename is held back unless declared, on element types and page types alike.
The spec requires it for block fields (FR-001); one rule for all types is simpler, and a page-type rename also breaks every view that reads the old alias.

## R3. Delete markers, data types and `_clean` files

**Decision**: Every `Empty` marker from a schema handler is held back unless its exact deletion is declared; a `Clean` marker is always held back, and the fast checks ban it (FR-011).

**Evidence**:

- Delete markers raise the notification in the first pass (`Hidden`) and again in the post-import last pass, which deletes (`SyncHandlerContainerBase.cs:112-155`); cancelling the first pass stops both (verified).
- Data type items raise the notification (verified), so a data type deletion is held to the same rule (spec edge case).
- Deleting a data type deletes the values of every property that uses it (`IDataTypeService.cs:211-213`, source), so a declared data type deletion is also held back while any property in the database uses it, as FR-015 does for page types.
- A `Clean` marker raises the notification, and cancelling it keeps it out of `cleanMarkers` (`SyncHandlerRoot.cs:299-301`, verified); the individual deletions in `DeleteMissingItemsAsync` do not raise the notification (source).
- Whether cancelling the marker stops a clean deletion end to end is **unverified**: in the spike the unguarded clean run deleted nothing ("Failed to get the keys for items in the folder").
  The guard therefore holds every `Clean` marker back, the fast checks fail on any `_clean` file and on `CreateClean`, and an integration test proves a `_clean` file deletes nothing.

## R4. Which handlers the guard understands

**Decision**: The guard has an explicit list of the schema handlers it understands, taken from the handlers the Settings group runs at the pinned uSync version.
An item from a schema handler that is not on the list, or that the guard cannot parse, is held back and reported (FR-003).
Items from content handlers (dev imports content at start-up) pass through unchanged, because content imports are out of scope.
An integration test asserts that a clean start holds nothing back on each host, so a handler added by a uSync upgrade shows up in CI at once.

**Unverified until implementation**: the exact handler list for the Settings group; uSync defines the handlers in `uSync.BackOffice/SyncHandlers/Handlers/`.

## R5. Page type deletion while pages exist (FR-015)

**Decision**: A declared deletion of a document type is held back while `IContentTypeService.HasContentNodes(id)` is true (`IContentTypeBaseService.cs:58`, source).

**Evidence** (verified): deleting a page type deletes its pages permanently and moves their descendants of other types to the recycle bin, unpublished (`ContentTypeServiceBase{TRepository,TItem}.cs:961-1030`, `ContentService.cs:4087-4167`).

## R6. Removing a composition deletes unrelated rows on 17.8.3

**Decision**: Composition removal stays held back at start-up even when declared, and the fast checks reject a composition contraction, until the pinned `Umbraco.Cms` is at least 17.9.0.

**Evidence** (verified on SQLite; SQL Server not run, but the SQL is generated the same way):

- `ContentTypeRepositoryBase.cs:448-462` deletes `WHERE id IN (nodeId, propertyTypeId)` for each page of the type and each property of the removed composition, because it passes the subquery's arguments instead of the subquery.
- In the run, every value of the composition's property stayed, and an unrelated row whose id equalled the property type's id was deleted.
- This is upstream issue umbraco/Umbraco-CMS#24614, fixed by #24622 in 17.9.0 (released 2026-12-10).
- An earlier run in the evaluation inserted canary rows at those ids and reported them untouched; this run contradicts it, and the snapshot diff shows the deleted row, so the earlier observation is withdrawn.

**Consequence**: The spec's background says a removed composition hides values without deleting them; on 17.8.3 it also deletes unrelated rows.
The requirements already hold every undeclared composition removal back (FR-001), so they stand.
The Umbraco 17.9.0 update arrives through the usual dependency update and is a prerequisite for declared composition contractions only.

## R7. What editors and pages see for changes the guard lets through

**Decision**: Narrowings stay CI-only, as the spec assumes, and the documentation says what editors see.
A removed list option and a removed allowed child type are narrowings, not removals: stored values and existing pages stay, so neither is held back at start-up.

**Evidence** (verified unless marked):

- A removed dropdown or checkbox option: pages still render the stored value; an editor's save succeeds with a property validation error; back-office "Save and publish" saves without publishing until the editor picks a valid option (client source); server-side publishing succeeds.
- A new mandatory flag or pattern that existing values fail: save succeeds with errors, and publishing fails on every path until the value is fixed.
- A block whose type is no longer allowed: the block disappears from the rendered page at once but stays in the stored JSON, and an editor's save keeps it.
- A renamed element-type alias: the old values disappear from the editor, and the next editor save drops them from the draft.
- Orphaned values (after a composition removal): an editor save deletes them from the draft version only; older versions keep them until version cleanup removes those versions, which this site enables.

## R8. One surface model for the fast checks and the guard

**Decision**: A framework-free model of the schema surface, its parser for uSync XML, and the comparison that classifies each difference live in `UmbracoSample.Domain`.
The repository tests use it on the files, and the guard uses it on the incoming item and on the current item read from Umbraco.

**Rationale**: One classification means CI and start-up cannot disagree about what counts as a removal; the logic is invariant-rich, so it gets property tests and mutation testing (ES-002), and Domain already runs Stryker (`make mutation-domain`).
`System.Xml.Linq` is part of the base library, so the architecture test that keeps Domain free of packages still holds.

**Alternatives considered**: separate logic in the tests and in the guard (two definitions of "removal" to keep in step); the guard in Hosting with its own XML handling (not mutation-tested today).

## R9. Detecting removals against what came before

**Decision**:

- Each schema folder has a committed surface record, generated from its files; a fast test fails when the record and the files differ, so every schema change shows a readable diff of the record.
- A second fast test reads the uSync files at the merge base with `origin/main` (on a pull request) or the first parent (on `main`) from git, parses them with the Domain parser, and compares them with the current files.
  Every removal, rename, reshape or narrowing in that comparison must have a declaration of the matching kind added in the same change (R10).
- Comparing files rather than the committed record means the record is never trusted and works before the first record exists; editing or regenerating the record cannot hide a removal.
- CI already checks out the full history (`fetch-depth: 0`), so tags and the merge base are available.
- Locally, `make validate` uses the same comparison; without `origin/main` the test fails with a message rather than passing.

**Alternatives considered**: comparing with the latest production tag (no production yet, and dev deploys every merge); a hand-maintained record (drifts).

## R10. Schema declarations

**Decision**:

- Each schema folder has a declaration list (`schema-declarations.json`) next to its surface record, shipped in the image and read by the guard at start-up.
- Entries are kept as history.
  They are never deleted, so the fast checks can still fail when a removed alias is used again (FR-010).
- A missing or unreadable list means nothing is declared, so the guard holds back every guarded change (fail closed).
- Host-only types are declared in the host's own list, because the shared folder holds nothing site-specific (ADR 0020).

**Rules differ by kind** (data model, "Rules by kind"):

- A removal or rename is a contraction.
  It needs an earlier production release, no remaining reference to the item (the data model's reference rule, scoped to the declared type when other types share the alias), and a contraction-only release.
  A field that code reads is therefore not renamed in place: it is added under the new name, filled, stopped being used and removed.
- A reshape (R17) is also a contraction, but the item stays in use, so references are allowed.
- A narrowing applies to a field that is still used.
  It needs only a reviewed declaration with its reason and what editors must do.
  It needs no production release and no absence of references, and it ships in any release.
  Applying the contraction rules to narrowings would make them impossible to declare (independent review, 2026-12-11).

**Recovery supersedes an entry.**
When a release re-adds a removed item (R14), it sets the entry's *recovered in*.
From then on the entry no longer authorizes the removal, and no longer blocks references to the alias.
The history stays.

**Before production exists (approved by the owner on 2026-12-11 as an amendment of FR-010).**
No `prod/*` tag exists yet, so a rule that every contraction names one would block every removal, rename and reshape from merging, even though only dev, with synthetic content, is deployed.
The rule has three parts:
- While no `prod/*` tag exists, *after release* may be `pre-production`.
- The release-level rules (contraction-only release and restore point) start with the first production release.
- Once a `prod/*` tag exists, a new entry must name a real tag.

An entry added before the first tag keeps `pre-production` afterwards; only entries added later must name a tag.
The rejected alternative was to freeze schema removals until the first production release.

## R11. `uSync.FolderChecks` against our layout

**Decision**: The repository tests reference `uSync.FolderChecks` directly (owner decision, 2026-12-11) and run it on a temporary copy that merges the shared folder and each host's folder, as uSync does at start-up.
The merge step fails on a file name present in both folders, rather than letting one overwrite the other.

**Evidence** (verified):

- Checked one folder at a time, the host folders report 194 and 18 broken references (`USYNC104`) to shared types, all false.
- Merged, both hosts report no issues; on a merged copy with a planted conflict marker and a duplicated alias it reported `USYNC002` and `USYNC004`.
- `SyncFolderVerifier.Verify(string folder, ...)` takes a single folder, so the merge is ours.
- The package is published from `Jumoo/uSync` (the nuspec points at `KevinJump/uSync8`, which GitHub redirects there), which `make vendor-advisories` already reads.

## R12. Start-up allowance and cost of a contraction

**Decision**: FR-018's allowance is the startup probe's 300 seconds (30 failures, 10 seconds apart, `SiteInfrastructure.cs`); the contraction test must finish its import well inside it on about 1,500 synthetic pages with several versions each, and the test records the time.
Whether `/health/live` answers while the import runs is **unverified**; the scale test also records when `/health/live` first answers, so the allowance it states is the one it measured.

**Evidence** (source, not measured):

- Removing a property type runs four set-based statements, including one `DELETE` from `umbracoPropertyData` by an indexed `propertyTypeId` (`ContentTypeRepositoryBase.cs:1520-1551`); no per-page SQL.
- Examine re-indexes every page of the type synchronously during the cache refresh (`ContentTypeIndexingNotificationHandler.cs:164-199`), because `ContentTypeRebuildMode` defaults to `Immediate` (`CacheSettings.cs:40,80`); `Deferred` moves it to the background if the measurement needs it.
- Composition removal and alias or variation changes also rebuild the database cache for the type synchronously (`DatabaseCacheRepository.cs:420-505`).

## R13. Integration tests that restart a site on other schema files

**Decision**: The guard's scenarios run in their own integration test collection, which starts the flagship host against its own SQL Server container, points its uSync folders at a working copy of the schema that each test edits, and restarts the host between steps.
A clean-start test runs on both hosts in the existing fixture.

**Unverified until implementation**: whether restarting a project resource keeps the database under the Aspire testing builder.
If it does not, the collection runs the built host directly against an Aspire-managed SQL container, as the image smoke test runs the image.

## R14. Recovering one field (FR-017)

**Decision**:

- Recovery restores a point-in-time copy of the database next to the live one, inside the same environment, and copies one property's values back, by page, version, culture and segment, matching the property type by key in each database.
- Values go back into the versions that held them; a page whose current draft or published version was created after the contraction gets the value from its latest version at the restore point, so other edits stay.
- The copy is deleted afterwards.
- The step runs as a command of the existing database job (`UmbracoSample.Infra.DatabaseUser`), which already runs the restore check inside the network, so production content never leaves the environment (ES-027).
- The field must exist again first: recovery starts with a release that re-adds it with its old key.
- The dev drill restores two copies (the restore point and now), removes the field's values in the second copy with the same statement a contraction issues, records an unrelated edit, recovers, and compares; it never touches the live dev database.
- **Scope limit**: recovery restores a document, media or member type property's rows in `umbracoPropertyData`.
  It does not restore a removed element-type property, whose values live inside Block List or Block Grid JSON.
  Those values stay in the JSON until an editor saves the page (R7), so re-adding the property brings back any page not saved since.
  Pages saved since need a manual restore of that page's block value from the copy.
- **Unverified**: Azure SQL has no cross-database queries, so the job reads from the copy and writes to the target in batches.
- After the write, the database cache and the search indexes must be rebuilt; the runbook says how.
- **A rollback past the recovery**: the contraction release's image still carries the entry without *recovered in*, so redeploying it would remove the field again.
  The guard therefore stores the keys its image marks as recovered in Umbraco's key-value table at start-up, and every guard, from the first release, refuses a declared contraction of a stored key.
  An older image then respects a recovery made by a newer one.

## R15. Production release tags (FR-013, FR-014, FR-020)

**Decision**:

- `scripts/tag-prod-release.sh` creates the annotated tag `prod/YYYY-MM-DD.N` on the commit being deployed.
- It refuses when the release adds contraction entries and changes any path other than the schema folders, the surface records and the declaration lists.
- It also compares the surface at the previous tag with the surface at this commit, using the Domain comparison, and refuses any schema change other than the declared contractions, so an addition cannot ship inside a contraction release (FR-013).
- It writes the restore point into the tag message: the environment, the database and the UTC time just before the deploy.
- A CI job on every `prod/*` tag push checks the same rule again and fails visibly if a tag broke it.
- Only the owner may create `prod/*` tags, through a repository tag rule that the owner sets (agents do not change repository settings).
  While agents push with the owner's account (DEV-001), the rule cannot tell them apart from the owner; CLAUDE.md forbids agents to run the script, and the tag workflow records every tag.
- One tag marks a release of both hosts, which share the schema; this assumes they go to production together.
  If the multi-site host is released on its own schedule, the tags become per host (`prod/<host>/YYYY-MM-DD.N`), which ADR 0031 lists as a revisit trigger.
- The first tag has no previous tag, so it is a normal release; a `pre-production` declaration never counts as added by a release.

## R16. Point-in-time backup retention (FR-021)

**Decision**: The infrastructure declares the database's short-term backup retention explicitly: 14 days in prod, 7 in dev (Azure's default, now written down); a mock test checks both.
**Unverified**: the exact Pulumi Azure Native resource (expected `Sql.BackupShortTermRetentionPolicy`), checked against the provider's documentation when the task is done.

**Retention note (ES-059)**: a contracted field's values stay in backups for 14 days; they re-enter active use only through the recovery runbook, never through a routine restore.

## R17. Changes that reshape stored values

**Decision**: A change to a property's data type, a change of variation on a property or type, and a change to a data type's editor alias are reshapes.
The guard holds them back unless declared, like removals; they need no absence of references, because the item stays in use.

**Evidence** (source; not run):

- A variation change moves values: enabling culture copies invariant values to the default language, and disabling it copies the default language's values to invariant (`ContentTypeRepositoryBase.cs:924-958`, `CopyPropertyData` at `:1207`).
  Values in other languages stay in rows the new shape does not read, so they are hidden, and a rollback reverses the move with the same loss.
- A property's storage column follows its data type (`ContentTypeRepositoryBase.cs:356`); no code was found that moves existing values to a new column, so a data type change of another storage type probably hides them.
  **Unverified.**
- An editor alias change on a data type changes how every property using it reads its stored value.
  **Unverified.**

**Rationale**: The spec's assumption that only tightened validation and removed options are safe to leave to CI does not cover these; holding them back fails closed and costs nothing on an additive release.
The spec does not list reshapes in FR-001; holding back more than FR-001 lists is allowed by it, and ADR 0031 records the extension.

