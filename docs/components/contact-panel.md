# Contact panel

A heading, short text, an optional named contact and an optional link, for example to the contact page or an office finder.
Element type `contactPanelBlock`, view `Views/Partials/Components/ContactPanel.cshtml`, model `ContactPanelModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Text | `text` | Textarea | No | |
| Contact name | `contactName` | Textstring | No | Without a name, no contact is shown |
| Contact role | `contactRole` | Textstring | No | |
| Contact email | `contactEmail` | Textstring | No | |
| Contact phone | `contactPhone` | Textstring | No | As it should read |
| Link | `link` | Single link | No | Unsafe URLs are dropped |
| Office | `office` | Office picker (one) | No | Shows the office's name, address, phone and email ([office-finder.md](office-finder.md)) |

## Email and phone

The contact is rendered by `Views/Partials/Components/Contact.cshtml`, which the contact directory shares.
Email and phone have visible labels ("Email:", "Phone:") and are links built through `LinkModel`:

- An email address becomes a `mailto:` link only when it is a plain address: letters, digits and `. _ + -` before the `@`, and a dotted domain of letters, digits and hyphens after it. Anything that could add to the link, such as `?subject=`, `&`, a comma or `%40`, fails that rule, so the email is left out rather than shown as a link that does something else.
- A phone number keeps its written form as the link text on the page, and in the structured data of a person or an office that has one. The `tel:` link keeps only a leading `+` and the digits, so spaces, dots, dashes and brackets do not break it. It needs at least three digits and no other characters, apart from one extension at the end.
- The extension is `ext.`, `ext`, `extension`, `x` or `#`, in any case, then 1 to 7 digits that stand together. Spaces before and after the marker and one comma before it are allowed, so `202 555 0132 ext. 2`, `555-0132, Ext. 2`, `555-0132 X 2` and `555-0132x2` are all kept. The link carries the extension as an RFC 3966 parameter, built only from its digits: `tel:2025550132;ext=2`.
- Anything else leaves the phone out: no main number (`ext. 2`), two extensions, digits split by a space (`ext. 1 2`), letters after the digits, more than 7 digits, a marker not listed (`ext:`, `extn`), a comma with no marker, two commas, or any other text such as "call me" or a label. No character of the field can add another parameter or a query to the link.

Publishing a page with a phone number that is left out shows a warning in the back office, and the page still publishes (`UnusablePhoneWarning` in `src/UmbracoSample.Components`).
The warning names the page and quotes the number as written, up to 40 characters; it lists at most five numbers and counts the rest.
It covers the same four places that use this rule: a contact panel, a contact directory's cards (even one with no name), a person page and an office page.
It reads blocks only from Block List fields, so a block's JSON pasted into a text field as an example gives no warning.
An empty field and a number that is kept give no warning.
Publishing a section with all its pages gives none, like the [missing-owner warning](../editors.md#page-ownership-and-review-dates), and neither does a page published again only because the section above it was.
The number can be personal data, so it is sent only to the user who published and is never logged.

## Colours

The panel takes the theme's contact tokens (docs/themes.md): `color.contact.band` for its band, `color.contact.text` for its headings, the contact's name and its other text, `color.contact.muted` for the contact's role and the text paragraph, `color.contact.link` for its links, and `color.contact.focus` for its focus ring.
The four themes make it a dark band, aliased to the inverse tokens; a theme may make it a light section instead, with no change to a shared stylesheet.
The contact directory and key contacts share the contact markup but sit on light cards, and do not use these tokens.
Links keep their underline, so colour is never the only cue (`e2e/tests/print.spec.mjs` checks it on the maximal fixture).
The text, muted text and links are tested at 4.5:1 and the focus ring at 3:1 on the band in `frontend/test/tokens.test.mjs`.

**Not rendered when** the heading is empty.

**Fixtures:** the minimal fixture has the heading only. The maximal fixture has text, a contact with every field, a phone number with brackets and spaces, and a link to the contact page.
