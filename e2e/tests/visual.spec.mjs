// Visual regression on the component fixtures (TST-11). Baselines are committed and were produced in the same pinned image (linux/amd64).
// Images are masked, apart from the page header's: its text is drawn over it, and a mask would hide the text too. Its
// photographs are drawn by scripts/seed-images.mjs, so they are the same on every run (docs/components/page-header.md).
import { expect, expectTheme, test } from './fixtures.mjs';
import { flagshipTheme, pages } from './pages.mjs';

// The baselines can show a change of text weight only if the fonts the page falls back to have bold faces in the
// pinned image. e2e/fonts.conf puts the image's Liberation fonts first for the generic families; if an image update or a
// change there brings back a family without bold, bold and regular text measure the same and this fails. Those fonts
// have no faces between regular and bold, so weights within 500 or less, or within 600 or more, still look alike; the
// type record (type-styles.spec.mjs) fails on those instead.
test('the generic families the stylesheets fall back to render bold as bold', async ({ page }) => {
  await page.goto('/fixture-empty/');
  const widths = await page.evaluate(() => {
    const context = document.createElement('canvas').getContext('2d');
    const measure = (font) => {
      context.font = font;
      return context.measureText('Weights render as on devices').width;
    };
    return Object.fromEntries(['system-ui', 'sans-serif', 'serif'].map((family) => [family, [measure(`400 20px ${family}`), measure(`700 20px ${family}`)]]));
  });
  for (const [family, [regular, bold]] of Object.entries(widths)) {
    expect(bold, `${family}: bold is wider than regular`).toBeGreaterThan(regular * 1.02);
  }
});

for (const { name, path, theme, reducedMotion } of pages) {
  test(`${name} looks as approved`, async ({ page }) => {
    if (reducedMotion) await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.goto(path);
    await expectTheme(page, theme ?? flagshipTheme);
    // Lazy images below the fold may not have loaded when a full-page screenshot is taken, and an image without
    // intrinsic size collapses until it does, so the layout would depend on timing. Load every image first; a fixture
    // image that does not exist fails to decode, which is fine: it settles too.
    await page.evaluate(() =>
      Promise.all([...document.images].map((img) => {
        img.loading = 'eager';
        return img.decode().catch(() => undefined);
      })),
    );

    await expect(page).toHaveScreenshot(`${name}.png`, { fullPage: true, mask: [page.locator('img:not(.c-page-header__image)')] });
  });
}
