# Steps

Two to eight numbered steps.
Element type `stepsBlock` (steps: `stepItem`), view `Views/Partials/Components/Steps.cshtml`, model `StepsModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Steps | `steps` | Block List of `stepItem`, 2 to 8 (`Step list`) | Yes | The back office enforces the range |

Each step has a title (`title`, Textstring, required, rendered as `h3`) and optional text (`text`, Textarea).

The steps are an ordered list that keeps its own markers, so the numbers belong to the list and assistive technology announces them; they are not generated text.

**Not rendered when** the heading is empty or no step has a title. A step without a title is skipped.

**Fixtures:** the minimal fixture has two titled steps. The maximal fixture has three steps with text.
