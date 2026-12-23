// Automated accessibility checks in the gate (TST-13, ES-036): WCAG 2.2 A and AA rules on every page, plus the
// landmark and heading best-practice rules that axe does not tag as WCAG.
import AxeBuilder from '@axe-core/playwright';
import { expect, expectTheme, test } from './fixtures.mjs';
import { flagshipTheme, pages, themedScanPages } from './pages.mjs';

// Every seeded page, and in every other theme the page with every block, the form and one page of each template
// (pages.mjs).
for (const { name, path, theme, reducedMotion } of [...pages, ...themedScanPages]) {
  test(`${name} has no WCAG 2.2 A/AA or landmark and heading violations`, async ({ page }) => {
    if (reducedMotion) await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.goto(path);
    await expectTheme(page, theme ?? flagshipTheme);

    const results = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
      .analyze();

    const summary = results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(' ')).join(', ')})`);
    expect(summary).toEqual([]);
  });
}
