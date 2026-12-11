# 0031. Schema changes under the startup import (amends 0015)

- Status: Proposed
- Date: 2026-12-11
- Decider: owner
- Clauses: ES-002, ES-014, ES-015, ES-019, ES-023, ES-031, ES-038, ES-054; framework ARC-03, ENV-03, ENV-06, TST-06, OPS-05, GOV-04
- Spec: [specs/20261211-095656-safe-schema-evolution](../../specs/20261211-095656-safe-schema-evolution/spec.md)

## Context

Every site imports the uSync schema files at start-up (ADR 0025), with one active revision, so a rollback means starting an older image (ADR 0015).
On Umbraco 17.8.3 and uSync 17.6.4, a schema file that lacks something removes it from the database at start-up:

- a missing property deletes all its values in every version;
- a delete marker deletes a page type and every page of that type;
- a dropped allowed block hides blocks on live pages;
- a renamed block field hides its values, and the next editor save drops them;
- a dropped composition hides its values and also deletes unrelated value rows (Umbraco issue 24614, fixed in 17.9.0).

So a release that stops using a field can delete its content in the same deploy, and a rollback deletes or hides whatever the newer release added.
ES-014 requires destructive contraction in a later deployment, after consumers stop relying on the old shape; ES-031 requires that containment preserve schema and data compatibility.
The ledger records the gap as DEV-005.

## Alternatives considered

- **uSync's `NoRemove` setting.**
  It stops property removal and delete markers, but not composition, allowed-block or alias changes.
  A contraction would then need the setting switched off and on again, which takes extra deploys.
- **A separate contraction step outside start-up**, run by the owner.
  It is a second import path to build, secure and test, and the start-up import would still need a guard for rollbacks.
- **No start-up import in production, with the schema applied by a deploy step.**
  This reverses ADR 0025's operating model, and a rollback would still need the same comparison.
- **Umbraco Deploy**, the paid product, which replaces uSync: the exit cost is high, and it does not remove the need for expand and contract.
- **Review alone.**
  It cannot stop a rollback, which starts files nobody reviews against the newer database.

## Decision

1. **A guard at start-up.**
   It handles uSync's per-item import notification.
   For each schema item it compares the incoming file with the current item, and holds the whole item back if it would remove or rename a property, composition, allowed block or type, unless that exact change is declared in the contraction list shipped in the image.
   - It fails closed: anything it cannot read, or a handler it does not know, is held back.
   - It never lets through a composition removal before Umbraco 17.9.0, or a page type deletion while pages of that type exist.
   - Held-back items are logged by name and reported by `/health/schema`, which stays out of readiness.
2. **One framework-free model of the schema surface**, in `UmbracoSample.Domain`.
   The guard and the repository tests both use it, so start-up and CI cannot disagree about what counts as a removal.
   It gets property tests and mutation testing.
3. **Checks before merge.**
   Repository tests compare the schema files with the committed surface record at the merge base.
   - Every removal, rename or narrowing needs a contraction entry.
   - The entry must name an existing earlier production release, and nothing in the repository may still use the item.
   - `_clean` files are banned.
   - `uSync.FolderChecks` checks each host's merged folders.
4. **A contraction is a release of its own.**
   It ships alone, after a production release that stopped using the item.
   The owner marks production releases with `prod/YYYY-MM-DD.N` tags, through a script that refuses a mixed contraction release and records the restore point.
   Only the owner may create such tags.
   Dev rehearses each contraction when it merges.
5. **Recovery.**
   Production keeps 14 days of point-in-time backups.
   A database job restores one field's values from a copy, and the weekly restore drill on dev exercises it.

## Consequences

- This amends ADR 0015's consequences: a rollback now keeps the newer release's additions and their content, and leaves `/health/schema` Unhealthy, naming them, until the newer release is deployed again.
  This is expected, and the runbook says so.
  Readiness and the probes are unaffected.
- Removing anything from the schema takes at least two production releases.
  Unused fields stay in the back office until the contraction release, and the editor guide says when one is being retired.
- An additive change inside a file that also removes something is held back with it.
  Expand and contract therefore never share a release.
- New records to keep: a surface record and a contraction list beside each schema folder.
  `make schema-surface` regenerates the record.
- Narrowings, such as a new mandatory flag or a removed dropdown option, are caught before merge only.
  At start-up they apply as today.
- A uSync upgrade that adds a schema handler holds its items back until the guard learns it.
  The clean-start integration test shows this at once.
- The tag rule is a repository setting outside the code (threat model 0002, T16 and R6).
- Revisit when the site runs more than one replica (DEV-015), when production deployment is automated (ADR 0013), or when uSync or Umbraco changes how imports remove items.
