# Hero

A page-opening banner. Element type `heroBlock`, view `Views/Partials/Components/Hero.cshtml`, model `HeroModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Introduction | `intro` | Textarea | No | One or two sentences |
| Image | `image` | Image Media Picker (single) | No | Rendered only if the media item has alt text; requested at 1600 px wide, never wider than the file |
| Link | `link` | Single link | No | Unsafe URLs are dropped |

**Not rendered when** the heading is empty.

**Fixtures:** the minimal fixture has the heading only. The maximal fixture adds a long heading, an introduction, an image with alt text and a new-tab link, followed by a second hero whose image has no alt text and so renders without it.

The image is not lazy-loaded, because a hero is usually above the fold.
It offers the browser a `srcset` of each of 400, 800 and 1200 px that is strictly below the smaller of the 1600 px request and the file's own width, then that smaller width (none when only that width remains, as for a file 400 px wide or narrower), with `sizes` of `(min-width: 76rem) 37rem, (min-width: 48rem) 50vw, 100vw`: half the column from 48rem (`hero.css`), the whole width below it.
No width above the file's own is ever offered or requested, and `width` and `height` give the size served.

The text is centred on the image, so while the page arrives it rises as its later lines come in, and until the image arrives it takes the whole row: a known limit (components [README](README.md), "Nothing on screen moves while the page arrives").
