# In-page navigation

Links to the headings of the other blocks on the page.
Element type `inPageNavBlock`, view `Views/Partials/Components/InPageNav.cshtml`, model `InPageNavModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | No | Visible label above the links; "On this page" when empty |

The links are not entered by the editor: they are built on the server from the page's mapped components (`PageBody.Arrange`), in page order.
A component is a target when it renders a visible `h2` heading of its own (`IHeadedComponent`): for example a hero, a card grid with a heading or a callout with a heading.
Headings inside rich text, a logo strip heading that is hidden on screen, and the lead form are not targets.
The navigation is left out when the page has fewer than two targets.

Each target heading gets an id and `tabindex="-1"`, only on pages with an in-page navigation.
The id is `section-` followed by the heading text in lower-case ASCII letters and digits joined by hyphens, with `-2`, `-3` and so on for repeated headings (`Anchor`).
Renaming a heading can change its id, and so the address of its section (`#section-…`).
A link to an id that no heading on the page has any more opens the page at the top, with no error.
The prefix keeps them apart from the layout's own ids, such as `main`.
Because the heading is focusable, following a link moves keyboard focus to it, with or without script, so the next Tab continues from there.

The navigation is a `nav` labelled by its visible title (`aria-labelledby`), so its name is the label editors see: "On this page" unless they set another.
The default wording lives in the view, not in the shared library, which holds no site text (ADR 0020).

**Fixtures:** the maximal fixture has an in-page navigation after its page header, linking to every block heading on the page.
