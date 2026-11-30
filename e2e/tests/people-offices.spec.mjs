// People and office journeys (TST-12): leadership tabs by keyboard, the office finder by region then text, and the
// finder without script. axe and visual baselines for leadership, a bio and the finder run through pages.mjs.
import { expect, test } from '@playwright/test';
import { finderPage, leadershipPage } from './pages.mjs';

const count = (page) => page.locator('.c-listing__count');
const offices = (page) => page.locator('.c-office-card');

test('leadership groups are tabs that arrow keys move between, and a profile links to its bio', async ({ page }) => {
  await page.goto(leadershipPage.path);
  const tablist = page.getByRole('tablist', { name: 'Fixture leadership' });
  const executive = tablist.getByRole('tab', { name: 'Executive team' });
  const board = tablist.getByRole('tab', { name: 'Board' });

  await expect(executive).toHaveAttribute('aria-selected', 'true');
  await executive.focus();
  await page.keyboard.press('ArrowRight');
  await expect(board).toBeFocused();
  await expect(page.getByRole('tabpanel', { name: 'Board' })).toBeVisible();
  await expect(page.getByRole('tabpanel', { name: 'Executive team' })).toBeHidden();

  await page.keyboard.press('Home');
  await expect(executive).toHaveAttribute('aria-selected', 'true');
  await page.getByRole('link', { name: 'Alex Example' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Alex Example');
});

test('a visitor finds an office by region, then by city', async ({ page }) => {
  await page.goto(finderPage.path);
  await expect(count(page)).toHaveText('12 offices');

  await page.getByLabel('Region').selectOption({ label: 'North' });
  await page.getByRole('button', { name: 'Find offices' }).click();
  await expect(page).toHaveURL(/region=north/);
  await expect(count(page)).toHaveText('3 offices');

  await page.getByLabel('City or postal code').fill('Northbridge');
  await page.getByRole('button', { name: 'Find offices' }).click();
  await expect(page).toHaveURL(/region=north&q=Northbridge/);
  await expect(count(page)).toHaveText('2 offices');
  await expect(page.getByLabel('City or postal code')).toHaveValue('Northbridge');
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', 'noindex,follow');

  await page.getByLabel('City or postal code').fill('nowhere');
  await page.getByRole('button', { name: 'Find offices' }).click();
  await expect(offices(page)).toHaveCount(0);
  await expect(page.getByText('No offices match.')).toBeVisible();
});

test.describe('without script', () => {
  test.use({ javaScriptEnabled: false });

  test('the finder form submits as a plain GET form', async ({ page }) => {
    await page.goto(finderPage.path);

    await page.getByLabel('City or postal code').fill('EF2');
    await page.getByRole('button', { name: 'Find offices' }).click();

    await expect(page).toHaveURL(/q=EF2/);
    await expect(count(page)).toHaveText('1 office');
  });

  test('leadership shows the first group and links to the second', async ({ page }) => {
    await page.goto(leadershipPage.path);

    await expect(page.getByRole('heading', { level: 2, name: 'Executive team' })).toBeVisible();
    await page.getByRole('link', { name: 'Board' }).click();
    await expect(page.getByRole('heading', { level: 2, name: 'Board' })).toBeVisible();
  });
});
