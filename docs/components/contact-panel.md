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

**Not rendered when** the heading is empty.

**Fixtures:** the minimal fixture has the heading only. The maximal fixture has text, a contact with every field, a phone number with brackets and spaces, and a link to the contact page.
