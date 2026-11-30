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
- A phone number keeps its written form as the link text. The `tel:` link keeps only a leading `+` and the digits, so spaces, dots, dashes and brackets do not break it. It needs at least three digits and no other characters, so "call me" or "ext. 5" is left out.

**Not rendered when** the heading is empty.

**Fixtures:** the minimal fixture has the heading only. The maximal fixture has text, a contact with every field, a phone number with brackets and spaces, and a link to the contact page.
