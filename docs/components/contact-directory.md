# Contact directory

Groups of contacts under a heading.
Element type `contactDirectoryBlock` (groups: `contactGroup`, contacts: `contactCard`), view `Views/Partials/Components/ContactDirectory.cshtml`, model `ContactDirectoryModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Groups | `groups` | Block List of `contactGroup`, 1 to 12 (`Contact groups`) | Yes | |

Each group has a heading (`heading`, required, rendered as `h3`) and contacts (`contacts`, Block List of `contactCard`, 1 to 24, `Contact cards`).
Each contact has a name (required), role, email and phone, rendered and validated as in the [contact panel](contact-panel.md).

**Not rendered when** the heading is empty or no group has a heading and a named contact. Such groups and unnamed contacts are skipped.

**Fixtures:** the minimal fixture has one group with one named contact. The maximal fixture has two groups, contacts with and without each field, and a contact whose email and phone cannot be links and are left out.
