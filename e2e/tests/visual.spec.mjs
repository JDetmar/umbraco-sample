// Visual regression on the component fixtures (TST-11). Baselines are committed and were produced in the same pinned image (linux/amd64).
// Images are masked: fixture media point at files that do not exist (docs/components/README.md).
import { expect, expectTheme, test } from './fixtures.mjs';
import { pages } from './pages.mjs';

for (const { name, path, theme } of pages) {
  test(`${name} looks as approved`, async ({ page }) => {
    await page.goto(path);
    if (theme) await expectTheme(page, theme);
    // Lazy images below the fold may not have loaded when a full-page screenshot is taken, and an image without
    // intrinsic size collapses until it does, so the layout would depend on timing. Load every image first; a fixture
    // image that does not exist fails to decode, which is fine: it settles too.
    await page.evaluate(() =>
      Promise.all([...document.images].map((img) => {
        img.loading = 'eager';
        return img.decode().catch(() => undefined);
      })),
    );

    await expect(page).toHaveScreenshot(`${name}.png`, { fullPage: true, mask: [page.locator('img')] });
  });
}
