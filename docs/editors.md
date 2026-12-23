# Editor's guide

This guide is for people who write and publish pages in the Umbraco back office.
You do not need Git, a local copy of the site or any of the commands in the rest of the documentation.
It is part of the [contributor guide](../CONTRIBUTING.md).

What you write in a deployed back office stays in that site's database.
It never goes back into this repository, and the repository's synthetic sample content never reaches production.
The dev environment is the exception to keeping your edits: it reloads the sample pages at every deploy, so changes you make to them there are lost, while pages you create there stay.

## How a page is built

Every page has a **Title**, which is the page's main heading and the title shown in the browser tab and search results.
Content pages, the home page, landing pages, articles, services and industries also have **Blocks**: you add components, fill them in and put them in order.
Other page types, such as a person or an office, have fixed fields instead.

You choose the components and their order, and each component decides its own layout.
There is no grid to arrange, so a page looks right in every theme and on every screen size without extra work.

The [component list](components/README.md) names every component and most page types, with a page for each.
Those pages are written for developers, but their tables of fields say what each field does and which fields are required.

Some parts of the site are not on any page:

- **The header, navigation, footer and site-wide notice** are filled in once per site, on the **Site settings** item under the site's home page ([site chrome](components/site-chrome.md)).
  The main navigation takes at most eight items.
- **A notice** can have an expiry time, after which it disappears without anyone having to remove it.

The help text under each field in the back office explains the field.
Not every field has help text yet; where it is missing, the component's page in [docs/components](components/) has the details.

## What the site does when something is missing

The site never shows a broken component.
It leaves out what it cannot show safely, so a missing value usually means something quietly does not appear.

