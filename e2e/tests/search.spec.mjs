// Site search journeys (TST-12): the header's search form on a wide screen and inside the small-screen menu, the form
// without script, paging to page 2, and a search with no results. axe and visual baselines for results, no results and
// the empty search page run through pages.mjs.
import { expect, test } from '@playwright/test';

const count = (page) => page.locator('.c-listing__count');
const results = (page) => page.locator('.c-search-result');
const headerSearch = (page) => page.getByRole('search', { name: 'Site' });

test('a visitor searches from the header and reaches page 2', async ({ page, isMobile }) => {
  await page.goto('/');
  if (isMobile) {
    await expect(headerSearch(page)).toBeHidden();
    await page.getByRole('button', { name: 'Menu' }).click();
  }

  await headerSearch(page).getByRole('searchbox', { name: 'Search this site' }).fill('synthetic');
  await headerSearch(page).getByRole('button', { name: 'Search' }).click();
  await expect(page).toHaveURL(/\/search\/\?q=synthetic$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Search');
  await expect(count(page)).toContainText(/^Showing 1–10 of \d+ results for “synthetic”$/);
  await expect(results(page)).toHaveCount(10);
  await expect(page.getByLabel('Search for')).toHaveValue('synthetic');

  const pagination = page.getByRole('navigation', { name: 'Pagination' });
  await pagination.getByRole('link', { name: 'Next page' }).click();
  await expect(page).toHaveURL(/\?q=synthetic&page=2$/);
  await expect(count(page)).toContainText(/^Showing 11–20 of/);
  await expect(pagination.getByRole('link', { name: 'Page 2' })).toHaveAttribute('aria-current', 'page');
});

test('a search with no results suggests what to try', async ({ page }) => {
  await page.goto('/search/');
  await page.getByLabel('Search for').fill('zzyzx');
  await page.getByRole('search', { name: 'Search results' }).getByRole('button', { name: 'Search' }).click();

  await expect(page.getByText('No results for “zzyzx”.')).toBeVisible();
  await expect(page.getByRole('heading', { level: 2, name: 'Suggestions' })).toBeVisible();
  await expect(results(page)).toHaveCount(0);
});

test.describe('without script', () => {
  test.use({ javaScriptEnabled: false });

  test('the header search form submits as a plain GET form', async ({ page, isMobile }) => {
    await page.goto('/');
    if (isMobile) {
      // Without script, the menu link opens the menu as its fragment target.
      await page.getByRole('link', { name: 'Menu' }).click();
    }

    await headerSearch(page).getByRole('searchbox', { name: 'Search this site' }).fill('zephyr');
    await headerSearch(page).getByRole('searchbox', { name: 'Search this site' }).press('Enter');
    await expect(page).toHaveURL(/\/search\/\?q=zephyr$/);
    await expect(page.locator('.c-search-result__title').first()).toHaveText('Zephyr planning guide');
  });
});
