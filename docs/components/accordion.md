# Accordion

Items that open and close, such as frequently asked questions.
Element type `accordionBlock` (items: `accordionItem`), view `Views/Partials/Components/Accordion.cshtml`, model `AccordionModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | No | Rendered as `h2` |
| FAQ mode | `faqMode` | True/false | No | Adds FAQPage structured data |
| One open at a time | `singleOpen` | True/false | No | Opening an item closes the others |
| Items | `items` | Block List of `accordionItem`, 1 to 20 (`Accordion items`) | Yes | |

Each item has a summary (`summary`, Textstring, required) and text (`text`, Rich text (nested), required).

## Behaviour

Every item is a native `details` element with a `summary`, so it opens and closes without script, by mouse, Enter or Space, and assistive technology announces it as expanded or collapsed.
The summary holds a heading, `h3` under the accordion heading or `h2` when there is none, so the outline stays correct.
Not every browser and screen reader exposes a heading inside a `summary` (some read the summary as a button and flatten what is inside it); the manual check (`docs/accessibility-manual-check.md`) records what each screen reader does.
"One open at a time" gives the items a shared `details name`, which current browsers honour natively; for browsers that do not, the site module (`frontend/src/accordion.js`) closes the other items when one opens.
The end-to-end tests run in a browser with native support, so they prove the native behaviour, and the fallback never runs there (the end-to-end coverage summary shows its lines as not run). `frontend/test/accordion.test.mjs` runs the fallback's logic against a stand-in for the details elements: opening an item closes the others with the same name, leaves other names and unnamed or empty-named items alone, and adds no listener where the browser is native. It also checks that the view still carries the attributes the module looks for. It does not run the fallback in a real browser: that evidence is item 6 of the manual check (`docs/accessibility-manual-check.md`), in a browser without native exclusive details.

On paper every item prints open, through `::details-content`, where the browser supports it ([themes.md](../themes.md#print)).

## FAQ mode

With FAQ mode on, the page's structured data describes the page as an `FAQPage` as well as a `WebPage` (`PageStructuredData`, ARC-08).
Each question is an item's summary and each answer is its text as a reader sees it: tags removed, entities decoded and white space collapsed (`AccordionItemModel.PlainText`).
Only items that render are included, so the structured data never says more than the page shows.
Several accordions in FAQ mode on one page add their items to one list.

**Not rendered when** no item has both a summary and visible text. An item missing either is skipped.

**Fixtures:** the minimal fixture has one item and no heading. The maximal fixture has an FAQ-mode accordion with one item open at a time, including a link and a heading in an answer, and a second accordion where several items can be open.
