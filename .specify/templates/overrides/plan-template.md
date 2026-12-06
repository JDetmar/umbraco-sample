# Implementation Plan: [FEATURE]

**Feature Directory**: `specs/[timestamp-feature-name]` | **Date**: [DATE] | **Spec**: [link]

**Input**: Feature specification from `specs/[timestamp-feature-name]/spec.md`, approved by the owner.

**Note**: This template is filled in by the `__SPECKIT_COMMAND_PLAN__` command; its definition describes the execution workflow.

## Summary

[The primary requirement from the spec, and the technical approach]

## Technical Context

<!--
  The stack is fixed and is not restated here. It is in CLAUDE.md (commands, layout, rules)
  and the ADR index (docs/adr/README.md). List only what this feature adds or changes.
-->

**New or changed dependencies**: [None, or each one. A new one needs an entry in docs/dependencies.md and the owner's approval first (ES-015)]

**Content model**: [Document, element and data types and property aliases added or changed; in the shared schema (`make schema`, ADR 0025) or one host's folder]

**Stores and external systems**: [Database, media store, search index, the MAP, or none]

**Scale**: [The bound that keeps this working at 1,500 pages and many sites: query shape, index, paging; or N/A with the reason]

**Unknowns**: [Each NEEDS CLARIFICATION item, resolved in research.md]

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

<!--
  Fill these tables by following the standard's "plan a change" workflow: name what the change
  touches, read each clause in full, and write the obligation and its evidence.
  A gate fails when a row has no evidence planned and no ledger entry under "Deviations".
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
- **Threat model**: [The model to update and what changes, or "No trust boundary, authorization, external input or personal data is touched"]
- **Dependency**: [The proposal in docs/dependencies.md, or "None"]

## Project Structure

### Documentation (this feature)

<!-- Keep only the files this feature needs. Most CMS features need the three marked "always". -->

```text
specs/[timestamp-feature-name]/
├── spec.md              # Always. Approved by the owner
├── plan.md              # Always. This file
├── tasks.md             # Always. Written by __SPECKIT_COMMAND_TASKS__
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
> A plan never justifies or approves a deviation (ES-038). It records the ledger entry and stops for the owner
> where the entry is an exception or an accepted risk.

| Rule | Ledger entry | Kind | Owner approval |
|---|---|---|---|
| [e.g. ES-NNN, obligation] | [DEV-NNN in docs/engineering-conformance.yml] | [gap / exception / accepted_risk] | [Not needed for a gap / link] |
