# Image

One image as a `figure`, with an optional caption and credit.
Element type `imageBlock`, view `Views/Partials/Components/Image.cshtml`, model `FigureModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Image | `image` | Image media picker | Yes | The alt text comes from the media item's `altText` |
| Caption | `caption` | Textarea | No | In `figcaption` |
| Credit | `credit` | Textstring | No | In `figcaption`, as "Credit: …" |

The image is lazy-loaded.
A caption describes the image for everyone; it does not replace alt text.

It is drawn across the page column, at most 74rem (1184 px) wide.
It is requested at 1600 px, for screens of two pixels per CSS pixel, and offers the browser a `srcset` at 400, 800 and 1200 px below that, then at the file's own width or 1600 px, whichever is smaller, with `sizes` of `(min-width: 76rem) 74rem, 100vw`.
A desktop screen of one pixel per CSS pixel then loads the 1200 px copy rather than the 1600 px one.
No width above the file's own is ever offered or requested, because the image pipeline would enlarge the file: the `src` asks for the smaller of the two, and `width` and `height` give the size served.

**Not rendered when** there is no image or its media item has no alt text, even with a caption.

**Fixtures:** the minimal fixture has the image only. The maximal fixture adds caption and credit, and has a block whose image has no alt text, which is not shown.
