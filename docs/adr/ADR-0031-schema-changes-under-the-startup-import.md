# 0031. Schema changes under the startup import (amends 0013, 0015 and 0019)

- Status: Accepted by the owner on 2026-12-11 (project thread, "approved", on PR #159), with the spec amendments it proposed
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
- a dropped composition hides its values and also deletes unrelated value rows (Umbraco issue 24614, fixed in 17.9.0);
- a change of a field's language variation or data type moves or strands its stored values (research R17).

So a release that stops using a field can delete its content in the same deploy, and a rollback deletes or hides whatever the newer release added.
ES-014 requires destructive contraction in a later deployment, after consumers stop relying on the old shape; ES-031 requires that containment preserve schema and data compatibility.
The ledger records the gap as DEV-005.

## Alternatives considered

- **uSync's `NoRemove` setting.**
  It stops property removal and delete markers, but not composition, allowed-block, alias or variation changes.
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
   For each schema item it finds the current item exactly as uSync will: by key, then by alias.
   It compares the incoming file with that item, and holds the whole item back if the file would make a guarded change, unless that exact change is declared in the list shipped in the image.
   The guarded changes are:
   - a removal of a property, composition or allowed block, or the deletion of a type, data type, template or language;
   - a rename of a property or type;
   - a reshape: a change to a field's data type or language variation, or to a data type's editor.
     The spec's FR-001 does not list reshapes; this decision adds them.

   How it behaves:
   - It fails closed: anything it cannot read, or a handler it does not know, is held back.
   - It holds back an item whose file would reach, through the alias, a current item with another key.
   - It never lets through a composition removal before Umbraco 17.9.0.
   - It never lets through a page type deletion while pages of that type exist, or a data type deletion while any property uses that data type.
   - It never lets through a declared contraction of an item that a later release recovered: the guard keeps the recovered keys in the database, so an older image respects them on a rollback.
   - Narrowings are not held back at start-up.
     They are a new mandatory flag or validation pattern, a tighter block limit, a removed list option and a removed allowed child type.
     None of them hides stored values.
   - Held-back items are logged by name and reported by `/health/schema`, which stays out of readiness.
2. **One framework-free model of the schema surface**, in `UmbracoSample.Domain`.
   The guard and the repository tests both use it, so start-up and CI cannot disagree about what counts as a removal.
   It gets property tests and mutation testing.
3. **Checks before merge.**
   Repository tests parse the schema files at the merge base and compare them with the current files.
   Every difference other than an addition or loosening needs an entry in the folder's declaration list, with rules by kind:
   - **A removal or rename** is a contraction.
     It names an earlier production release after which nothing used the item, and it ships in a contraction-only release.
     Nothing in the repository may still refer to the item: to that property of that type, or to that type.
     An alias that other types also use is checked against references to the declared type only, with any remaining mention acknowledged in the entry for review.
   - **A reshape** is a contraction too.
     It names an earlier production release and ships in a contraction-only release, but the field stays in use, so references are allowed.
   - **A narrowing** needs only a reviewed entry: its reason and what editors must do.
     The field is still in use and the change ships in any release.

   The checks also do three more things:
   - Entries are kept as history.
     When a release re-adds a removed item for recovery, it marks the entry as recovered, which ends both its authorization and its block on references.
   - `_clean` files are banned.
   - `uSync.FolderChecks` checks each host's merged folders.
4. **Contractions are released on their own.**
   The owner marks production releases with `prod/YYYY-MM-DD.N` tags.
   The owner's script refuses a contraction release that contains any other change, comparing both paths and the schema surface since the previous tag.
   It records the restore point in the tag.
   Only the owner may create such tags.
   Dev rehearses each contraction when it merges.
5. **Before production exists** (FR-010 as amended by the owner on 2026-12-11).
   While no `prod/*` tag exists, a contraction may name `pre-production` as its earlier release.
   The contraction-only and restore-point rules start with the first production release.
   Once a `prod/*` tag exists, every new contraction must name one.
   Without this rule, no removal, rename or reshape could merge until production exists.
   The alternative is to freeze those changes until then.
6. **Recovery.**
   Production keeps 14 days of point-in-time backups.
   A database job restores one property's stored rows from a copy.
   The weekly restore drill on dev exercises it on two copies of the dev database, never on the live one.
   This amends ADR 0019, whose drill restored one copy and ran a read-only check.

## Consequences

- This amends ADR 0015's consequences.
  A rollback now keeps the newer release's additions and their content.
  It leaves `/health/schema` Unhealthy, naming them, until the newer release is deployed again.
  This is expected, and the runbook says so.
  Readiness and the probes are unaffected.
- This amends ADR 0019's decision.
  The drill now uses two restore copies of the dev database, and the database job gains a command that writes, `restore-field`.
  The write is limited to those copies, and the drill's policy test widens to say so.
- This amends ADR 0013's recovery note for dev.
  A redeployed older image fails the post-deployment smoke test on `/health/schema`, as expected.
  Reverting a commit that added schema is an undeclared removal, so a revert keeps the schema files and reverts code only.
- Removing anything from the schema takes at least two production releases.
- A field that code reads cannot be renamed in place, because the rename's release may not change code and the old alias must be unused first.
  It is added under the new name, filled by editors, stopped being used, and then removed.
- Widening the drill's use of the dev deploy identity (two copies and a write command) needs the owner to re-accept threat model 0002 R4 and DEV-017 when it is built.
  Unused fields stay in the back office until the contraction release, and the editor guide says when one is being retired.
- An additive change inside a file that also has a guarded change is held back with it.
  Expand and contract therefore never share a release.
- New records to keep: a surface record and a declaration list beside each schema folder.
  `make schema-surface` regenerates the record.
- Narrowings are caught before merge only, and apply at start-up as today.
  Editors may need to fix pages before those pages publish again.
- Recovery covers fields of page, media and member types.
  A removed field of a block element keeps its values inside the block data until an editor saves the page.
  Re-adding it brings those values back.
  Pages saved since need their block value restored by hand from the copy.
- A uSync upgrade that adds a schema handler holds its items back until the guard learns it.
  The clean-start integration test shows this at once.
- One tag marks a release of both hosts, because they share the schema.
  This assumes they go to production together.
- The tag rule is a repository setting outside the code (threat model 0002, T16 and R6).
  While agents push with the owner's account (DEV-001), the rule cannot stop an agent.
  CLAUDE.md forbids agents to mark production releases, and the tag workflow records every tag.
- Revisit when:
  - the multi-site host is released separately (tags become per host);
  - the site runs more than one replica (DEV-015);
  - production deployment is automated (ADR 0013);
  - agents get their own GitHub identity (DEV-001);
  - uSync or Umbraco changes how imports remove items.
