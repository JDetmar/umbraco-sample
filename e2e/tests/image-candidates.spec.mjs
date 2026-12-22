// The candidate the browser picks from each content image's srcset (docs/components/image.md and the other component
// pages): every content image on these pages, logos apart, at the two widths the owner measured. `desktop` is 1280 px
// wide at one pixel per CSS pixel and `mobile` the Pixel 7 at 2.625. The expected width is the smallest candidate that
// covers the drawn width at that density, or the widest one offered, because some seed files are narrower than a phone
// needs. Each sizes value errs wide, which may pick one step more than needed; at these two widths none does, so every
// expected width is exact.
import { expect, test } from './fixtures.mjs';

const boardTab = async (page) => {
  await page.getByRole('tab', { name: 'Board' }).click();
  await expect(page.getByRole('tabpanel', { name: 'Board' })).toBeVisible();
};

// page, the images (by selector, or a locator for a tab's panel), how many there are, and the expected width per project.
const images = [
  { path: '/fixture-minimal/', name: 'media and text', selector: 'img.c-media-text__image', count: 1, desktop: 800, mobile: 1200 },
  { path: '/fixture-minimal/', name: 'image block', selector: 'img.c-image__image', count: 1, desktop: 1200, mobile: 1200 },
  { path: '/fixture-minimal/', name: 'article card', selector: 'img.c-article-card__image', count: 1, desktop: 400, mobile: 800 },
  { path: '/fixture-maximal/', name: 'hero', selector: 'img.c-hero__image', count: 1, desktop: 800, mobile: 1200 },
  { path: '/fixture-maximal/', name: 'media and text', selector: 'img.c-media-text__image', count: 2, desktop: 800, mobile: 1200 },
  { path: '/fixture-maximal/', name: 'image block', selector: 'img.c-image__image', count: 1, desktop: 1200, mobile: 1200 },
  { path: '/fixture-articles/', name: 'article cards', selector: 'img.c-article-card__image', count: 3, desktop: 400, mobile: 800 },
  {
    path: '/fixture-articles/designing-forms-everyone-can-finish/',
    name: 'article page',
    selector: 'img.c-article__image',
    count: 1,
    desktop: 800,
    mobile: 800,
  },
  { path: '/fixture-expertise/', name: 'page cards', selector: 'img.c-page-card__image', count: 2, desktop: 400, mobile: 800 },
  { path: '/fixture-page-header-hidden-title/', name: 'page header', selector: 'img.c-page-header__image', count: 1, desktop: 1200, mobile: 1200 },
  {
    path: '/fixture-leadership/',
    name: 'person cards, first tab',
    images: (page) => page.getByRole('tabpanel', { name: 'Executive team' }).locator('img.c-person-card__photo'),
    count: 5,
    desktop: 240,
    mobile: 240,
  },
  {
    path: '/fixture-leadership/',
    name: 'person cards, second tab',
    open: boardTab,
    images: (page) => page.getByRole('tabpanel', { name: 'Board' }).locator('img.c-person-card__photo'),
    count: 5,
    desktop: 240,
    mobile: 240,
  },
  { path: '/people/alex-example/', name: 'person page', selector: 'img.c-person__photo', count: 1, desktop: 240, mobile: 240 },
];

/** The width the image's chosen candidate asks the image pipeline for. */
const chosenWidth = (image) =>
  image.evaluate((element) => Number(new URL(element.currentSrc, document.baseURI).searchParams.get('width')));

for (const image of images) {
  test(`${image.path}: the ${image.name} loads the candidate its drawn width needs`, async ({ page }, testInfo) => {
    const project = testInfo.project.name;
    if (project !== 'desktop' && project !== 'mobile') {
      throw new Error(`the expected candidates are measured for desktop and mobile only, not ${project}`);
    }

    await page.goto(image.path);
    await image.open?.(page);
    const found = image.images ? image.images(page) : page.locator(`main ${image.selector}`);
    await expect(found).toHaveCount(image.count);

    for (const one of await found.all()) {
      // Lazy images load once near the viewport; the wait is bounded by the configured expect timeout (ES-043).
      await one.scrollIntoViewIfNeeded();
      await expect.poll(() => one.evaluate((element) => element.complete && element.naturalWidth > 0)).toBe(true);
      expect(await chosenWidth(one)).toBe(image[project]);
    }
  });
}
