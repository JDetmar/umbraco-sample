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

  // On screen every link in the contact panel keeps its underline, so colour is never the only cue (ES-035,
  // docs/components/contact-panel.md): the computed value, so a rule anywhere that removes it fails here.
  const contactLines = await page.locator('.c-contact-panel a[href]')
    .evaluateAll((links) => links.map((el) => getComputedStyle(el).textDecorationLine));
  expect(contactLines.length, 'the fixture has links in the contact panel').toBeGreaterThan(0);
  expect(contactLines).toEqual(contactLines.map(() => 'underline'));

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

  // The dark bands (the key figures and the contact panel, from their own color.figures.* and color.contact.* tokens,
  // and the spruce footer from the theme's own rules) print as body text on the page background: each container's
  // computed colours are compared with the resolved tokens, so a white-on-white band names both colours.
  const text = await colourOf(page, '--color-text');
  const background = await colourOf(page, '--color-background');
  for (const band of ['.c-key-figures', '.c-contact-panel', '.c-footer']) {
    expect(await coloursOf(page, band), band).toEqual({ color: text, background });
  }

  // A button prints as body text on the page background and keeps its accent border.
  const button = page.locator('.c-hero__link a').first();
  expect(await coloursOf(page, '.c-hero__link a')).toEqual({ color: text, background });
  expect(await button.evaluate((el) => getComputedStyle(el).borderTopColor)).toBe(await colourOf(page, '--color-accent'));
});

/** How far past the table wrapper's right edge the table, its caption or its last header cell reaches, and how far
 * any cell's text reaches past its cell, in pixels. */
async function overhang(table) {
  return table.evaluate((el) => {
    const wrapperRight = el.querySelector('.c-table__scroll').getBoundingClientRect().right;
    const parts = [el.querySelector('table'), el.querySelector('caption'), el.querySelector('thead th:last-child')];
    const text = document.createRange();
    const spill = [...el.querySelectorAll('th, td')].map((cell) => {
      text.selectNodeContents(cell);
      const box = cell.getBoundingClientRect();
      const ink = text.getBoundingClientRect();
      return ink.width ? Math.max(ink.right - box.right, box.left - ink.left) : 0;
    });
    return {
      table: Math.max(...parts.map((part) => part.getBoundingClientRect().right)) - wrapperRight,
      cellText: Math.max(...spill),
    };
  });
}

/** Rebuilds the table as a pasted spreadsheet: a region, the given column headings and a total, four rows. */
async function spreadsheet(table, headings, value, total) {
  await table.evaluate((el, [columns, cellValue, totalValue]) => {
    const row = (tag, cells) => `<tr>${cells.map((cell) => `<${tag}>${cell}</${tag}>`).join('')}</tr>`;
    el.querySelector('thead').innerHTML = row('th', ['Region', ...columns, 'Total']);
    el.querySelector('tbody').innerHTML = ['North', 'South', 'East', 'West']
      .map((region) => row('td', [region, ...columns.map(() => cellValue), totalValue]))
      .join('');
  }, [headings, value, total]);
}

test('a printed wide table keeps its last column and its caption within the printed width', async ({ page, isMobile }) => {
  test.skip(isMobile, 'the viewport is set here, so the desktop project alone runs it');
  // 718 px: the printable width of A4 at the browser's default margins.
  await page.setViewportSize({ width: 718, height: 800 });
  await page.goto(page_);
  await page.emulateMedia({ media: 'print' });

  // Found by its caption once, then by the caption's id, which the changes below leave in place.
  const captionId = await page.locator('.c-table__caption', { hasText: 'Maximal table with a wide set of columns' }).getAttribute('id');
  const table = page.locator('.c-table').filter({ has: page.locator(`[id="${captionId}"]`) });
  const expectFits = async (what) => {
    const reach = await overhang(table);
    expect(reach.table, `${what} reaches past its wrapper`).toBeLessThanOrEqual(0.5);
    expect(reach.cellText, `${what} has cell text past its cell`).toBeLessThanOrEqual(0.5);
  };
  await expectFits('the seeded six-column table');

  // What an editor can enter that the seed does not hold: an unbroken reference as the caption, and pasted
  // spreadsheets of a region, 24 monthly columns and a total, and of a region, 52 weekly columns and a total.
  await table.evaluate((el) => {
    el.querySelector('caption').textContent = `INV-${'0123456789ABCDEF'.repeat(6)}-FINAL`;
  });
  await expectFits('the table with an unbroken caption');

  const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  await spreadsheet(table, Array.from({ length: 24 }, (_, i) => `${months[i % 12]} ${2025 + Math.floor(i / 12)}`), '12,345', '296,280');
  await expectFits('a 26-column spreadsheet');

  await spreadsheet(table, Array.from({ length: 52 }, (_, i) => `Week ${i + 1}`), '1,234', '64,168');
  await expectFits('a 54-column spreadsheet');
});
