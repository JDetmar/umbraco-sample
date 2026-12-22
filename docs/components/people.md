# People

People are bio pages kept in one folder per site, shown on [leadership pages](leadership.md) and as article authors.

| Document type | Alias | Template | Allowed under |
|---|---|---|---|
| People | `peopleFolder` | None: it answers 404 | `home`, once per site root (`OnePerSiteRoot`) |
| Person | `person` | `Person` (a bio page) | `peopleFolder` |

## Person

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Name | `title` | Textstring | Yes | The page's one `h1` |
| Meta description | `metaDescription` | Textarea | No | The short bio is used when empty |
| Job title | `jobTitle` | Textstring | Yes | |
| Photo | `photo` | Image media picker | No | Needs alt text (`ImageModel`); requested at 480 pixels, never wider than the file |
| Short bio | `shortBio` | Textarea | Yes | Plain text, for profile cards |
| Full bio | `fullBio` | Rich text (components) | No | Headings `h2` and `h3`, under the page's `h1`; the short bio shows when empty |
| Email | `email` | Textstring | No | A `mailto:` link only for a plain address, as in contact cards |
| Phone | `phone` | Textstring | No | A `tel:` link, by [the contact panel's phone rule](contact-panel.md#email-and-phone) |
| Offices | `offices` | Offices picker | No | Links to the [offices](office-finder.md) they work from, only offices in the same site |

A bio page composes the content governance properties and is indexed.
A person missing a job title or short bio is left out of every list and logged by key (`PeopleCatalog`).
Their own page still renders what it has, for the editor to see, with `noindex` and no `Person` node.
Only the bio page resolves a person's offices, once per request for the page and its structured data; leadership cards and article bylines never show offices, so they skip them.

The photo offers the browser a `srcset` at 400 px, if that is strictly below the smaller of 480 px and the file's own width, then at that smaller width, with `sizes` of `12rem` on the bio page (`.c-person__photo`) and `(min-width: 76rem) 18rem, (min-width: 34rem) 50vw, 100vw` on a [leadership](leadership.md) card.
A file 400 px wide or narrower, such as every seeded 240 px portrait, offers none: its `src` asks for its own width.
No width above the file's own is ever offered or requested, and `width` and `height` give the size served.

The page adds a `Person` node to the JSON-LD, built only from what it shows: name, job title, the site's title as `worksFor`, the page address, and the photo, email and phone when they are shown.

## Breadcrumbs

The people folder has no template, so it is not a page.
The breadcrumbs and the `BreadcrumbList` leave out every ancestor without a template (`SiteChrome.Trail`), so a bio page's trail is the site, then the person.

## Article authors

An article has an optional **Author** person picker.
When a person is picked, the byline links to their bio page and the article's JSON-LD author is a `Person` with their `url`; otherwise the plain author line is used, as before ([articles.md](articles.md)).

**Seed content:** the people folder and its twelve synthetic people are sample content ([sample-site.md](../sample-site.md), `uSync/v17/Content/sample-person-*`), so they ship; ten have abstract portraits and two have none, some have full bios, email, phone and offices. One fixture article has a picked author.
