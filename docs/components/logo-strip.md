# Logo strip

Three to twelve logos under a heading.
Element type `logoStripBlock` (logos: `logoItem`), view `Views/Partials/Components/LogoStrip.cshtml`, model `LogoStripModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Hide heading | `hideHeading` | True/false | No | Keeps the heading for screen readers (`visually-hidden`) but hides it on screen |
| Logos | `logos` | Block List of `logoItem`, 3 to 12 (`Logo list`) | Yes | The back office enforces the range |

Each logo has an image (`image`, required, from the media library) and an optional link (`link`).
The image's alt text, usually the organisation's name, comes from the media item through `ImageModel`; it is also the link's name when the logo links.
A link that opens a new tab says so in visually hidden text.
Logos come from this site's own media library, so no third-party host is involved, and are requested at 320 pixels wide (`LogoModel.ImageWidth`), twice their largest display width, rather than the 1600 pixels other content images use.

**Not rendered when** the heading is empty or no logo has alt text. A logo without alt text is skipped.

**Fixtures:** synthetic logo media items (`uSync/v17/Media/fixture-logo-*`). The minimal fixture has three logos without links and a visible heading. The maximal fixture hides the heading and has a logo that links in a new tab, one that links on the site, one without a link, and one without alt text, which is not shown.
