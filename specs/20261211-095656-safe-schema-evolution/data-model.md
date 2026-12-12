# Data model: Safe schema evolution under the startup import

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md)

This feature adds no document, element or data type, and changes no property alias.
It adds three records kept in the repository (the surface record, the declaration list and the release tag) and one record kept in memory at start-up.
Field names below are indicative; the tasks fix the exact names.

## Schema surface (FR-007)

The part of the schema whose removal or narrowing can lose, hide or block content.
One record per schema folder: the shared folder (`src/UmbracoSample.Schema`) and each host's own types.
It is generated from the uSync files and committed as JSON, sorted by key, so a diff reads well.

| Entity | Fields | Notes |
|---|---|---|
| Type | key, alias, kind (document, element, media, member), variation, composition keys, allowed child keys | One per content, media or member type file |
| Property | key, alias, type key, data type key, mandatory, validation pattern, variation | One per `GenericProperty` |
| Data type | key, alias, editor alias, allowed block keys, block count limits, list options | Blocks only for Block List and Block Grid; options only for list editors such as the dropdown |
| Template | key, alias | Its removal is a deletion |
| Language | key, ISO code | Its removal is a deletion |

**Validation rules**: keys are unique within a kind; every key a type or data type refers to exists in the merged surface of its host (the shared folder plus that host's folder).

## Surface difference

The result of comparing two surfaces, or an incoming item with the current one.
Pure and framework-free (`UmbracoSample.Domain`).

| Field | Values |
|---|---|
| Item | Key, alias and kind of the type, property or data type |
| Change | `Removal`, `Rename`, `Reshape`, `Narrowing`, `Addition`, `Loosening` |
| Detail | Which part changed, such as "property oldField", "composition seo", "allowed block card", "option b", "mandatory", "pattern", "max blocks 5 to 3", "variation culture to invariant"; never a content value |

**Classification rules**:

- Removal: a type, property, composition, allowed block, template or language present before and absent after, or a delete marker.
- Rename: a property or type with the same key and another alias.
- Reshape: a property's data type changed, a property's or type's variation changed, or a data type's editor alias changed; each can hide stored values (research R17).
- Narrowing: mandatory set, a validation pattern added or changed, a minimum block count raised or a maximum lowered, a list option removed, an allowed child type removed (existing children stay; research R7).
- Loosening and addition need no declaration.
- A property whose alias stays but whose key changes is a removal plus an addition (research R2).

**Which changes the guard holds back at start-up**: removals, renames and reshapes, unless declared (FR-001, and research R17 for reshapes).
Narrowings pass at start-up and fail the fast checks until declared (spec assumption; research R7).

## Schema declaration (FR-008 to FR-010)

One list per schema folder (`schema-declarations.json`), next to its surface record, shipped in the image.
Entries are kept as history; recovery supersedes an entry instead of deleting it.

| Field | Rule |
|---|---|
| item key | The key of the type, property or data type |
| item alias | Checked against the surface; for a removal or rename, the fast checks search for references to the item (FR-010, "Reference rule" below) |
| change | A surface difference with its detail, such as removal of property `oldField` from type `contentPage` |
| kind | `contraction` for a removal, rename or reshape; `narrowing` for a narrowing |
| reason | Free text, for reviewers; for a narrowing, also what editors must do (for example, fix pages that use a removed option) |
| after release | Contractions only: an existing `prod/YYYY-MM-DD.N` tag after which nothing used the old shape; `pre-production` is accepted only for entries added while no `prod/*` tag exists (FR-010 as amended); such entries stay valid after the first tag |
| acknowledged references | Optional: files that still mention the alias because another type uses the same alias, each with a short reason, for review ("Reference rule") |
| recovered in | Empty, or the release that re-added the item (research R14); once set, the entry no longer authorizes the change and no longer blocks references to the alias |

When an entry was added is not stored: the fast checks take it from git history (the commit that first added the entry), which also decides whether `pre-production` was allowed for it.

**Rules by kind**:

| Rule | Contraction: removal or rename | Contraction: reshape | Narrowing |
|---|---|---|---|
| Guard lets it through at start-up only when declared | Yes | Yes | Not held back |
| Names an earlier production release | Yes | Yes | No |
| Nothing in the repository still refers to the item ("Reference rule") | Yes | No (the item stays in use) | No |
| Ships in a contraction-only release with a restore point (FR-013, FR-014) | Yes | Yes | No |

**Reference rule** (FR-010): the search covers code, views, scripts, end-to-end tests and the seed content of the declared type, and leaves out the schema folders, the surface records and the declaration lists.
When the alias exists only on the declared type, any mention fails.
When other types share the alias (for example `heading`, on 20 shared types), the check fails on seed content of the declared type and on code that names the declared type; any other mention must be listed in *acknowledged references*, so a reviewer confirms it belongs to another type.

**Renames**: a rename passes the reference rule only when nothing reads the old alias any more.
The rename's release is contraction-only and may not change code, so a field that code reads is renamed by adding the new field, letting editors fill it, stopping use of the old one, and removing it (ADR 0031).

**Further rules**:

- The guard finds the current item as uSync does, by key and then by alias; if the item it finds has another key than the file or the entry, it holds the item back (research R2).
- The guard allows a declared change only when an entry that is not recovered matches its key, change and detail exactly, and the key is not in the recovered keys stored in the database (research R14).
- A composition removal is never allowed while the pinned `Umbraco.Cms` is below 17.9.0 (research R6).
- A page type deletion is never allowed while pages of that type exist (FR-015).
- A data type deletion is never allowed while any property in the database uses that data type, because Umbraco deletes those properties' values with it (research R3).
- Before the first `prod/*` tag exists, the release-level rules (contraction-only release, restore point) cannot apply and are checked from the first production release on (FR-010 as amended, ADR 0031).

## Held-back item (FR-003, FR-004)

Kept in memory by the guard for the life of the process, read by `/health/schema`, and logged once at Warning when it is held back.

| Field | Notes |
|---|---|
| handler | uSync handler alias, such as `ContentTypeHandler` |
| item | Alias and key |
| differences | The surface differences that caused it, or "could not be read" with the parse error type (FR-003) |

Names only, never content values (ADR 0014); names pass through the health check's existing `Safe` filter.

## Production release tag (FR-013, FR-014, FR-020)

An annotated git tag `prod/YYYY-MM-DD.N` created by `scripts/tag-prod-release.sh`.

| Field in the tag message | Notes |
|---|---|
| kind | `normal` or `contraction` |
| previous release | The tag it follows |
| restore point | Environment, database name and UTC time taken just before the deploy; required for a contraction release |
| contractions | The contraction entries this release adds |

**State transitions of a schema item across releases**:

1. Present and used.
2. Unused: a release stops every reference to it and is tagged for production (`after release`).
3. Declared: a contraction-only release removes it from the files and adds its entry; dev rehearses it on merge (FR-016).
4. Removed: the contraction release starts in production and the guard lets the declared removal through.
5. Recovered (only if needed): a release re-adds it with its old key and sets the entry's *recovered in*, then the runbook copies its values back from the restore point (FR-017).
