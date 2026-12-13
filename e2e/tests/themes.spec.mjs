// Every theme is rendered (docs/themes.md): each theme's hostname serves the flagship in that theme. Every test that
// renders a page in a theme also checks this first (expectTheme in fixtures.mjs); this test says it on its own, so a
// hostname the AppHost does not map fails here by name.
import { expect, test } from './fixtures.mjs';
import { themes, themeUrl } from './pages.mjs';

for (const theme of themes) {
  test(`the fixture with every component links the ${theme} stylesheet and icon`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expect(page.locator('link[rel="stylesheet"]')).toHaveAttribute('href', new RegExp(`^/dist/site-${theme}\\.css`));
    // The tab icon is the theme's too (docs/themes.md, "The tab icon").
    await expect(page.locator('link[rel="icon"]')).toHaveAttribute('href', new RegExp(`^/dist/icon-${theme}\\.svg`));
  });
}
