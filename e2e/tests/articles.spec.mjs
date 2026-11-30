// Article journeys (TST-12, docs/components/article-listing.md): filter the listing, page through it, read an
// article, and do the same without script; axe on the listing, a filtered listing and an article runs in
// accessibility.spec.mjs through pages.mjs.
import { expect, test } from '@playwright/test';
import { articlePage, listingPage } from './pages.mjs';

const count = (page) => page.locator('.c-listing__count');
const cards = (page) => page.locator('.c-listing__items > li');

async function filterBy(page, label, option) {
  await page.getByLabel(label, { exact: true }).selectOption({ label: option });
  await page.getByRole('button', { name: 'Show articles' }).click();
}

test('a visitor filters by type, then by topic, and the address keeps both', async ({ page }) => {
  await page.goto(listingPage.path);
  await expect(count(page)).toHaveText('15 articles, page 1 of 2');

  await filterBy(page, 'Type', 'Insight');
  await expect(page).toHaveURL(/[?&]type=insight/);
  await expect(count(page)).toHaveText('4 articles');
  await expect(page.getByLabel('Type', { exact: true })).toHaveValue('insight');

  await filterBy(page, 'Topic', 'Content design');
  await expect(page).toHaveURL(/type=insight&topic=content-design/);
  await expect(count(page)).toHaveText('3 articles');
  await expect(cards(page)).toHaveCount(3);

  await page.getByRole('link', { name: 'Clear filters' }).click();
  await expect(count(page)).toHaveText('15 articles, page 1 of 2');
});

test('a visitor pages through the listing with the pagination links', async ({ page }) => {
  await page.goto(listingPage.path);
  const pagination = page.getByRole('navigation', { name: 'Pagination' });

  await expect(pagination.getByRole('link', { name: 'Page 1' })).toHaveAttribute('aria-current', 'page');
  await pagination.getByRole('link', { name: 'Next page' }).click();

  await expect(page).toHaveURL(/\?page=2$/);
  await expect(cards(page)).toHaveCount(3);
  await expect(pagination.getByRole('link', { name: 'Page 2' })).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('meta[name="robots"]')).toHaveCount(0);
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', /\/fixture-articles\/\?page=2$/);

  await pagination.getByRole('link', { name: 'Previous page' }).click();
  await expect(page).toHaveURL(/\/fixture-articles\/$/);
});

test('a visitor opens an article from the listing and goes back to its topic', async ({ page }) => {
  await page.goto(listingPage.path);

  await page.getByRole('link', { name: 'Designing forms everyone can finish' }).click();

  await expect(page).toHaveURL(new RegExp(`${articlePage.path}$`));
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Designing forms everyone can finish');
  await page.getByRole('list', { name: 'Topics' }).getByRole('link', { name: 'Accessibility' }).click();
  await expect(page).toHaveURL(/\?topic=accessibility$/);
  await expect(page.getByLabel('Topic', { exact: true })).toHaveValue('accessibility');
});

test.describe('without script', () => {
  test.use({ javaScriptEnabled: false });

  test('the filter form submits as a plain GET form', async ({ page }) => {
    await page.goto(listingPage.path);

    await filterBy(page, 'Year', '2025');

    await expect(page).toHaveURL(/[?&]year=2025/);
    await expect(count(page)).toHaveText('5 articles');
  });
});
