# Page header

A banner for interior pages around the page title: an optional label above the title, an optional introduction and an optional link.
It has two layouts: the panel, an opaque band, and the title on an image, under a darkening overlay.
On an image it can also play a short, silent background video.
Element type `pageHeaderBlock`, view `Views/Partials/Components/PageHeader.cshtml`, model `PageHeaderModel`.

This page is the specification for the page header (components [README](README.md), "Adding a component"; `CLAUDE.md`, "Spec-driven features").

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Eyebrow | `eyebrow` | Textstring | No | A short label above the title, such as the section the page belongs to |
| Intro | `intro` | Textarea | No | One or two sentences under the title |
| Link | `link` | Single link | No | Unsafe URLs are dropped |
| Layout | `layout` | Dropdown (`Page header layout`: Panel, Title on image, start, Title on image, centred) | No | Empty or unknown is Panel |
| Image | `image` | Image Media Picker (single) | No | Used only by the two title-on-image layouts; rendered only if the media item has alt text; requested at 1600 px wide, with those of 400, 800 and 1200 px strictly below the smaller of the request and the file's width, never wider than the file |
| Background video | `backgroundVideo` | Video Media Picker (single, Video items only) | No | Used only with a title-on-image layout and a usable image; an MP4 within the upload limits ([Background video](#background-video)) |
| Hide the title | `hideTitle` | True/false | No | Only with a title-on-image layout and a usable image: the title stays the page's `h1` for screen readers, but is not shown |

## How it sits around the page title

The page title is the page's only `h1`, and `Page.cshtml` renders it.
When the first block is a page header, `PageComponents.BodyFor` takes it out of the list (`PageBody.Arrange`), and `Page.cshtml` renders the banner with the `h1` inside it, in place of the bare `h1`.
The title reaches the view in a typed `PageHeaderView`, and the eyebrow and the `h1` are grouped in an `hgroup`, so the label is read with the title and is not a heading of its own.
Without a page header, the bare `h1` renders as before.

A page header that is not the editor's first block is left out, and a warning names the page key and how many were skipped.
The position is the editor's, not the rendered one: a page header second in the list stays out even when the first block does not render.
Block List cannot pin a block to the first position, so this is the rule that keeps one title, at the top.

**Not rendered when** the block is not first.
Every field is optional: a page header with only the title is valid in either layout.

## Layouts

The editor chooses the layout on the block, page by page.
The mapper reads the stored value into the `PageHeaderLayout` enum at the boundary: `Panel`, `ImageStart` or `ImageCentred`.
An empty value, or one the list does not hold, is `Panel`.

| Value | Result | Classes |
|---|---|---|
| Panel (the default) | The inverse band: `color.on-inverse` text on `color.inverse`, the eyebrow in `color.inverse-accent`, the intro in `color.on-inverse-muted` | `c-page-header` |
| Title on image, start | The image fills the banner; the text sits on it under the overlay, aligned to the start | `c-page-header c-page-header--on-image` |
| Title on image, centred | The same, with the text centred | `c-page-header c-page-header--on-image c-page-header--centred` |

Alignment is part of the layout value, not a separate field, because it only means something on the image.
Whether a photograph suits text on it is a judgement about that photograph, and the editor makes it.
The editor's choice cannot weaken contrast, because the overlay's strength comes from the theme's tested tokens, not from the editor.

The panel's markup is the same as before the layouts existed: no image and no wrapper.
On the image, the text sits in a `c-page-header__body` after the `<img>`, and the inverse band's rules in `frontend/src/patterns.css` do not apply.

## The image

The image is an `<img class="c-page-header__image">` with the media item's alt text, never a CSS background: a per-page background would need a `style` attribute (ADR 0008), and a background image cannot carry alt text.
The alt text describes the photograph and does not repeat the title.
It follows the hero's rule: an image without alt text is left out.

- It is requested at 1600 px and has a `srcset` of each of 400, 800 and 1200 px that is strictly below the smaller of 1600 px and the file's own width, then that smaller width (none when only that width remains, as for a file 400 px wide or narrower), and a `sizes` that matches the banner's width: the page column, at most `measure.page` less the column's padding.
  No width above the file's own is ever offered or requested: a 1200 px file offers 400, 800 and 1200, and its `src` asks for 1200.
  Its `width` and `height` give the size served.
- It is not lazy-loaded, as in the hero, because it is usually the largest paint; Lighthouse's LCP warning on the fixture pages is the check.
- It fills the banner's whole box with `object-fit: cover`, behind the overlay and the text, with the band's corner radius.

## The overlay

The overlay is the banner's `::before`, drawn between the image and the text with `pointer-events: none`.
Its colour and strength are theme tokens:

| Token | Type | Use | The four themes |
|---|---|---|---|
| `color.on-image` | Colour, opaque `#rrggbb` | Every piece of text on the image (eyebrow, title, intro and link) and the focus ring | `#ffffff` |
| `color.scrim` | Colour, opaque `#rrggbb` | The overlay colour, and the image's background, which the banner shows until the image arrives | `#000000` |
| `scrim.title` | Number, 0 to 1 | The overlay's opacity when the title is the only text on the image | `0.42` |
| `scrim.text` | Number, 0 to 1 | The overlay's opacity when the eyebrow, the intro or the link is also on the image | `0.54` |

The stronger `scrim.text` is the default, and a `:has()` rule lowers it to `scrim.title` when the banner holds no eyebrow, intro or link.
A browser without `:has()` keeps the stronger overlay.
With a hidden title and no other text, no text is on the image, so no overlay is drawn.
A background video lies under the same overlay, so everything here holds for its frames too.

A theme may set a stronger overlay, or a tinted one, but not a weaker one: `frontend/test/tokens.test.mjs` tests the text over every photograph from black to white (`docs/themes.md`, "Text on an image").
At the four themes' values, white text over a white photograph is 4.59:1 under `scrim.text` and 3.04:1 under `scrim.title`.

The theme's inverse colours are not used on the image.
On the 54% overlay over a white photograph, `color.focus-inverse` and `color.inverse-accent` reach only 2.0:1 to 3.3:1 in the four themes, and `color.on-inverse-muted` would need a black overlay of 63% to 67%, or one in the theme's `color.inverse` of 75% to 79%.
So the eyebrow, the intro, the link and the focus ring all use `color.on-image`, and the link keeps its underline.
The title is large text (the theme's `font.size.h1`, 38 to 60 px in the four themes), so 3:1 is its minimum; everything else needs 4.5:1.

## Background video

A visitor sees the header image first; once the page has loaded, the video plays over it three times without sound, and the image returns.
The video is decoration ([ADR 0039](../adr/ADR-0039-editor-uploaded-video-checked-at-upload.md)): it is hidden from screen readers, and the image keeps its alt text.

The view renders, in this order, the image, the video, the text and the control:

| Element | Markup |
|---|---|
| Banner | Gains the class `c-page-header--video`, which reserves room for the control under the text |
| Video | `<video class="c-page-header__video" data-page-header-video>` with `src`, `muted`, `playsinline`, `preload="none"`, `aria-hidden="true"` and `hidden`; never `autoplay`, `loop`, `controls` or `poster` |
| Control | `<button type="button" class="c-page-header__control" hidden>`, named by hidden text beside an `aria-hidden` icon |

`frontend/src/page-header-video.js`, part of the site module, does the rest; without script the visitor has the image, no control and no video request.

| Situation | Video | Control |
|---|---|---|
| Before the page's load event | Not requested | Hidden |
| After it | Requested, played, and shown once it has a frame | "Pause background video" |
| The visitor asks for reduced motion, or for less data (`navigator.connection.saveData`) | Not requested | "Play background video" |
| The browser refuses to play it | Not shown | "Play background video" |
| The visitor pauses | Stays on its frame | "Play background video", which goes on from there |
| The third play ends | Hidden; the image shows | "Play background video", which starts three more |
| Reduced motion is turned on while it plays | Paused | "Play background video" |
| The file cannot be fetched or decoded | Hidden; the image shows | Hidden |

The control's name is the only thing that changes; there is no `aria-pressed`, which would contradict it.
Nothing about the visitor's choice is stored, so the next page starts afresh.

The control is a solid pill in the inverse pair (`color.on-inverse` on `color.inverse`), with a ring in the text colour and its focus ring drawn inside it in `color.focus-inverse`, because the frame behind it can be any colour.
It sits in the banner's bottom corner, `size.target` wide and high, and the text keeps that row free at every width and zoom.
In print the video and the control are left out.

The upload check holds a video to MP4 with H.264, 4 MB, 20 seconds and 1920 × 1080 pixels, with no sound and no location metadata (`VideoLimits`; what an editor sees is in the [editor's guide](../editors.md#background-video)).
When the page renders, the mapper checks the type and the size that the media item records, so a file from before the limits does not play.
Rendering never opens the file (ADR 0039), so one that is gone from storage while its media item still names it logs no warning: the visitor's browser cannot fetch it, and the header is as if it had no video.

## The hidden title

With `hideTitle` on, the `h1` keeps the page title and gets the `visually-hidden` class in place of `c-page-header__title`.
The page still has exactly one `h1`, and screen readers and the heading outline still get it.

Use it only when the photograph, or the content just below it, makes the page's subject plain to sighted readers.

It applies only to a title-on-image layout with a usable image.
Anywhere else it would leave an empty or text-less band, so the title shows and a warning is logged.

## Fallbacks and warnings

Each fallback renders something sensible and logs a warning that names the block key, the page key and the property alias, never content (ES-025, ES-034).
The mapper records what it set aside on the model (`PageHeaderModel.SetAside`), and `PageComponents` logs it with the page key.

| Editor's choice | Renders | Warning names |
|---|---|---|
| A title-on-image layout without an image, or with one that has no alt text | The panel | `layout` (and, for missing alt text, the image warning every component logs) |
| The panel with an image | The panel, without the image | `image` |
| `hideTitle` with the panel, or without a usable image | The visible title | `hideTitle` |
| A background video with the panel, or without a usable image | The panel, without the video | `backgroundVideo` (and `layout`, for the missing image) |
| A background video that was deleted or is in the recycle bin, has no file, is not an MP4 or is over 4 MB | The title on the image, without the video or its control | `backgroundVideo` |

## Constraints

- **Nothing moves while the page arrives.** The banner's height comes from a `min-height` in the stylesheet and from the text, never from the image, which is placed out of the flow and fills the banner.
  The text hangs from the top at a fixed inset.
  No vertical centring is offered, because centred or bottom-anchored text rises as its later lines arrive.
  Centred alignment is `text-align: center` in a block of fixed `max-width` with `margin-inline: auto`, never a box sized to its content.
  The page header is not a known mover in `e2e/tests/layout-stability.spec.mjs`.
- **Reflow at 320 px.** The page does not scroll sideways, and every text box of the banner lies inside the image's box; headings break long words (`base.css`).
- **Phones.** The title stays on the image; nothing stacks below it.
  The image and the overlay fill the banner's whole box, which grows with the text, so text that wraps past the `min-height` is still on the overlay, never on the page background.
- **Forced colours.** No `forced-color-adjust: none`, so the browser keeps its backplate behind the text.
- **No inline style.** No `style` attribute, no `<style>` and no inline script (ADR 0008); the layout and the alignment are modifier classes.
- **Background video.** The overlay covers the video as well as the image, so text over a playing video keeps the tested contrast.
  The video fills the image's box, so showing or hiding it moves nothing.
  The control keeps its own solid pill, sits clear of the text, and comes after it in reading and focus order.

## Fixtures

Only one page header renders per page, so each layout, and each video, has its own fixture page (`tests/Shared/PageComponents.cs`).

| Page | Page header |
|---|---|
| `/fixture-minimal/` | The panel, title only (no intro) |
| `/fixture-maximal/` | The panel with the eyebrow, the intro and a new-tab link, and a second page header further down that is not shown |
| `/fixture-page-header-on-image/` | Title on image, centred, with the eyebrow, the longest intro, a new-tab link and an all-white photograph |
| `/fixture-page-header-title-only/` | Title on image, start, title only, on the all-white photograph |
| `/fixture-page-header-hidden-title/` | Title on image, start, hidden title and no other text, on a patterned photograph |
| `/fixture-page-header-video/` | Title on image, centred, with the eyebrow, a short intro, a new-tab link, a patterned photograph and a two-tone video |
| `/fixture-page-header-video-white/` | Title on image, centred, with the eyebrow, the longest intro, a new-tab link, the all-white photograph and an all-white video |
| `/fixture-page-header-video-title-only/` | Title on image, start, title only, with the all-white photograph and video |

The all-white photograph, or video, is the worst case for light text: every real one composites darker under the overlay.
The photographs are drawn by `scripts/seed-images.mjs` and the videos by `scripts/seed-video.mjs` ([seed-media.md](../seed-media.md)), so the pixels the end-to-end tests read are deterministic.
On dev, where there are no fixtures, the sample site's `/sustainability/` has a background video.

## Tests

- **Tokens** (`frontend/test/tokens.test.mjs`): `color.on-image` against `color.scrim` at `scrim.text` (4.5:1) and at `scrim.title` (3:1), over every photograph from black to white, in every theme; and the calculation itself, including a 0.53 overlay that fails at 4.42:1.
  The video's control, too: its icon on its pill, its ring or pill against any frame, and its focus ring.
- **Script** (`frontend/test/page-header-video.test.mjs`): each row of the table under "Background video", on a stand-in for the page.
- **Contract** (`ContentComponentContractTests`): every layout value, empty and unknown included; an empty intro; an image without alt text in each layout; `hideTitle` in each layout, with and without an image; a video in each layout, with and without an image, and one that is missing, not an MP4 or over the size limit; what each case sets aside; and that the video field's help text states the limits.
- **Integration** (`ContentComponentFixtureTests`): the fixtures' markup (modifier classes, one `h1`, the hidden title's class, no empty intro paragraph, the image's, the video's and the control's attributes); `PageHeaderFallbackTests` makes each fallback in the back office and reads its warning.
- **End-to-end** (`e2e/tests/page-header.spec.mjs`): on the rendered pages in every theme, the overlay's colour against the title's (4.5:1 with text, 3:1 title only), the title's size, the banner covering its text at 320 px and on a phone, and the link's focus ring.
  `e2e/tests/page-header-video.spec.mjs` does the same over a playing white video, and checks the table under "Background video" in a browser: the image stays the largest paint, no request comes before the load event, nothing moves, and the control works by pointer and keyboard, is clear of the text from 320 px up and passes axe while the video plays and while it is paused.
  axe cannot judge text over an image (it reports such nodes as incomplete), so this pixel check is the gate.
  The new pages are also scanned by axe, replayed by the layout-stability test, checked for reflow (the centred fixture), audited by Lighthouse and compared with visual baselines in every theme, with the banner image unmasked.
  The video fixture has two baselines per theme, as a visitor with reduced motion sees it and paused on the first frame, and a Lighthouse budget of 4 MB for the video on top of every page's own.
