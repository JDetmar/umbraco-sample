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
It is requested at 1600 px, for screens of two pixels per CSS pixel, and offers the browser a `srcset` of each of 400, 800 and 1200 px that is strictly below the smaller of 1600 px and the file's own width, then that smaller width, with `sizes` of `(min-width: 76rem) 74rem, 100vw`: a 1000 px file offers 400, 800 and 1000. When only that smaller width remains, as for a file 400 px wide or narrower, the image has no `srcset` or `sizes`, and its `src` asks for that width.
A desktop screen of one pixel per CSS pixel then loads the 1200 px copy rather than the 1600 px one.
No width above the file's own is ever offered or requested, because the image pipeline would enlarge the file: the `src` asks for the smaller of the two, and `width` and `height` give the size served.

## WebP

Every content photograph that is a JPEG is offered as WebP as well, through one shared partial, `Views/Partials/Picture.cshtml`.
That covers this block, the page header, the hero, media and text, page, article and person cards, and the article and person pages.
The `img` keeps everything it had: its JPEG `src` and `srcset`, size, alt text and loading, so a browser without WebP loads what it did before.
In front of it, a `<source type="image/webp">` offers the same widths with the same `sizes`, each the same signed crop URL with `format=webp&autoorient=true` added; an image without a `srcset` offers its `src` alone as WebP.
`autoorient` turns the pixels as the file's EXIF orientation says, because browsers apply that tag to a JPEG but not to a WebP, and a phone's photograph would show on its side.
ImageSharp, which Umbraco ships, encodes the WebP files, and they are served from the site's own `/media` like the originals, so the content security policy is unchanged.
The `picture` element takes no box (`display: contents` in `base.css`), so the `img` is laid out as the component's own child; its `source` is hidden, because browsers give `source` no display of its own and in a grid it would take a cell.

Only JPEG files are offered (`ImageModel.OffersWebp`).
The image pipeline encodes WebP lossily, and a PNG is usually a drawing, logo or screenshot, where lossy compression blurs edges and text.
SVG, GIF and anything else keep their own format too, and logos keep a plain `img`.

**Not rendered when** there is no image or its media item has no alt text, even with a caption.

**Fixtures:** the minimal fixture has the image only. The maximal fixture adds caption and credit, and has a block whose image has no alt text, which is not shown. `/fixture-image-jpeg/` has one image block on a JPEG, offered as WebP.
