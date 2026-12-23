// Critical journeys (TST-12): what a visitor and a keyboard user must always be able to do.
// TST-12 also names search and forms: the lead form's journeys are in form.spec.mjs, search in search.spec.mjs, and the
// sample site's journeys in sample-site.spec.mjs.
import { expect, expectTheme, test } from './fixtures.mjs';
import { themes, themeUrl } from './pages.mjs';

test('home page shows the site heading and its components', async ({ page }) => {
  const response = await page.goto('/');

  expect(response?.status()).toBe(200);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Example Advisory Group');
  await expect(page.locator('.c-hero')).toBeVisible();
});

test('keyboard users can skip straight to the main content', async ({ page }) => {
  await page.goto('/');

  await page.keyboard.press('Tab');
  const skipLink = page.getByRole('link', { name: 'Skip to main content' });
  await expect(skipLink).toBeFocused();
  await expect(skipLink).toBeInViewport();

  await page.keyboard.press('Enter');
  await expect(page.locator('main')).toBeFocused();
});

test('a visitor can follow a content link to another page', async ({ page }) => {
  await page.goto('/');

  await page.getByRole('link', { name: 'About the firm' }).click();

  await expect(page).toHaveURL(/\/our-story\/$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Our story');
});

test('card titles link to their targets', async ({ page }) => {
  await page.goto('/fixture-maximal/');

  await page.locator('.c-card').first().getByRole('link').click();

  await expect(page).toHaveURL(/\/fixture-minimal\/$/);
});

test('an unknown address returns 404', async ({ page }) => {
  const response = await page.goto('/this-page-does-not-exist/');

  expect(response?.status()).toBe(404);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Page not found');
  await expect(page.getByRole('link', { name: 'Home page' })).toBeVisible();
});

/** The computed outline colour the browser would draw for a custom property's value. */
async function outlineColourOf(page, property) {
  return page.evaluate((name) => {
    const probe = document.createElement('div');
    probe.style.outlineColor = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
    probe.style.outlineStyle = 'solid';
    document.body.append(probe);
    const colour = getComputedStyle(probe).outlineColor;
    probe.remove();
    return colour;
  }, property);
}

// A theme sets the focus colours, and its chrome rules could override an outline, so the focus rings are checked in
// every theme (pages.mjs).
for (const theme of themes) {
  test(`keyboard focus on a link shows the design-token focus outline (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expectTheme(page, theme);

    // Reach the link by keyboard, so :focus-visible applies as it does for a real keyboard user. A link in running text
    // on the page background: bands such as the call to action use their own focus colour.
    const link = page.locator('.c-rich-text a').first();
    for (let i = 0; i < 50 && !(await link.evaluate((el) => el === document.activeElement)); i++) {
      await page.keyboard.press('Tab');
    }
    await expect(link).toBeFocused();

    // The outline must come from the tokens, not the browser default: a missing stylesheet fails this.
    const tokens = await page.evaluate(() => {
      const root = getComputedStyle(document.documentElement);
      return [root.getPropertyValue('--color-focus').trim(), root.getPropertyValue('--focus-width').trim()];
    });
    expect(tokens.every((value) => value !== '')).toBe(true);

    const expected = await page.evaluate(() => {
      const root = getComputedStyle(document.documentElement);
      const probe = document.createElement('div');
      probe.style.outlineColor = root.getPropertyValue('--color-focus').trim();
      probe.style.outlineWidth = root.getPropertyValue('--focus-width').trim();
      probe.style.outlineStyle = 'solid';
      document.body.append(probe);
      const style = getComputedStyle(probe);
      const result = { color: style.outlineColor, width: style.outlineWidth };
      probe.remove();
      return result;
    });
    const actual = await link.evaluate((el) => {
      const style = getComputedStyle(el);
      return { style: style.outlineStyle, color: style.outlineColor, width: style.outlineWidth };
    });
    expect(actual).toEqual({ style: 'solid', ...expected });
  });

  test(`on a dark band the focus ring switches to the inverse focus colour (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expectTheme(page, theme);

    // The in-page navigation moves focus to the anchored key-figures heading, which takes the key-figures band's focus
    // ring.
    const link = page.locator('.c-in-page-nav a', { hasText: 'Maximal key figures' });
    await link.focus();
    await page.keyboard.press('Enter');
    const heading = page.locator('#section-maximal-key-figures');
    await expect(heading).toBeFocused();

    const ring = await heading.evaluate((el) => ({ style: getComputedStyle(el).outlineStyle, colour: getComputedStyle(el).outlineColor }));
    expect(ring).toEqual({ style: 'solid', colour: await outlineColourOf(page, '--color-figures-focus') });
  });

  test(`a card whose title is its link shows the focus ring round the whole card (${theme})`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/'));
    await expectTheme(page, theme);

    // The title link covers the card and draws no ring of its own; the card draws it (frontend/src/patterns.css).
    const link = page.locator('.c-card__title a').first();
    for (let i = 0; i < 60 && !(await link.evaluate((el) => el === document.activeElement)); i++) {
      await page.keyboard.press('Tab');
    }
    await expect(link).toBeFocused();

    const card = page.locator('.c-card').first();
    const ring = await card.evaluate((el) => ({ style: getComputedStyle(el).outlineStyle, colour: getComputedStyle(el).outlineColor }));
    expect(ring).toEqual({ style: 'solid', colour: await outlineColourOf(page, '--color-focus') });
  });
}
