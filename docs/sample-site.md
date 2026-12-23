# Sample site

The sample site is "Example Advisory Group", a fictional advisory firm.
It gives every component and page type real-looking pages, so the site can be judged as a whole on dev, where fixtures are not imported.

## It is synthetic (ES-027)

Every name, sentence, number, address and image is invented for this repository, which is public.

- People are "Example" and "Sample" names; towns are "Example City", "Example Harbour" and the like, in the fictional country "Exampleland", with postal codes starting `ZZ`, which no real postcode area uses.
- Email addresses end in `example.com` or `example.org`; phone numbers are in the `555-01xx` range reserved for fiction.
- Links out go to `example.com` or `example.org` hosts, apart from the footer's link to this repository.
- Images are abstract compositions in the spruce theme's colours ([seed-media.md](seed-media.md)); portraits are geometric tiles with no faces, and awards are badges with no lettering or real marks.
- No copy comes from any real site.

`scripts/test/sample-content.test.mjs` checks the contact details and link hosts in every generated file.

## What is seeded

About 100 published pages, all ordinary content (no `fixture-` files), so they ship in the image and import on dev and locally.

| Section | Pages | Page types |
|---|---|---|
| Home | Hero, a featured row of three cards, the latest three articles as cards, four more as a list with "see all", a media and text feature, four key figures, an awards logo strip | `home` |
| Enterprise advisory | A hub and six industries and six services; each industry has a page header, a link list of areas of expertise, media and text, a stacked feature list, then related services, key contacts and three related insights | `landing`, `industry`, `service` |
| Workforce solutions | A hub with an offerings card grid, a call to action, a short "get in touch" form and a related news list, and six services | `landing`, `service` |
| Sustainability | One page, linked from the header; its page header plays the sample site's one [background video](components/page-header.md#background-video) | `contentPage` |
| About | Our story, Our approach, Culture, Community; Leadership (two groups as tabs, twelve people); News and resources (a featured row and a grid of eight items across the article types); News and insights (the listing of all twenty articles); Offices (a finder with twenty-five offices in four regions); Media centre (press contacts, key figures, link lists, news by type, downloads); the existing Contact page | `contentPage`, `leadership`, `articleListing`, `officeFinder`, `office`, `person` |
| Articles | Twenty, some also tagged with the four topics the fixtures use so no topic filter is empty on dev, across Insight, News release, Webinar, Podcast, Video, Case study and Newsletter, with bylines to the leadership, callouts, disclaimers, share links and related articles; dated before the fixtures, so fixture lists are unchanged | `article` |
| Careers | A hub and three pages; job search is a plain link to `careers.example.org` | `landing`, `contentPage` |
| Legal | Privacy notice, Terms of use, Accessibility statement, Cookies | `contentPage` |

The site settings' navigation and footer link only these pages, never a fixture, so nothing in them answers 404 on dev; `scripts/test/sample-content.test.mjs` checks that every page and media item the sample content names is sample content.

Locally and in CI the fixtures are imported too, and their articles are newer, so the home page's "Latest news" and the media centre's lists by type show fixture articles there; on dev they show the sample articles. The home and media centre visual baselines are taken locally, with the fixtures.
"About" is a navigation panel with no page of its own; its pages sit directly under the home page.
Four business topics (Strategy, Risk, Technology, Workforce) join the taxonomy.

The people folder, its twelve people, and the taxonomy with its first four topics and four regions were fixtures before; they are now sample content with the same keys, so the fixtures that name them still work.
They had to move: a site root holds one people folder and one taxonomy (`OnePerSiteRoot`).

The `/contact/` page and its form are unchanged.

### Owners, cycles and review dates (ADR 0018)

The seeded governance values are chosen so the Content governance check has something to report, and so its findings do not depend on the day the stack runs.
The owner is the unattended administrator (user -1), the only user a fresh install has.
The home page and the People folder name that owner, and every other page inherits it.
Careers names user 999, an account that does not exist, so Careers and its three pages count as having no owner.
The People folder sets a 24-month cycle and Enterprise advisory a 6-month one; every other page uses the default of 12 months.
The first two articles were last reviewed on 2025-01-15, so they are overdue on any day; half the people were reviewed on 2026-11-20, so under People's cycle they stay current until late 2028.
Every other page has never been reviewed, so its first due date falls somewhere in its first cycle, counted from the later of its creation and the stack's start date.
On the multi-site host each site's home page names the administrator, each About page was last reviewed on 2025-01-15, and each News listing sets a 24-month cycle.
`scripts/sample-content.mjs` (`GOVERNANCE`) and `scripts/multisite-content.mjs` hold these values.

## How it is generated

`scripts/sample-content.mjs` (Node built-ins only) writes the uSync files: `uSync/v17/Content/sample-*.config`, `uSync/v17/Media/sample-*.config`, and the home page's and site settings' properties.
Keys are derived from each node's place (a SHA-1 shaped as a UUID), except the people's, which keep their old keys.
The taxonomy, its first four topics and the regions are kept by hand (`OWNED_BY_HAND`).

```sh
node scripts/sample-content.mjs
node scripts/seed-images.mjs
```

`scripts/test/sample-content.test.mjs` checks that the committed files are exactly what the generator writes, that no sample file is left over, and that keys are unique.
The generator refuses a property its document or element type does not have, compositions included, which uSync would otherwise drop with only a warning.
Edit the data in the script, run it, and commit both.

## Where it runs

The content imports wherever uSync imports content: locally, in CI and on dev (`ImportAtStartup` is `All` there).
Production imports settings only.
The seed images and downloads are written into the media store by the media seeder in the same places ([seed-media.md](seed-media.md)).

Startup, measured locally with `make run` from a built tree: 67 seconds to the first 200 from the home page before this content and 66 seconds after; uSync's first-boot import grew from 185 items in 15 seconds to 300 items in 30 seconds.

## Tests

- `e2e/tests/sample-site.spec.mjs`: home to an industry page, the listing to an article, the office finder by region then town, leadership tabs to a bio, a header search, and the careers link out.
- axe runs on one page of each sample page type, and each has one visual baseline (`e2e/tests/pages.mjs`).
- Lighthouse runs on the home page and the sample listing.
- `SampleSiteTests` (integration): every header and footer link answers 200, each section has its heading, and the media centre's downloads are real files.
- The sitemap lists the sample pages, people and offices, and no fixture (`SiteFilesTests`).
