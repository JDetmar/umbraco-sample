# Manual keyboard and screen-reader check

Automated checks (axe, keyboard journeys, contrast tests) find only part of real accessibility problems (ES-036). This check covers the rest by hand. Run it before the first public release, after a change to the layout or a component's markup, and at least every six months. Record each run in the ledger (see the end of this page).

Time: about 30 minutes. Run it under `make run`: the fixture pages exist only in Development and CI, and the lead form is on only there.

## Pages

| Page | Path | Why |
|---|---|---|
| Home | `/` | Layout, header and footer |
| Maximal fixture | `/fixture-maximal/` | Every component with all fields filled |
| Minimal fixture | `/fixture-minimal/` | Every component with only required fields |
| Empty fixture | `/fixture-empty/` | Components with nothing optional filled |
| Background video fixture | `/fixture-page-header-video/` | A page header whose video starts by itself, and the control that pauses it |
| Form fixture | `/fixture-form/` | The lead form, its errors and its thank-you |
| Not found | `/this-page-does-not-exist/` | The 404 page |

## 1. Keyboard only (any browser)

Put the mouse aside. In Safari, first turn on Safari > Settings > Advanced > "Press Tab to highlight each item on a webpage" (or hold Option while pressing Tab); by default Safari's Tab stops only on text fields and pop-up menus, skipping links and buttons. In Firefox on macOS, also turn on System Settings > Keyboard > Keyboard navigation, which Firefox follows for links. On each page:

1. Press Tab once. The first stop is "Skip to main content", and it is visible. Press Enter: focus moves to the main content.
2. Tab through the whole page. Every link, button and field is reached, in reading order, and each shows a clear focus outline.
3. Nothing traps focus, and nothing receives focus while it is invisible.
4. Enter follows links and Space or Enter presses buttons.
5. In the main navigation, Enter or Space on "Components" opens its panel, and Tab moves into it; Escape closes it and returns focus to the button. Opening "Project" closes "Components". In a window narrower than 768 pixels, the Menu button opens and closes the same navigation, and Escape closes an open panel first, then the menu.
6. On the maximal fixture: Enter or Space opens and closes an accordion item, and in "Frequently asked questions" opening one item closes the other (also in a browser without native exclusive details, such as an older Firefox, where the site module does it). In the tabs, arrow keys, Home and End move between tabs and show their panels, and Tab then moves into the panel. Following an "On this page" link moves focus to its heading.
7. On the form: submit it empty. Focus moves to the error summary, and each error links to its field (or to its message, for consent). Fill it in and submit. Focus moves to the thank-you message.
8. On the background video fixture: the video plays three times and the image returns. Tab reaches its control after the banner's link; Enter and Space pause and play the video. Turn on reduced motion in the system's settings and reload: the image stays still, and the control offers to play the video.
9. Zoom to 200% (Cmd or Ctrl and +). Nothing overlaps and no text is cut off (text resize).
10. Zoom to 400% in a 1280-pixel-wide window, or make the window 320 pixels wide. Content reflows into one column with no sideways scrolling (reflow). `e2e/tests/reflow.spec.mjs` checks the home page, the maximal fixture and the form at 320 pixels in every theme; check the other pages here.
11. Apply the WCAG text spacing values (line height 1.5, paragraph spacing 2 times the font size, letter spacing 0.12 and word spacing 0.16 times the font size), for example with a text spacing bookmarklet. No text is cut off or overlaps (text spacing). No automated test checks this.

## 2. Screen reader

On macOS use VoiceOver with Safari: turn it on with Cmd+F5 (Fn+Cmd+F5, or press Touch ID three times, on a Mac with Touch ID). On Windows use NVDA with Firefox or Chrome; its NVDA key is Insert, or Caps Lock in the laptop layout. On each page:

1. Open the landmarks list (VoiceOver rotor: Ctrl+Option+U, then Left or Right arrow to change list; NVDA elements list: NVDA+F7). It includes banner, main and content information (NVDA: content info), and navigation landmarks named Utility, Main, Footer and Social media, plus Breadcrumb on every page except the home and not-found pages; the form page also has a region named after the form.
2. Open the headings list. There is one h1 that names the page, and the levels make sense without skipping.
3. Open the links list. Every link makes sense out of context: no "click here", and no two links with the same text going to different places.
4. Go to the top (VoiceOver: Ctrl+Option+Home, or Fn+Ctrl+Option+Left arrow on a laptop; NVDA: Ctrl+Home), then read the whole page (VoiceOver: Ctrl+Option+A; NVDA: NVDA+Down arrow). Images are described, or skipped when they are decorative.
5. The "Components" and "Project" navigation buttons announce as collapsed or expanded, and the last breadcrumb announces as the current page. On the maximal fixture, each accordion summary announces as collapsed or expanded; record whether the screen reader also lists the heading inside it in the headings list. The tabs announce as tabs, "1 of 3", selected.
6. On the form: each field announces its label and whether it is required. After sending, the page reloads and the error summary or the thank-you message is read out.
7. On the background video fixture: the video is never announced. After the banner's text and link comes a button named "Pause background video"; pressing it pauses the video, and the name becomes "Play background video".

## 3. Background video on an iPhone

No automated browser stands in for Safari on a phone. The fixtures are not on dev, so open the sample site's `/sustainability/` there; its clip is bands of colour that replace the header image.

1. After the page loads, the video plays inside the banner, never full screen and with no player controls of Safari's own. After three plays the image returns.
2. The button in the banner's corner pauses and plays it.
3. Turn on Low Power Mode (Settings > Battery) and reload. If Safari does not play the video, the image stays and the button offers to play it; pressing the button plays it inside the banner.

## Recording a run

Add one `evidence` line to the ES-036 obligation "Periodic real keyboard and screen-reader assessment" in `docs/engineering-conformance.yml`: the date, who ran it, browser and screen reader with versions, the pages checked, and the problems found. Open an issue or a pull request for each problem. A run with no problems is still recorded. After the first recorded run, that obligation's status and DEV-008 are updated to match.
