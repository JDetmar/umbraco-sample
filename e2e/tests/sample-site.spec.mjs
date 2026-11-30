// Journeys through the sample site (TST-12, docs/sample-site.md): the pages a visitor to Example Advisory Group uses.
// axe and a visual baseline for each sample page type run through pages.mjs.
import { expect, test } from '@playwright/test';
import { sample } from './pages.mjs';

test('a visitor goes from the home page to an industry page', async ({ page }) => {
  await page.goto('/');

  await page.locator('.c-card-grid').getByRole('link', { name: 'Enterprise advisory' }).click();
  await expect(page).toHaveURL(/\/enterprise-advisory\/$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Enterprise advisory');

  await page.locator('.c-page-grid').getByRole('link', { name: 'Financial services' }).click();
  await expect(page).toHaveURL(/\/enterprise-advisory\/financial-services\/$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Financial services');
  await expect(page.getByRole('heading', { level: 2, name: 'Related services' })).toBeVisible();
});

test('a visitor filters the article listing and opens an article', async ({ page }) => {
  await page.goto(sample.listing.path);
  await expect(page.locator('.c-listing__count')).toHaveText('20 articles, page 1 of 2');

  await page.getByLabel('Type', { exact: true }).selectOption({ label: 'Case study' });
  await page.getByRole('button', { name: 'Show articles' }).click();
  await expect(page.locator('.c-listing__count')).toHaveText('3 articles');

  await page.getByRole('link', { name: 'Case study: a faster month-end close' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Case study: a faster month-end close');
  await expect(page.locator('.c-article__author a')).toHaveText('Jordan Example');
});

test('a visitor narrows the office finder by region, then by town', async ({ page }) => {
  await page.goto(sample.offices.path);
  await expect(page.locator('.c-listing__count')).toHaveText('25 offices');

  await page.getByLabel('Region').selectOption({ label: 'North' });
  await page.getByRole('button', { name: 'Find offices' }).click();
  await expect(page.locator('.c-listing__count')).toHaveText('6 offices');

  await page.getByLabel('City or postal code').fill('Example Harbour');
  await page.getByRole('button', { name: 'Find offices' }).click();
  await expect(page.locator('.c-listing__count')).toHaveText('1 office');
});

test('leadership groups are tabs, and a profile leads to the bio', async ({ page }) => {
  await page.goto(sample.leadership.path);
  const tablist = page.getByRole('tablist', { name: 'Leadership' });

  await tablist.getByRole('tab', { name: 'Board' }).click();
  await expect(page.getByRole('tabpanel', { name: 'Board' })).toBeVisible();
  await page.getByRole('tabpanel', { name: 'Board' }).getByRole('link', { name: 'Taylor Sample' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Taylor Sample');
});

test('a visitor searches the sample site from the header', async ({ page, isMobile }) => {
  await page.goto('/');
  if (isMobile) {
    await page.getByRole('button', { name: 'Menu' }).click();
  }

  const search = page.getByRole('search', { name: 'Site' });
  await search.getByRole('searchbox', { name: 'Search this site' }).fill('advisory');
  await search.getByRole('button', { name: 'Search' }).click();

  await expect(page.locator('.c-listing__count')).toContainText('results for “advisory”');
  // The home page leads, because its summary holds the word too; the business line follows on title alone.
  await expect(page.locator('.c-search-result__title').first()).toHaveText('Example Advisory Group');
  await page.locator('.c-search-result__title').getByRole('link', { name: 'Enterprise advisory', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Enterprise advisory');
});

test('the careers job search is a plain link out to the jobs site', async ({ page }) => {
  await page.goto(sample.careers.path);

  const jobs = page.getByRole('link', { name: /Search jobs/ }).first();
  await expect(jobs).toHaveAttribute('href', 'https://careers.example.org/');
});
