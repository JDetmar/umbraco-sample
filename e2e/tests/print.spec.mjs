// Print (TST-12, ES-035, issue 251): on paper the page chrome and forms are hidden, every accordion item and tab panel
// shows, dark bands print as body text on the page background, and a wide table keeps every column
// (frontend/src/print.css, docs/themes.md "Print").
import { expect, expectTheme, test } from './fixtures.mjs';

const page_ = '/fixture-maximal/';

/** The computed value of a colour token as the browser resolves it now, print rules included. */
async function colourOf(page, token) {
  return page.evaluate((name) => {
    const probe = document.createElement('div');
    probe.style.color = `var(${name})`;
    document.body.append(probe);
    const colour = getComputedStyle(probe).color;
    probe.remove();
    return colour;
  }, token);
}

/** The computed text and background colours of the first element that matches `selector`. */
async function coloursOf(page, selector) {
  return page.locator(selector).first().evaluate((el) => ({
    color: getComputedStyle(el).color,
    background: getComputedStyle(el).backgroundColor,
  }));
}

test('a printed page hides the chrome, shows every accordion item and tab panel, and prints bands as text on white', async ({ page }) => {
  await page.goto(page_);
  await expectTheme(page, 'spruce');

  const faqItem = page.locator('.c-accordion').filter({ hasText: 'Frequently asked questions' }).locator('details').nth(1);
  const faqText = faqItem.getByText('Every word on this page is');
  const tabs = page.locator('.c-tabs');
  const detailsText = tabs.getByText('The second panel, with');
  const referenceText = tabs.getByText('First point');

  // On screen the closed item and the inactive panels are hidden, so the checks below are not vacuous.
  await expect(faqItem).not.toHaveAttribute('open');
  await expect(faqText).toBeHidden();
  await expect(detailsText).toBeHidden();
  await expect(referenceText).toBeHidden();

  await page.emulateMedia({ media: 'print' });

  await expect(page.locator('.c-nav')).toBeHidden();
  await expect(page.locator('.c-breadcrumbs')).toBeHidden();
  await expect(page.locator('.c-header__brand')).toBeVisible();

  // The item prints open without being opened.
  await expect(faqItem).not.toHaveAttribute('open');
  await expect(faqText).toBeVisible();

  // Every panel prints, and the selection is left as it was.
  await expect(tabs.getByRole('tab', { name: 'Overview', includeHidden: true })).toHaveAttribute('aria-selected', 'true');
  await expect(detailsText).toBeVisible();
  await expect(referenceText).toBeVisible();

  // The inverse bands (an inverse-band component and the spruce footer from the theme's own rules) print as body text
  // on the page background: compared with the resolved tokens, so a white-on-white band names both colours.
  const text = await colourOf(page, '--color-text');
  const background = await colourOf(page, '--color-background');
  for (const band of ['.c-key-figures', '.c-footer']) {
    expect(await coloursOf(page, band), band).toEqual({ color: text, background });
  }

  // A button prints as body text on the page background and keeps its accent border.
  const button = page.locator('.c-hero__link a').first();
  expect(await coloursOf(page, '.c-hero__link a')).toEqual({ color: text, background });
  expect(await button.evaluate((el) => getComputedStyle(el).borderTopColor)).toBe(await colourOf(page, '--color-accent'));
});

test('a printed wide table keeps its last column within the printed width', async ({ page, isMobile }) => {
  test.skip(isMobile, 'the viewport is set here, so the desktop project alone runs it');
  // 718 px: the printable width of A4 at the browser's default margins.
  await page.setViewportSize({ width: 718, height: 800 });
  await page.goto(page_);
  await page.emulateMedia({ media: 'print' });

  const table = page.locator('.c-table').filter({ hasText: 'Maximal table with a wide set of columns' });
  const wrapper = await table.locator('.c-table__scroll').boundingBox();
  const lastHeader = await table.locator('thead th').last().boundingBox();
  const lastRight = lastHeader.x + lastHeader.width;
  const wrapperRight = wrapper.x + wrapper.width;
  expect(lastRight, `the last column ends at ${lastRight}px, past the table's edge at ${wrapperRight}px`).toBeLessThanOrEqual(wrapperRight + 0.5);
});
