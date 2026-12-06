# Umbraco Sample Constitution

This file says what a spec, a plan and a task list must contain. It adds no engineering rule: every rule lives in one of the sources below, and this file points at it (ADR 0029).

## Sources, in Order of Authority

1. The owner's engineering standard (v6.2, clauses ES-001 to ES-061): the bar for every change. Its gaps are in the [conformance ledger](../../docs/engineering-conformance.yml).
2. The [engineering rigor framework](../../docs/engineering-rigor-framework.md): what a CMS site must have (OWN, ARC, ENV, TST, CMP, OPS, GOV, MSR, AI). Its status is in the [traceability page](../../docs/traceability.md).
3. The [ADRs](../../docs/adr/README.md) and [CLAUDE.md](../../CLAUDE.md): how it is done in this repository, including the commands, the layout and the agent delegation envelope.
4. The feature's spec.

A lower source never waives a higher one. Where two differ, the higher one wins and the difference is reported to the owner, not settled in a spec or plan.

## Core Principles

### I. Clauses and Evidence

A plan MUST list each ES clause the change touches, the obligation that applies, and the evidence that will show it is met: a test, a CI check or a document. Source: ES-037, ES-038, and the planning workflow that accompanies the standard.

### II. Framework Requirements

A spec MUST list each framework ID it touches, and the change MUST update the traceability page where a status changes. Source: ES-038, and the traceability page's own rule that it never claims more than the evidence.

### III. Deviations Belong to the Owner

A rule that cannot be met MUST be handled as ES-038 requires, in the ledger. A spec, plan or task list MUST NOT justify or approve it, and MUST NOT open a new gap to pass a gate: the work stops for the owner. Source: ES-038.

### IV. Tests Are Part of Every Story

Every user story MUST have the test tasks ES-037 requires, and a story with none MUST record the reason ES-037 accepts. Source: ES-037.

### V. Decisions and Threats Come First

Before implementation tasks start, a decision ES-019 calls significant MUST have its ADR, a change that meets any ES-023 trigger MUST have its threat model updated, and a new dependency MUST be proposed to the owner. Source: ES-019, ES-023, ES-015.

### VI. Shared or Host

A plan MUST place every new file in a shared library, the shared schema or one host, and say why. Source: ADR 0020, ADR 0025, and "Rules that are easy to miss" in CLAUDE.md.

## Workflow

- A spec is required above the threshold in CLAUDE.md ("Spec-driven features"). The owner approves it before implementation starts.
- Implementation ends with `make validate`, a pull request that links the spec, and review as the delegation envelope in CLAUDE.md requires.
- A spec records a change. Once the feature is complete, the component pages, ADRs, traceability page and ledger are the truth, and the spec is not edited again.

## Governance

This file is edited by hand, by pull request, with the owner's approval. `/speckit-constitution` MUST NOT be run here: it would rewrite this file from Spec Kit's default outline. It MUST NOT restate a clause, a framework requirement or a repository rule: it cites them. Where it differs from a source above, the source wins. A policy test (`SpecKitPolicyTests`) caps its length and checks its links.

**Version**: 1.0.0 | **Ratified**: 2026-12-06 | **Last Amended**: 2026-12-06
