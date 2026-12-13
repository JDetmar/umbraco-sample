# Call to action

A short prompt with one link. Element type `ctaBlock`, view `Views/Partials/Components/CallToAction.cshtml`, model `CtaModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Text | `text` | Textarea | No | |
| Link | `link` | Single link | Yes | Unsafe URLs are dropped, which also stops the block from rendering |

## Colours and shape

The block takes the theme's call-to-action colours (`color.cta.*`, docs/themes.md): its band, text and focus ring, heading, and button.
The four themes make it an accent band with a light button; a theme may make it a section in the page colour with its primary button instead.
Its side padding is the theme's `inset.cta`, so a call to action in the page colour can line up with the text around it.
The contrast tests check each of its pairs in every theme.

**Not rendered when** the heading is empty or there is no safe link.

**Fixtures:** the minimal fixture has a heading and a relative link. The maximal fixture adds supporting text and an absolute link.
