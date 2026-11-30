# Callout

A short, highlighted note: information, a note or a warning.
Element type `calloutBlock`, view `Views/Partials/Components/Callout.cshtml`, model `CalloutModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Tone | `tone` | Dropdown: Info, Note, Warning (`Callout tone`) | No | Information when empty or not in the list |
| Heading | `heading` | Textstring | No | Rendered as `h2` |
| Text | `text` | Rich text (nested) | Yes | Keep it short; offers `h3` only |

The tone is written out above the heading ("Information", "Note", "Warning"), so it never rests on colour alone (WCAG 1.4.1).
The edge colour repeats it, from the tokens `color.callout.info`, `.note` and `.warning`, each tested at 3:1 against the surface and the page.
A callout is part of the page, not news that interrupts, so it has no `role="alert"` or live region.

**Not rendered when** the text has no visible content.

**Fixtures:** the minimal fixture has text only. The maximal fixture has one callout of each tone, each with a heading.
