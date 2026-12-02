// Visual regression of the states a reader opens (TST-11): the page baselines (visual.spec.mjs) show every block as it
// first renders, so an open accordion item, a selected tab, an open navigation panel or menu, and a form with errors
// were never compared. Each baseline is the component in that state, not the whole page, so a change elsewhere does
// not move it. The pointer is parked away from the component first, so no hover style is captured.
import { expect, test } from './fixtures.mjs';
import { formPage } from './pages.mjs';

const maximal = '/fixture-maximal/';

async function parkPointer(page) {
  await page.mouse.move(0, 0);
}

test('an open accordion item looks as approved', async ({ page }) => {
  await page.goto(maximal);
  const faq = page.locator('.c-accordion').filter({ hasText: 'Frequently asked questions' });
  const item = faq.locator('details').nth(2);

  await item.locator('summary').click();
  await expect(item).toHaveAttribute('open', '');
  await parkPointer(page);
  await page.evaluate(() => document.activeElement?.blur());

  await expect(faq).toHaveScreenshot('state-accordion-open.png');
});

test('a selected second tab looks as approved', async ({ page }) => {
  await page.goto(maximal);
  const block = page.locator('.c-tabs');
  const details = block.getByRole('tab', { name: 'Details' });

  await details.click();
  await expect(details).toHaveAttribute('aria-selected', 'true');
  await parkPointer(page);
  await page.evaluate(() => document.activeElement?.blur());

  await expect(block).toHaveScreenshot('state-tabs-second-selected.png');
});

test('an open navigation panel looks as approved', async ({ page, isMobile }) => {
  test.skip(isMobile, 'on small screens the panel opens inside the menu, shown by the next test');
  // The empty fixture has no image under the panel, so nothing needs masking where the panel is.
  await page.goto('/fixture-empty/');
  await expect(page.locator('[data-site-header][data-enhanced]')).toHaveCount(1);
  const button = page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'Enterprise advisory' });

  await button.click();
  await expect(page.locator('#nav-panel-1')).toBeVisible();
  await parkPointer(page);

  // The panel overlays the page, outside the header's box, so the baseline is the visible window.
  await expect(page).toHaveScreenshot('state-nav-panel-open.png');
});

test('the open small-screen menu with a panel open looks as approved', async ({ page, isMobile }) => {
  test.skip(!isMobile, 'the menu button shows only on small screens');
  await page.goto('/');
  await expect(page.locator('[data-site-header][data-enhanced]')).toHaveCount(1);

  await page.getByRole('button', { name: 'Menu' }).click();
  await page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'Enterprise advisory' }).click();
  await expect(page.locator('#nav-panel-1')).toBeVisible();
  await parkPointer(page);

  // On small screens the menu opens in the header's flow, so the header holds all of it.
  await expect(page.locator('[data-site-header]')).toHaveScreenshot('state-small-screen-menu-open.png');
});

test('a form with a mistake looks as approved', async ({ page }, testInfo) => {
  // Posts count against one rate limit (form.spec.mjs), so only the desktop project posts.
  test.skip(testInfo.project.name !== 'desktop', 'posts count against one shared rate limit; desktop only');
  await page.goto(formPage.path);
  const form = page.getByRole('region', { name: 'Contact us' });
  await form.getByLabel('Name', { exact: true }).fill('Mistaken Visitor');
  await form.getByLabel('Email', { exact: true }).fill('not-an-email');

  // The site refuses a post sooner than 3 seconds after rendering the form (SubmissionScreen.MinimumAge).
  await page.waitForTimeout(3_200);
  await Promise.all([
    page.waitForResponse((response) => response.request().method() === 'POST'),
    form.getByRole('button', { name: 'Send' }).click(),
  ]);
  await expect(page.getByRole('alert')).toBeFocused();
  await parkPointer(page);

  // Focus stays on the error summary, as a keyboard or screen-reader user finds it.
  await expect(form).toHaveScreenshot('state-form-errors.png');
});
