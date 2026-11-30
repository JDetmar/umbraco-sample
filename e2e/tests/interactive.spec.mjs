// Interactive blocks (TST-12, CMP-01, ES-035): the accordion, the tabs and the in-page navigation by keyboard, with and
// without script, and the accessibility rules with panels open (docs/components/accordion.md, tabs.md,
// in-page-navigation.md).
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

const page_ = '/fixture-maximal/';

async function expectNoAxeViolations(page) {
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
    .analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).join(', ')})`)).toEqual([]);
}

const faq = (page) => page.locator('.c-accordion').filter({ hasText: 'Frequently asked questions' });
const tabs = (page) => page.locator('.c-tabs');

test.describe('accordion', () => {
  test('a keyboard user opens and closes an item with Enter and Space', async ({ page }) => {
    await page.goto(page_);
    const item = faq(page).locator('details').first();
    const summary = item.locator('summary');

    await summary.focus();
    await expect(item).not.toHaveAttribute('open');
    await page.keyboard.press('Enter');
    await expect(item).toHaveAttribute('open', '');
    await expect(item.getByText('A fixture that shows every component')).toBeVisible();

    await page.keyboard.press('Space');
    await expect(item).not.toHaveAttribute('open');
  });

  test('in one-at-a-time mode, opening an item closes the open one; otherwise several stay open', async ({ page }) => {
    await page.goto(page_);
    const [first, second] = [faq(page).locator('details').nth(0), faq(page).locator('details').nth(1)];

    await first.locator('summary').click();
    await second.locator('summary').click();
    await expect(second).toHaveAttribute('open', '');
    await expect(first).not.toHaveAttribute('open');

    const several = page.locator('.c-accordion').filter({ hasText: 'Accordion with several open' }).locator('details');
    await several.nth(0).locator('summary').click();
    await several.nth(1).locator('summary').click();
    await expect(several.nth(0)).toHaveAttribute('open', '');
    await expect(several.nth(1)).toHaveAttribute('open', '');
  });
});

test.describe('tabs', () => {
  test('arrow keys, Home and End move between tabs, select them and put them in the address', async ({ page }) => {
    await page.goto(page_);
    const tablist = tabs(page).getByRole('tablist', { name: 'Maximal tabs' });
    const [overview, details, reference] = ['Overview', 'Details', 'Reference'].map((name) => tablist.getByRole('tab', { name }));

    await expect(overview).toHaveAttribute('aria-selected', 'true');
    await expect(overview).toHaveAttribute('tabindex', '0');
    await expect(details).toHaveAttribute('tabindex', '-1');
    await expect(tabs(page).getByRole('tabpanel')).toHaveCount(1);
    await expect(tabs(page).getByRole('tabpanel', { name: 'Overview' })).toBeVisible();

    await overview.focus();
    await page.keyboard.press('ArrowRight');
    await expect(details).toBeFocused();
    await expect(details).toHaveAttribute('aria-selected', 'true');
    await expect(tabs(page).getByRole('tabpanel', { name: 'Details' })).toBeVisible();
    await expect(tabs(page).getByRole('tabpanel', { name: 'Overview' })).toBeHidden();
    const detailsPanel = await details.getAttribute('aria-controls');
    await expect(page).toHaveURL(new RegExp(`#${detailsPanel}$`));

    await page.keyboard.press('End');
    await expect(reference).toBeFocused();
    await expect(reference).toHaveAttribute('aria-selected', 'true');

    await page.keyboard.press('ArrowRight');
    await expect(overview).toBeFocused();

    await page.keyboard.press('ArrowLeft');
    await expect(reference).toBeFocused();

    await page.keyboard.press('Home');
    await expect(overview).toBeFocused();
    await expect(overview).toHaveAttribute('aria-selected', 'true');

    // Tab moves on to the selected panel, not to the other tabs.
    await page.keyboard.press('Tab');
    await expect(tabs(page).getByRole('tabpanel', { name: 'Overview' })).toBeFocused();
  });

  test('a link to a panel opens that tab', async ({ page }) => {
    await page.goto(page_);
    const panelId = await tabs(page).getByRole('tab', { name: 'Reference' }).getAttribute('aria-controls');

    await page.goto(`${page_}#${panelId}`);

    await expect(tabs(page).getByRole('tab', { name: 'Reference' })).toHaveAttribute('aria-selected', 'true');
    await expect(page.locator(`#${panelId}`)).toBeVisible();
    await expect(tabs(page).getByRole('tabpanel', { name: 'Overview' })).toBeHidden();
  });

  test('a malformed address fragment does not stop the tabs working', async ({ page }) => {
    const errors = [];
    page.on('pageerror', (error) => errors.push(error.message));

    await page.goto(`${page_}#%E0%A4%A`);

    await expect(tabs(page)).toHaveAttribute('data-enhanced', '');
    await expect(tabs(page).getByRole('tab', { name: 'Overview' })).toHaveAttribute('aria-selected', 'true');
    await tabs(page).getByRole('tab', { name: 'Details' }).click();
    await expect(tabs(page).getByRole('tabpanel', { name: 'Details' })).toBeVisible();
    expect(errors).toEqual([]);
  });

  test('enhancing the tabs moves nothing on the page', async ({ page }) => {
    await page.goto(page_);
    await expect(tabs(page)).toHaveAttribute('data-enhanced', '');
    const enhanced = await tabs(page).boundingBox();

    await page.evaluate(() => {
      // The layout without the module: drop the enhancement marker and the selected class.
      const block = document.querySelector('.c-tabs');
      block.removeAttribute('data-enhanced');
      for (const panel of block.querySelectorAll('.c-tabs__panel')) panel.classList.remove('is-selected');
    });
    const plain = await tabs(page).boundingBox();

    expect(enhanced.height).toBe(plain.height);
  });
});

