# Key figures

Two to six figures, each with a label.
Element type `keyFiguresBlock` (figures: `keyFigureItem`), view `Views/Partials/Components/KeyFigures.cshtml`, model `KeyFiguresModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | No | Rendered as `h2` |
| Figures | `figures` | Block List of `keyFigureItem`, 2 to 6 (`Key figure list`) | Yes | The back office enforces the range |

Each figure:

| Property | Alias | Type | Required |
|---|---|---|---|
| Value | `value` | Textstring | Yes |
| Label | `label` | Textstring | Yes |

The figures are a list; each item reads as one phrase, value then label ("98% of pages pass the checks"), and the visual order matches the reading order.
The value is text, so editors write it as it should read, with its unit.

**Not rendered when** no figure has both a value and a label. A figure missing either is skipped.

The figures share their row out between them (`auto-fit`), so while the page arrives a figure moves when the next one comes in: a known limit (components [README](README.md), "Nothing on screen moves while the page arrives").

**Fixtures:** the minimal fixture has two figures and no heading. The maximal fixture has a heading and five figures.

## Colours and type

The block takes the theme's key-figures tokens (`color.figures.*`, `font.case.figure-label`, `font.letter-spacing.figure-label`, docs/themes.md): its band, heading and figures, focus ring, labels and the rule above each figure, and its labels' case and tracking.
The four themes make it a dark band, aliased to the inverse tokens; a theme may make it light or the page colour instead, with no change to a shared stylesheet.
The rule is decoration and has no contrast pair; the text, the labels and the focus ring are tested on the band in `frontend/test/tokens.test.mjs`.
