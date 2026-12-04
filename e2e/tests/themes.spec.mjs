// Every theme is rendered (docs/themes.md): each theme's hostname serves the flagship in that theme, so the axe scans
// and baselines named after a theme (pages.mjs, visual-states.spec.mjs) really show it. Without this, a hostname the
// AppHost does not map would fall back to spruce, and its baselines would be approved as spruce under another name.
import { expect, test } from './fixtures.mjs';
import { themes, themeUrl } from './pages.mjs';

for (const theme of themes) {
  test(`the fixture with every component links the ${theme} stylesheet`, async ({ page }) => {
    await page.goto(themeUrl(theme, '/fixture-maximal/'));
    await expect(page.locator('link[rel="stylesheet"]')).toHaveAttribute('href', new RegExp(`^/dist/site-${theme}\\.css`));
  });
}
