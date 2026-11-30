# Manual keyboard and screen-reader check

Automated checks (axe, keyboard journeys, contrast tests) find only part of real accessibility problems (ES-036). This check covers the rest by hand. Run it before the first public release, after a change to the layout or a component's markup, and at least every six months. Record each run in the ledger under DEV-008.

Time: about 30 minutes. Use dev or `make run`.

## Pages

| Page | Path | Why |
|---|---|---|
| Home | `/` | Layout, header and footer |
| Maximal fixture | `/fixture-maximal/` | Every component with all fields filled |
| Empty fixture | `/fixture-empty/` | Components with nothing optional filled |
| Form fixture | `/fixture-form/` | The lead form, its errors and its thank-you (only where the form is on) |
| Not found | `/this-page-does-not-exist/` | The 404 page |

## 1. Keyboard only (any browser)

Put the mouse aside. On each page:

1. Press Tab once. The first stop is "Skip to main content", and it is visible. Press Enter: focus moves to the main content.
2. Tab through the whole page. Every link, button and field is reached, in reading order, and each shows a clear focus outline.
3. Nothing traps focus, and nothing receives focus while it is invisible.
4. Enter follows links and Space or Enter presses buttons.
5. On the form: submit it empty. Focus moves to the error summary, and each error links to its field. Fill it in and submit. Focus moves to the thank-you message.
6. Zoom to 200% (Cmd or Ctrl and +). Nothing overlaps, no text is cut off, and there is no sideways scrolling.

## 2. Screen reader

On macOS use VoiceOver (Cmd+F5) with Safari. On Windows use NVDA with Firefox or Chrome. On each page:

1. Open the landmarks list (VoiceOver rotor: Ctrl+Option+U, then the arrow keys; NVDA: Insert+F7). It lists the banner, main and content information landmarks.
2. Open the headings list. There is one h1 that names the page, and the levels make sense without skipping.
3. Open the links list. Every link makes sense out of context: no "click here", and no two links with the same text going to different places.
4. Read the page from the top (VoiceOver: Ctrl+Option+A; NVDA: Insert+Down arrow). Images are described, or skipped when they are decorative.
5. On the form: each field announces its label and whether it is required. Errors are announced when they appear, and so is the thank-you message.

## Recording a run

Add one line to the DEV-008 evidence in `docs/engineering-conformance.yml`: the date, who ran it, browser and screen reader with versions, the pages checked, and the problems found. Open an issue or a pull request for each problem. A run with no problems is still recorded.
