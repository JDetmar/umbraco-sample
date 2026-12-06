# Feature Specification: [FEATURE NAME]

**Feature Directory**: `specs/[timestamp-feature-name]`

**Created**: [DATE]

**Status**: Draft

<!--
  Status is one of: Draft, Approved, Implemented.
  The owner approves a spec before implementation starts (CLAUDE.md, "Spec-driven features").
  On approval, record it under "Owner approval" at the end and set the status to Approved.
-->

**Input**: User description: "$ARGUMENTS"

**Tests**: Requested for every user story (constitution, principle IV).

<!--
  This spec says what the feature does for editors, visitors and operators, and why.
  It names no types, aliases, classes or files: those belong in plan.md.
  A spec records a change. After the merge, the component pages, ADRs and the traceability
  page are the lasting truth, and this file is not edited again.
-->

## User Scenarios & Testing *(mandatory)*

<!--
  Stories are ordered by priority (P1 first). Each one can be built, tested and shown on its own.
  The actor is usually an editor, a site visitor, a developer adding a site, or an operator.
  Acceptance scenarios become fixtures, contract tests and end-to-end journeys in tasks.md.
-->

### User Story 1 - [Brief Title] (Priority: P1)

[Describe this journey in plain language]

**Why this priority**: [The value, and why it comes first]

**Independent Test**: [How this story is checked on its own]

**Acceptance Scenarios**:

1. **Given** [initial state], **When** [action], **Then** [expected outcome]
2. **Given** [initial state], **When** [action], **Then** [expected outcome]

---

### User Story 2 - [Brief Title] (Priority: P2)

[Describe this journey in plain language]

**Why this priority**: [The value, and why it has this priority]

**Independent Test**: [How this story is checked on its own]

**Acceptance Scenarios**:

1. **Given** [initial state], **When** [action], **Then** [expected outcome]

---

[Add more user stories as needed, each with a priority]

### Edge Cases

- What happens when [boundary condition]?
- What does the editor or visitor see when [error scenario]?

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: [Actor] MUST be able to [capability]
- **FR-002**: The site MUST [behaviour]

*Mark an unclear requirement like this (at most three in a spec):*

- **FR-003**: The site MUST [NEEDS CLARIFICATION: the question, and the options]

### Content the Editor Manages *(include if the feature adds or changes content)*

- **[Content item]**: [What it represents, what the editor fills in, what is required]

## CMS Considerations *(mandatory)*

<!--
  Answer each heading in a sentence or two, in editor and visitor terms.
  Write "Not affected" with the reason where the feature does not touch it. Keep all seven headings:
  this replaces the general instruction to remove sections that do not apply.
  The IDs are the framework requirements each question comes from (docs/engineering-rigor-framework.md).
-->

### Editor Experience (ARC-01, CMP-04)

[What the editor sees: fields, help text, validation, and what guides them to supply alt text and plain language]

### Rendering States (ARC-02, TST-05)

[What a visitor sees with empty, minimal and maximal content, and when nothing is rendered]

### Accessibility (CMP-01, TST-13)

[Keyboard path, heading level, alt text, focus and contrast, in every theme]

### Sites and Themes (ARC-05)

[Which hosts and sites get the feature, what is set per site, and how it looks in each theme]

### Scale (TST-14)

[How it behaves on a site of 1,500 pages, and on an instance with many sites: lists the editor scans, searches, reports]

### URLs and Search (TST-08, TST-15, ARC-08)

[New or changed URLs, redirects, metadata, structured data, sitemap]

### Third Parties and Personal Data (TST-10, CMP-03, ARC-06)

[Any new script, host, frame or tracker; any field that collects personal data and who must approve it]

## Framework Requirements Touched *(mandatory)*

<!-- One row per framework ID this feature moves, meets or risks. The plan carries these into its gate. -->

| ID | How this feature affects it |
|---|---|
| [e.g. GOV-03] | [e.g. Adds the scheduled flagging the requirement asks for] |

## Success Criteria *(mandatory)*

<!-- Measurable, and free of implementation detail. -->

- **SC-001**: [Measurable outcome, e.g. "An editor finds every page overdue for review in one list"]
- **SC-002**: [Measurable outcome]

## Assumptions

- [Assumption made where the description did not say]

## Out of Scope

- [What this feature deliberately leaves out, and where that is tracked if anywhere]

## Owner Approval

<!-- Filled in when the owner approves, as: 2026-01-31, [approval](link to the pull request review or message). -->

- **Approved**: [not yet]
