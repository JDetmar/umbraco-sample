# Media and text

An image beside a heading, formatted text and an optional link.
Element type `mediaTextBlock`, view `Views/Partials/Components/MediaText.cshtml`, model `MediaTextModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Image | `image` | Image media picker | Yes | Needs alt text on the media item (`ImageModel`) |
| Image position | `imagePosition` | Dropdown: Left, Right | No | Left when empty or unknown |
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Text | `text` | Rich text (nested) | Yes | Offers `h3` only, so headings in the text sit under the block heading |
| Link | `link` | Single link | No | Unsafe URLs are dropped |

On wide screens (48rem and up) the image and text sit side by side; below that they stack, image first.
The image is first in the source on both sides: only the layout moves it to the right, so the reading order never changes.
It is placed in the right-hand column, rather than sent after the text with `order`, so it is already there while the text has yet to arrive.
The text is centred on the image, so it still rises as its later lines arrive: a known limit (components [README](README.md), "Nothing on screen moves while the page arrives").
The image is lazy-loaded, because this block is usually below the fold.
It is requested at 1600 px and offers the browser a `srcset` of each of 400, 800 and 1200 px that is strictly below the smaller of 1600 px and the file's own width, then that smaller width (none when only that width remains, as for a file 400 px wide or narrower), with `sizes` of `(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw`: half the column from 48rem (`media-text.css`), the whole width below it.
No width above the file's own is ever offered or requested, and `width` and `height` give the size served.

**Not rendered when** the heading is empty or the text has no visible content.
An image without alt text is left out and the heading and text still render, as in the hero.

**Fixtures:** the minimal fixture has the required fields. The maximal fixture has the image on each side, a link, a third-level heading in the text, and a block whose image has no alt text.