| If you | Then |
|---|---|
| Leave a required field empty | The back office will not publish the page. Content saved before a field became required leaves its component off the page |
| Use an image whose media item has no **alt text** | The image is not shown. Add alt text on the media item in the Media section |
| Pick a **Background video** on a page header without a title-on-image layout, or without an image that has alt text | The video does not play. The page header shows as it would without it |
| Add a link that is not a web address, email address, phone number, or page or file on this site | The link is left out |
| Enter a phone number with anything other than the number and one extension, such as a label, "call me" or two numbers | The phone is left out, and the back office warns you when you publish; the page still publishes. A number may end in one extension, such as `202 555 0132 ext. 2`, which is kept and dialled; [the contact panel's rule](components/contact-panel.md#email-and-phone) lists what is accepted |
| Tick "open in a new tab" on a link | Screen readers are told that it opens a new tab |
| Type HTML into a text field | It is shown as text, not as formatting |

Alt text describes what the image shows for people who cannot see it.
An image that is only decoration belongs in the design, not in content; ask a developer.

## Background video

A **Page header** with its title on an image can play a short video behind the title.
The image shows first, the video plays three times without sound, and the image returns.
Visitors can pause it, and some never see it move: those who ask their device for less motion or less data, and those whose browser will not play it.
So pick the image as if there were no video, and a video that matches it.

- **It is decoration.** Screen readers skip it, so it must not hold words or information that is nowhere else on the page.
- **No flashing.** Nothing may flash more than three times in a second, because that can cause seizures. The site cannot check this; you must.
- **Make the end meet the beginning.** It plays three times in a row, and a jump shows.

Upload the video in the Media section.
The site reads the file and refuses it, saying why, unless all of these hold:

| Limit | If your file breaks it |
|---|---|
| MP4 with H.264 video and nothing else | Export it again as "MP4, H.264". A MOV or WebM file is refused even if renamed |
| At most 4 MB | Lower the bitrate or the size in pixels |
| At most 20 seconds | Trim it. An exact 20 seconds at 29.97 frames a second is 600 frames and lasts 20.02 seconds, which is too long; leave out the last few frames |
| At most 1920 × 1080 pixels | Export it smaller. A video filmed upright counts as it plays, so 1080 wide and 1920 tall is too tall |
| No sound track | Remove the track; turning the volume down leaves it in the file |
| No location | Phones record where a clip was filmed, and the site would publish that. Export a clean copy from a video editor with location turned off |

A video on a page is public, with everything the file holds, such as the names of the device and the software that made it.
Exporting a clean copy removes most of that.

## Headings

The page title is the page's only top-level heading.
Component headings are the next level down, and rich text offers only the two levels below the page title, so the page's outline stays in order for screen readers and search engines.

- Use a heading for a new section, not to make text bigger or bold.
- Do not skip a level: a section's subheadings come directly below its heading.
- Rich text inside a component that has its own heading, such as **Media and text** or **Callout**, offers only the lower heading level.

On a page with an **In-page navigation**, each heading it links to has its own address, made from the heading's text.
Renaming that heading can change its address.
If no heading on the page has the old address any more, a link to it opens the page at the top.

## Rich text

The rich-text editor has no image, source-code, style or class tools.
To place an image, use the **Image** or **Media and text** component; to highlight something, use a **Callout** or **Quote**.

## Page ownership and review dates

Every page has an owner and is checked on a cycle (ADR 0018).
You set them once for a section, and every page in it uses them.
They are in the **Governance** group of every page.

- **Content owner** is the person answerable for the page being correct.
  Leave it empty and the page uses the owner of the section it sits in, or of the home page.
  A page that names its own owner passes it down to the pages beneath it.
- **Review cycle** is how often the owner checks the page: 3, 6, 12 or 24 months.
  Leave it empty and the page uses the cycle of its section, or 12 months.
- **Last reviewed** is the date the page was last checked.
  When you have reviewed a page, set it to today and publish the page.
  The page is then due again one cycle later.

A page that has never been reviewed is given a first due date within its first cycle, so that a whole site does not fall due on one day.

Person pages take their owner and cycle from the **People** folder, which has the same two fields.
Other items that are not pages, such as **Site settings** and the taxonomy, have none of the fields and pass their section's values through.

When you publish a page that has no owner, the back office warns you, and the page still publishes.
A page whose owner's account is disabled or deleted counts as having no owner; it does not take the owner of the section above.
Publishing a section with all its pages, or publishing on a schedule, gives no warning; those pages are still counted in the summary.
Nor does a page that comes back only because the section above it was published again.
The warning about a phone number that is left out works the same way: it is not given when a section is published with all its pages.
Saving a draft never warns.

The field **Review date (no longer used)** is the old review date.
Nothing reads it any more, and it will be removed.
Use **Last reviewed** instead.

Administrators see a summary for each site in the back office under **Settings**, **Health Check**, **Content**: how many pages have no owner, are overdue, or are due within 30 days, and the ten sections and the ten owners with the most pages to look at.
That summary is in the Settings section, so if you cannot open it, ask an administrator.
It ends with a link to the list below.

### The list of pages to review

Any editor can download the list of published pages, with each page's owner and due date, from `/umbraco/governance/pages.csv` on the address you use for the back office, such as `https://www.example.org/umbraco/governance/pages.csv`.
Open that address in the browser in which you are signed in to the back office.
The browser saves a file named `governance-pages-` and the date, which opens in any spreadsheet program.
You see only the sites you can edit.

The address works for as long as you are signed in to the back office, even when you have left it alone.
It stops working when you sign out, or when the back office times out after you have done nothing in it for between fifteen and twenty minutes, unless a developer has changed the time-out; then the address answers that you are not signed in.
Sign in to the back office again and open the address again.
If you have signed out of the back office in another browser or on another computer, the address can also answer that you are not signed in here.
Click anything in the back office here, signing in again if it asks you to, and open the address again.
Somebody who is not signed in gets no data at all.

The list has one row per published page, in the order of the content tree, and these columns:

| Column | What it holds |
|---|---|
| Site | The site's home page |
| Page | The page's name |
| Address | The page's full address, with the site's hostname |
| Section | The page directly under the home page that this page sits in; for the home page, the home page |
| Owner | The page's owner, by name; empty when the page has no owner |
| Owner set on | The page or section whose **Content owner** field gave the owner, shown even when that owner's account is disabled |
| Review cycle (months) | 3, 6, 12 or 24 |
| Cycle set on | The page or section whose **Review cycle** field gave the cycle, or `(default)` for the 12 months used when none does |
| Last reviewed | The date in **Last reviewed**, or empty |
| Due | The date the next review is due; empty on every page until a developer sets the date reviews start from |
| Findings | `no owner`, `overdue` or `due soon` (within 30 days), separated by semicolons, or empty |

To see your own pages, filter the **Owner** column to your name.
To see one section, filter the **Section** column.
To see what needs doing first, sort by **Due**, or filter **Findings**.
A page that names its own owner counts as that owner's even inside another person's section, so filtering by owner shows every page a person answers for.

Downloading the list is recorded in each site's history: the site's home page shows who downloaded it and when, under **Info**, **History**.
A value that a spreadsheet would read as a formula, such as a page named `=1+1`, starts with an apostrophe in the file, so it shows as text.

## Search engines and site search

- **Meta description**, on most page types, is the text search engines show under the page title.
  Aim for under 160 characters.
  When it is empty, a page's **Summary** is used, or a person's **Short bio**; articles have only the summary.
- **Hide from site search** leaves the page out of this site's own search results.
  Search engines still find it.
- **Leave out of the sitemap** leaves the page out of the list of pages that search engines read.
  A real page rarely needs it.

## Moving, renaming and deleting pages

When you move or rename a published page, Umbraco records a redirect from its old address, so links to it keep working.

A redirect from an address that this site never had, such as a page on a previous website, is not made in the back office.
Those redirects are kept with the site's code ([ADR 0009](adr/ADR-0009-redirect-map-and-domain-project.md)); ask a developer to add one.
Do the same before you delete a page that other sites link to, because deleting a page does not create a redirect.

## Forms

The **Form** component collects a visitor's name, email address, and optionally a company and message, and sends them to the marketing platform ([form](components/form.md)).
You choose the list the enquiry goes to and the version of the consent wording, and write the heading, introduction and thank-you message.

- The visitor's fields are fixed in the site's code and the consent wording in its configuration, so neither can be changed in the back office.
  New wording is added as a new version by a developer, and then you choose it.
- The thank-you message appears only after the marketing platform confirms that it received the enquiry.
- If a form does not appear on the site, the form may be switched off for that environment; ask a developer.
- The form's fields are fixed, so a form with fields you define, file uploads or entries kept in the back office needs a developer first ([when this form is not enough](components/form.md#when-this-form-is-not-enough)).

## Sites that share one back office

Where several sites share one back office, each site has its own editor group, which an administrator adds you to ([multi-site](multi-site.md#editors)).
Your group decides which site's content and media you can see.
A group's access is set in the site's configuration and put back at every restart, so a change to it is made by a developer, not in the back office.

## What only a developer can change

- **Fields and page types.**
  The document types, their fields and the data types are kept with the site's code.
  A change made in a deployed back office's **Settings** section is treated as a fault and is expected to be undone at the next restart ([how schema and content flow](content-flow.md#changes-made-in-a-deployed-back-office)).
  Ask a developer to make it.
- **The theme**: colours, fonts and the look of the header and footer ([themes](themes.md)).
- **Redirects** from addresses this site never had.
- **Form fields and consent wording.**
