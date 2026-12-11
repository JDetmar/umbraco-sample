# Data model: Safe schema evolution under the startup import

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Research**: [research.md](research.md)

This feature adds no document, element or data type, and changes no property alias.
It adds three records kept in the repository and one record kept in memory at start-up.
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
| Change | `Removal`, `Rename`, `Narrowing`, `Addition`, `Loosening` |
| Detail | Which part changed, such as "property oldField", "composition seo", "allowed block card", "option b", "mandatory", "pattern", "max blocks 5 to 3"; never a content value |

**Classification rules**:

- Removal: a type, property, composition, allowed block, list option, template or language present before and absent after, or a delete marker.
- Rename: a property or type with the same key and another alias.
- Narrowing: mandatory set, a validation pattern added or changed, a minimum block count raised or a maximum lowered, a property's data type or variation changed.
- Loosening and addition need no declaration.
- A property whose alias stays but whose key changes is a removal plus an addition (research R2).

**Which changes the guard holds back at start-up** (FR-001): removals and renames.
Narrowings pass at start-up and fail the fast checks until declared (spec assumption).

## Contraction entry (FR-009, FR-010)

One file per schema folder, next to its surface record, shipped in the image.
Entries are kept forever as history.

| Field | Rule |
|---|---|
| item key | The key of the type, property or data type |
| item alias | Checked against the surface; the fast checks search the repository for it (FR-010) |
| change | One of the changes above, with its detail, such as removal of property `oldField` from type `contentPage` |
| reason | Free text, for reviewers |
| after release | An existing `prod/YYYY-MM-DD.N` tag after which nothing used the item; the fast checks fail if the tag does not exist |
| declared in | The pull request that added the entry |

**Rules**:

- The guard allows a removal or rename only when an entry matches its key, kind and detail exactly.
- A composition removal is never allowed while the pinned `Umbraco.Cms` is below 17.9.0 (research R6).
- A page type deletion is never allowed while pages of that type exist (FR-015).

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
| contractions | The entries this release adds |

**State transitions of a schema item across releases**:

1. Present and used.
2. Unused: a release stops every reference to it and is tagged for production (`after release`).
3. Declared: a contraction-only release removes it from the files and adds its entry; dev rehearses it on merge (FR-016).
4. Removed: the contraction release starts in production and the guard lets the declared removal through.
5. Recovered (only if needed): a release re-adds it with its old key, then the runbook copies its values back from the restore point (FR-017).
