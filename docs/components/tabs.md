# Tabs

Two to six panels of text, one shown at a time.
Element type `tabsBlock` (tabs: `tabItem`), view `Views/Partials/Components/Tabs.cshtml`, model `TabsModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | No | Rendered as `h2`; names the tab list |
| Tabs | `tabs` | Block List of `tabItem`, 2 to 6 (`Tab list`) | Yes | |

Each tab has a label (`label`, Textstring, required) and text (`text`, Rich text (nested), required).

## Without script

The server renders a list of links, one per tab, and the panels as headed sections: each panel has the tab's label as a heading (`h3` under the tabs heading, `h2` without one).
The first panel is shown; a link shows its panel instead, as the fragment target (`:target`), so every panel is reachable and a link to `#tab-…` opens that panel even without script.

This differs from showing every panel at once, on purpose.
The script must not move anything when it runs (the cumulative layout shift budget in `e2e/lighthouserc.cjs`), and showing every panel first and hiding all but one when the module runs would shift everything below the block.
Starting with one panel shown means the page looks the same before and after, and an end-to-end test checks that the block's height does not change.

## With script

The site module (`frontend/src/tabs.js`) applies the WAI-ARIA tabs pattern to the same elements:

- The list becomes a `tablist` named by the heading, and each link a `tab` with `aria-selected` and `aria-controls`; each panel becomes a `tabpanel` named by its tab and focusable.
- Roving tabindex: only the selected tab is in the Tab order; Tab moves on to its panel.
- Left and Right arrows move between tabs and wrap around; Home and End go to the first and last. Activation is automatic: moving to a tab selects it. Space and Enter also select.
- The selected panel's id goes into the address with `history.replaceState`, which neither scrolls nor adds history, so the address can be shared; opening it selects that tab.

- Clicks and keys with Ctrl, Cmd, Alt or Shift keep their browser meaning (open in a new tab, back, forward).
- The selected tab is marked by its border and colour, not by a heavier weight, so the tab list never changes width or wraps when the module runs.
- The address fragment is compared as it is, never decoded, so a malformed one cannot stop the module.

On paper every panel prints under its own heading and the tab list is hidden ([themes.md](../themes.md#print)).

Panel ids are `tab-` followed by the first eight characters of the block's key and the tab's position, so they stay the same while the block exists.

**Not rendered when** no tab has both a label and visible text. A tab missing either is skipped; when only one is left, it renders as a plain headed section with no tab list, because one tab is not a choice.

**Fixtures:** the minimal fixture has two tabs and no heading. The maximal fixture has a heading and three tabs, one with a link and a heading in its text.
