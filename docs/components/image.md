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

**Not rendered when** there is no image or its media item has no alt text, even with a caption.

**Fixtures:** the minimal fixture has the image only. The maximal fixture adds caption and credit, and has a block whose image has no alt text, which is not shown.
