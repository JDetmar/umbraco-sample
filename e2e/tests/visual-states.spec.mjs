// Visual regression of the states a reader opens (TST-11): the page baselines (visual.spec.mjs) show every block as it
// first renders, so an open accordion item, a selected tab, an open navigation panel or menu, and a form with errors
// were never compared. Each baseline is the component in that state, not the whole page, so a change elsewhere does
// not move it; the wide navigation panel overlays the page, so its baseline is the header and the panel together. The
// pointer is parked away from the component first, so no hover style is captured. Each state is compared in every theme
// (pages.mjs), because a theme changes the colours of open states, focus rings and errors; spruce keeps the original
// baseline names.
import { expect, expectTheme, test } from './fixtures.mjs';
import { submit } from './form-post.mjs';
import { formPage, themedName, themes, themeUrl } from './pages.mjs';

// Opening a panel or item has a short transition when motion is allowed; with reduced motion, each state is final as
// soon as it opens, so sizes measured for a clip are too.
test.use({ reducedMotion: 'reduce' });

async function parkPointer(page) {
  await page.mouse.move(0, 0);
}

for (const theme of themes) {
  test(`a page header's video paused on its first frame looks as approved (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-page-header-video/'));
    await expectTheme(page, theme);
    const banner = page.locator('.c-page-header');

    // Reduced motion keeps the video from starting by itself; the reader plays it, then pauses it.
    await banner.getByRole('button', { name: 'Play background video' }).click();
    await expect(banner.locator('video')).toBeVisible();
    await banner.getByRole('button', { name: 'Pause background video' }).click();
    await expect(banner.getByRole('button', { name: 'Play background video' })).toBeVisible();
    await banner.locator('video').evaluate((video) => new Promise((resolve) => {
      video.addEventListener('seeked', resolve, { once: true });
      video.currentTime = 0;
    }));
    await parkPointer(page);
    await page.evaluate(() => document.activeElement?.blur());

    await expect(banner).toHaveScreenshot(themedName(theme, 'state-page-header-video-paused.png'));
  });

  test(`an open accordion item looks as approved (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expectTheme(page, theme);
    const faq = page.locator('.c-accordion').filter({ hasText: 'Frequently asked questions' });
    const item = faq.locator('details').nth(2);

    await item.locator('summary').click();
    await expect(item).toHaveAttribute('open', '');
    await parkPointer(page);
    await page.evaluate(() => document.activeElement?.blur());

    await expect(faq).toHaveScreenshot(themedName(theme, 'state-accordion-open.png'));
  });

  test(`a selected second tab looks as approved (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expectTheme(page, theme);
    const block = page.locator('.c-tabs');
    const details = block.getByRole('tab', { name: 'Details' });

    await details.click();
    await expect(details).toHaveAttribute('aria-selected', 'true');
    await parkPointer(page);
    await page.evaluate(() => document.activeElement?.blur());

    await expect(block).toHaveScreenshot(themedName(theme, 'state-tabs-second-selected.png'));
  });

  test(`an open navigation panel looks as approved (${theme})`, async ({ page, isMobile }) => {
    test.skip(isMobile, 'on small screens the panel opens inside the menu, shown by the next test');
    // The empty fixture has no image under the panel, so nothing needs masking where the panel is.
    await page.goto(themeUrl(theme, '/fixture-empty/'));
    await expectTheme(page, theme);
    await expect(page.locator('[data-site-header][data-enhanced]')).toHaveCount(1);
    const button = page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'Enterprise advisory' });

    await button.click();
    const panel = page.locator('#nav-panel-1');
    await expect(panel).toBeVisible();
    // Focus stays on the button: moving it out of the navigation would close the panel.
    await parkPointer(page);

    // The panel overlays the page outside the header's box, so the baseline is clipped to the two together.
    const header = await page.locator('[data-site-header]').boundingBox();
    const open = await panel.boundingBox();
    const top = Math.floor(Math.min(header.y, open.y));
    const bottom = Math.ceil(Math.max(header.y + header.height, open.y + open.height));
    const clip = { x: 0, y: top, width: page.viewportSize().width, height: bottom - top };
    await expect(page).toHaveScreenshot(themedName(theme, 'state-nav-panel-open.png'), { clip });
  });

  test(`the open small-screen menu with a panel open looks as approved (${theme})`, async ({ page, isMobile }) => {
    test.skip(!isMobile, 'the menu button shows only on small screens');
    await page.goto(themeUrl(theme, '/'));
    await expectTheme(page, theme);
    await expect(page.locator('[data-site-header][data-enhanced]')).toHaveCount(1);

    await page.getByRole('button', { name: 'Menu' }).click();
    await page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'Enterprise advisory' }).click();
    await expect(page.locator('#nav-panel-1')).toBeVisible();
    await parkPointer(page);

    // On small screens the menu opens in the header's flow, so the header holds all of it.
    await expect(page.locator('[data-site-header]')).toHaveScreenshot(themedName(theme, 'state-small-screen-menu-open.png'));
  });

  test(`a form with a mistake looks as approved (${theme})`, async ({ page }, testInfo) => {
    // Posts count against one rate limit (form.spec.mjs), so only the desktop project posts.
    test.skip(testInfo.project.name !== 'desktop', 'posts count against one shared rate limit; desktop only');
    await page.goto(themeUrl(theme, formPage.path));
    await expectTheme(page, theme);
    const form = page.getByRole('region', { name: 'Contact us' });
    await form.getByLabel('Name', { exact: true }).fill('Mistaken Visitor');
    await form.getByLabel('Email', { exact: true }).fill('not-an-email');

    await submit(page, () => form.getByRole('button', { name: 'Send' }).click());
    // A refused or screened post also shows a focused alert, so check this one is the validation summary.
    const summary = page.getByRole('alert');
    await expect(summary).toContainText('Please check the form');
    await expect(summary).toBeFocused();
    await expect(form.getByLabel('Email', { exact: true })).toHaveAttribute('aria-invalid', 'true');
    await parkPointer(page);

    // Focus stays on the error summary, as a keyboard or screen-reader user finds it.
    await expect(form).toHaveScreenshot(themedName(theme, 'state-form-errors.png'));
  });
}
