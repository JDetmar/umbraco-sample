# Leadership

A page of people in groups, such as an executive team and a board.
Document type `leadership`, template `Leadership` (`Views/Leadership.cshtml`), model `LeadershipModel` built by `PeopleCatalog.Leadership`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | Yes | The page's one `h1` |
| Meta description | `metaDescription` | Textarea | No | |
| Intro | `intro` | Textarea | No | |
| Groups | `groups` | Block List of `peopleGroup`, 1 to 6 (`People groups`) | Yes | |

Each group (`peopleGroup`) has a label (`label`, required) and people (`people`, People picker, in the order shown).
A group without a label or anyone complete to show is left out, and so is a person from another site.

## Layout

- **Two or more groups** render as the [tabs](tabs.md) pattern, with the same markup and no-script behaviour as the Tabs block, so the site module enhances it the same way: without script, links to headed panels with the first one shown; with script, tabs with arrow keys, Home, End and the panel in the address. The tab list is named by the page title.
- **One group** renders as a plain section with the group label as its `h2`.

Each profile shows the photo, the name as an `h3` link to the bio page (the card's only link), the job title and the short bio.
The photo is one card in a grid of 14rem columns (`people-offices.css`), so its `sizes` is `(min-width: 76rem) 18rem, (min-width: 34rem) 50vw, 100vw`, with the widths the [person](people.md) photo offers: 400 px if that is strictly below the smaller of 480 px and the file's own width, then that smaller width, never wider than the file.

A person without a photo keeps an empty square as wide as the card, but only in a group where someone has a photo; the names in a row line up when the photos are square, and a photo of another shape is taller or shorter than the square.
When nobody in the group has a photo, no card draws the square.
The view marks a group that has a photo (`c-leadership__people--photos`), so the square is there from the first paint, wherever the first photo is in the group.

**Fixtures:** `/fixture-leadership/` with an executive team and a board of six each; `/fixture-leadership-single/` with one group of three, the first without a photo (one square, there before any photo arrives); `/fixture-leadership-without-photos/` with a group of two people who have no photo (no squares) and a board of three where only the second has none (one square).
