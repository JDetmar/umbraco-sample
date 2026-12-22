# Service and industry pages

Services and industries are pages of their own types, usually under a [landing page](landing.md).
Both have the same fields and the same layout.

| Document type | Alias | Template | Allowed under |
|---|---|---|---|
| Service | `service` | `Service` | `landing` |
| Industry | `industry` | `Industry` | `landing` |

## Properties

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | Yes | The page's one `h1` |
| Meta description | `metaDescription` | Textarea | No | The summary is used when empty |
| Summary | `summary` | Textarea | Yes | For tiles that list this page |
| Listing image | `listingImage` | Image media picker | No | For tiles; needs alt text (`ImageModel`); requested at 800 px wide, never wider than the file, as on [landing page tiles](landing.md) |
| Blocks | `blocks` | Page blocks | No | The page body, as on a content page |
| Related services | `relatedServices` | Services picker | No | Services only, from this site |
| Related industries | `relatedIndustries` | Industries picker | No | Industries only, from this site |
| Key contacts | `keyContacts` | Contacts picker | No | Up to six [people](people.md) from this site |

The pickers start at the site root (the contacts picker at the people folder).
The code also checks every picked page: it must be published, of the picker's type, in the page's own site, and not the page itself.
Anything else is left out.

## Layout

Editors build the body with blocks, such as a page header, a link list of areas of expertise, media and text, a feature list, or a form to get in touch.

After the blocks, the page adds these sections, always in this order, and each only when it has something to show (`OfferingSections.Arrange`):

| Order | Section | Heading | From |
|---|---|---|---|
| 1 | Related services | "Related services" (`h2`), tile titles `h3` | The related services picker, in the editor's order |
| 2 | Related industries | "Related industries" (`h2`), tile titles `h3` | The related industries picker, in the editor's order |
| 3 | Key contacts | "Key contacts" (`h2`) | The key contacts picker: name linking to the bio page, job title, email and phone, in the [contact directory](contact-directory.md)'s markup |
| 4 | Related insights | "Related insights" (`h2`), card titles `h3` | The three newest articles in the site that pick this page, as [content list](content-list.md) cards |

Editors cannot reorder or hide these sections, except by leaving their source empty.
They are not listed by an in-page navigation, which lists the editor's blocks only.

## Articles

An article has optional **Services** and **Industries** pickers ([articles.md](articles.md)).
A service or industry page lists the newest three articles that pick it as related insights.
A content list block whose source is "Related to this page", placed on a service or industry page, lists the articles that pick that page; on an article, it lists the articles that share a topic, as before ([content-list.md](content-list.md)).
On a service or industry page such a list repeats the automatic related insights, so it is only worth adding to show more of them or as a list; the Retail and consumer fixture shows the overlap on purpose.

The article listing has no service or industry filter.

**Fixtures:** under `/fixture-expertise/` (`uSync/v17/Content/fixture-service-*`, `fixture-industry-*`):

| Page | State |
|---|---|
| Manufacturing | Maximal: a page header, a link list of areas of expertise and a feature list, then every section. Its pickers also hold an unpublished service, the landing page and itself, all left out. Four articles pick it, and the newest three show. |
| Risk advisory | A rich text block, a related service, two related industries, two key contacts and two related insights |
| Project delivery | Minimal: summary only, so no section renders |
| Retail and consumer | A "Related to this page" content list block, and one article that picks it |
| Data services, Public sector | Related pages and contacts only |
| Unpublished service | Never published: it answers 404 and is never shown |
