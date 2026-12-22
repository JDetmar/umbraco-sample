# Landing pages

A landing page is a section hub, such as a business line.
It has the usual blocks, then an optional grid of its child pages.

| Document type | Alias | Template | Allowed under |
|---|---|---|---|
| Landing | `landing` | `Landing` | `home` |

Its children may be [services and industries](service-and-industry.md) or content pages.

## Properties

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | Yes | The page's one `h1` |
| Meta description | `metaDescription` | Textarea | No | The summary is used when empty |
| Summary | `summary` | Textarea | No | For tiles that list this page |
| Listing image | `listingImage` | Image media picker | No | For tiles; needs alt text (`ImageModel`); requested at 800 px wide, never wider than the file |
| Blocks | `blocks` | Page blocks | No | The page body, as on a content page |
| Show child pages | `showChildren` | True/false | No | Off by default |
| Child pages heading | `childrenHeading` | Textstring | No | Shown above the grid when set |

## Child pages grid

When **Show child pages** is on, a grid follows the editor's blocks.
It holds one tile for each published child page, in the editor's order in the content tree; a child without a template is not a page and is left out.
With nothing to show, the grid is not rendered.

A tile is the page tile (`PageCard`), shared with the related pages on [service and industry pages](service-and-industry.md):
the child's title as the tile's only link, then its summary and listing image when it has them.
A child without a summary, such as a content page, shows its title only.
The tile's image is requested at 800 px and offers the browser a `srcset` at 400 px, if that is strictly below the smaller of 800 px and the file's own width, then at that smaller width, with `sizes` of `(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw`, one tile in a grid of 18rem columns (`offerings.css`); a file 400 px wide or narrower offers none, and its `src` asks for its own width.
No width above the file's own is ever offered or requested, and `width` and `height` give the size served.
The image is drawn above the title but comes after it in the source, so the title moves down when the image arrives: a known limit, unseen by the layout stability test while no seeded tile is in the first window (components [README](README.md), "Nothing on screen moves while the page arrives").

The grid's heading is an `h2` and the tile titles `h3`; without a heading, the tile titles are `h2`, so the outline never skips a level.

## Navigation

A landing page can be a top-level navigation item: pick it as the item's link in the site settings ([site-chrome.md](site-chrome.md)).
Nothing else in the chrome changes.

**Fixtures:** `/fixture-expertise/` (`uSync/v17/Content/fixture-expertise.config`) with a page header, a rich text block and a grid headed "Services and industries": three services, three industries and a content page without a summary ("Our approach"). An unpublished service under it is never listed.
In the sample site, the business lines Enterprise advisory and Workforce solutions are landing pages that are the overview links of their navigation panels, and Careers is a landing page linked directly as a top-level item ([sample-site.md](../sample-site.md)).