test.describe('in-page navigation', () => {
  test('following a link moves keyboard focus to the heading it names', async ({ page }) => {
    await page.goto(page_);
    const nav = page.getByRole('navigation', { name: 'On this page' });
    const link = nav.getByRole('link', { name: 'Maximal card grid' });

    await link.focus();
    await page.keyboard.press('Enter');

    await expect(page).toHaveURL(/#section-maximal-card-grid$/);
    await expect(page.getByRole('heading', { level: 2, name: 'Maximal card grid' })).toBeFocused();
  });
});

test.describe('without script', () => {
  test.use({ javaScriptEnabled: false });

  test('accordion items open, tab links show their panels, and in-page links reach their headings', async ({ page }) => {
    await page.goto(page_);

    const item = faq(page).locator('details').first();
    await item.locator('summary').click();
    await expect(item).toHaveAttribute('open', '');

    await expect(tabs(page).getByRole('tab')).toHaveCount(0);
    const overview = tabs(page).locator('.c-tabs__panel').first();
    await expect(overview).toBeVisible();
    await tabs(page).getByRole('link', { name: 'Details' }).click();
    await expect(tabs(page).locator('.c-tabs__panel').nth(1)).toBeVisible();
    await expect(overview).toBeHidden();

    await page.getByRole('navigation', { name: 'On this page' }).getByRole('link', { name: 'Maximal card grid' }).click();
    await expect(page.getByRole('heading', { level: 2, name: 'Maximal card grid' })).toBeFocused();
  });
});

test('open accordion items and a selected second tab pass the accessibility rules', async ({ page }) => {
  await page.goto(page_);
  for (const summary of await page.locator('.c-accordion summary').all()) await summary.click();
  await tabs(page).getByRole('tab', { name: 'Details' }).click();
  await expect(tabs(page).getByRole('tabpanel', { name: 'Details' })).toBeVisible();

  await expectNoAxeViolations(page);
});
