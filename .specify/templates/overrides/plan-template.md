# Implementation Plan: [FEATURE]

**Feature Directory**: `specs/[timestamp-feature-name]` | **Date**: [DATE] | **Spec**: [link]

**Input**: Feature specification from `specs/[timestamp-feature-name]/spec.md`, approved by the owner.

**Note**: This template is filled in by the `/speckit-plan` command; its definition describes the execution workflow.

## Summary

[The primary requirement from the spec, and the technical approach]

## Technical Context

<!--
  The stack is fixed and is not restated here. List only what this feature adds or changes.
-->

**Language, framework, storage, testing and target platform**: As in CLAUDE.md (commands, layout, rules) and the ADR index (docs/adr/README.md); read them before writing tasks

**New or changed dependencies**: [None, or each one. A new one needs an entry in docs/dependencies.md and the owner's approval first (ES-015)]

**Content model**: [Document, element and data types and property aliases added or changed; in the shared schema (`make schema`, ADR 0025) or one host's folder]

**Stores and external systems**: [Database, media store, search index, the MAP, or none]

**Scale**: [The bound that keeps this working at 1,500 pages and many sites: query shape, index, paging; or N/A with the reason]

**Unknowns**: [Each NEEDS CLARIFICATION item, resolved in research.md]

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

<!--
  Fill these tables by following the planning workflow that accompanies the standard: name what
  the change touches, read each clause in full, and write the obligation and its evidence.
  A gate passes when every row has its evidence planned. A row without evidence is listed under
  "Deviations", and the gate then passes only as that section allows.
-->

### Clauses and Evidence (principle I)

| Clause | Obligation that applies | Evidence planned | Comes first? | Needs the owner? |
|---|---|---|---|---|
| [ES-NNN] | [The obligation, in the clause's words] | [Test, CI check or document] | [Yes: threat model or ADR before code / No] | [Yes: dependency, exception / No] |

### Framework Requirements (principle II)

| ID | Effect of this feature | Status in docs/traceability.md after |
|---|---|---|
| [From the spec's table] | | |

### Before Implementation (principle V)

- **ADR**: [The significant decision and its ADR number, or "No significant decision", with the reason]
- **Threat model**: [The model to update and what changes, or "No ES-023 trigger applies", after reading the clause's full list]
- **Dependency**: [The proposal in docs/dependencies.md, or "None"]

## Project Structure

### Documentation (this feature)

<!-- Keep only the files this feature needs. Most CMS features need the three marked "always". -->

```text
specs/[timestamp-feature-name]/
├── spec.md              # Always. Approved by the owner
├── plan.md              # Always. This file
├── tasks.md             # Always. Written by /speckit-tasks
├── research.md          # Only if there were unknowns. Minor choices only: a significant one is an ADR
├── data-model.md        # Only if the content model changes: types, aliases, validation
├── contracts/           # Only for a new external interface (an API, a webhook)
└── quickstart.md        # Only if a manual check is needed that no automated test covers
```

### Source Code (principle VI)

<!--
  Shared libraries and the shared schema hold no content and no site-specific value (ADR 0020).
  Place every new or changed file, and say why it belongs there.
-->

| New or changed file or folder | Shared library, shared schema or host | Why it belongs there |
|---|---|---|
| [e.g. src/UmbracoSample.Governance/...] | [Shared] | [Every host needs it, and it holds no site value] |

## Deviations

> **Fill ONLY if a rule in the standard, the framework or CLAUDE.md cannot be met.**
> A plan never justifies or approves a deviation, and new work does not open a new gap to pass its own gate (ES-038).

| Rule | Kind | Ledger entry or record | Gate |
|---|---|---|---|
| [ES-NNN, the MUST that an open ledger entry already covers] | Existing gap | [DEV-NNN, and why this feature does not worsen it] | Passes |
| [ES-NNN, a MUST this feature cannot meet] | Exception or accepted risk | [Proposed DEV-NNN, with approver left for the owner] | Stops until the owner approves it in the ledger |
| [ES-NNN, a SHOULD this feature departs from] | SHOULD departure | [The consequence and reason, here or in an ADR] | Passes |
