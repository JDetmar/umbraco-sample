// Landing, service and industry journey (TST-12): from the top-level navigation item to the landing page, into an
// industry, on to a related service, and to one of its related insights. axe and visual baselines for the landing,
// service and industry pages run through pages.mjs.
import { expect, test } from '@playwright/test';
import { industryPage, landingPage } from './pages.mjs';

test('a visitor goes from the landing page to an industry, a related service and a related article', async ({ page, isMobile }) => {
  test.skip(isMobile, 'the journey starts from the desktop navigation; the small-screen menu is covered in navigation.spec.mjs');

  await page.goto('/');
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Expertise', exact: true }).click();
  await expect(page).toHaveURL(new RegExp(`${landingPage.path}$`));
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Expertise');

  const grid = page.locator('.c-page-grid');
  await expect(grid.getByRole('heading', { level: 2 })).toHaveText('Services and industries');
  await grid.getByRole('link', { name: 'Manufacturing' }).click();
  await expect(page).toHaveURL(new RegExp(`${industryPage.path}$`));
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Manufacturing');

  const services = page.locator('.c-page-grid', { has: page.getByRole('heading', { name: 'Related services' }) });
  await services.getByRole('link', { name: 'Risk advisory' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Risk advisory');

  const insights = page.locator('.c-content-list', { has: page.getByRole('heading', { name: 'Related insights' }) });
  await expect(insights.getByRole('heading', { level: 3 })).toHaveCount(2);
  await insights.getByRole('link', { name: 'Podcast: small budgets, fast pages' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Podcast: small budgets, fast pages');
});
