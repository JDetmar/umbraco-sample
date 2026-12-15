// Reflow (WCAG 2.2 SC 1.4.10, TST-13): at 320 CSS pixels wide, the width of a phone at 400% zoom on a 1280px screen,
// content fits without scrolling sideways. axe does not check this, and a theme can break it: its heading font, its
// tracking and its chrome rules change how wide a line or a header is. So it is checked in every theme, on the page
// with every page block, the form and the home page with its full header. A table may scroll inside its own box (a
// two-dimensional layout is exempt), but the page itself may not. The page header centred on an image, with the longest
// text, is checked too, and every text box of its banner must lie on its image (docs/components/page-header.md). It runs
// with the seeded content and the e2e image's fonts, which stand in for every theme's named fonts but harbour's; headings
// break long words (base.css), so a wider font on a device does not push the page sideways either.
import { expect, expectTheme, test } from './fixtures.mjs';
import { formPage, themes, themeUrl } from './pages.mjs';

const onImage = '/fixture-page-header-on-image/';

test.use({ viewport: { width: 320, height: 640 } });
test.skip(({ isMobile }) => isMobile, 'the viewport is set here, so the desktop project alone runs it');

for (const theme of themes) {
  for (const path of ['/', '/fixture-maximal/', formPage.path, onImage]) {
    test(`${path} reflows at 320 pixels wide without scrolling sideways (${theme})`, async ({ page }) => {
      await page.goto(themeUrl(theme, path));
      await expectTheme(page, theme);

      const overflow = await page.evaluate(() => {
        const width = document.documentElement.clientWidth;
        // For the failure message only: the first few elements that reach past the right edge and are not clipped by a
        // box of their own, such as the table's scrolling region.
        const clipped = (el) => {
          for (let up = el.parentElement; up && up !== document.body; up = up.parentElement) {
            if (getComputedStyle(up).overflowX !== 'visible') return true;
          }
          return false;
        };
        const wide = [...document.querySelectorAll('body *')]
          .filter((el) => el.getBoundingClientRect().right > width + 1 && !clipped(el))
          .slice(0, 5)
          .map((el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')}`);
        const hidden = [document.documentElement, document.body].some((el) => getComputedStyle(el).overflowX !== 'visible');
        return { scrollWidth: document.documentElement.scrollWidth, width, wide, hidden };
      });
      // A page that hides its own sideways overflow would pass the width check while cutting content off.
      expect(overflow.hidden, 'the page hides sideways overflow').toBe(false);
      expect(overflow.scrollWidth, `the page scrolls sideways; widest elements: ${overflow.wide.join(', ')}`).toBeLessThanOrEqual(overflow.width);

      if (path === onImage) {
        const outside = await page.locator('.c-page-header').evaluate((banner) => {
          const image = banner.querySelector('.c-page-header__image').getBoundingClientRect();
          // Painted text only: a visually hidden note, such as "(opens in a new tab)", is clipped to nothing, but its
          // line box still reaches past the edge.
          const walker = document.createTreeWalker(banner.querySelector('.c-page-header__body'), NodeFilter.SHOW_TEXT);
          const boxes = [];
          for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            if (node.parentElement.closest('.visually-hidden')) continue;
            const range = document.createRange();
            range.selectNodeContents(node);
            boxes.push(...range.getClientRects());
          }
          return boxes
            .filter((box) => box.width > 0 && box.height > 0)
            .filter((box) => box.left < image.left - 0.5 || box.right > image.right + 0.5 || box.top < image.top - 0.5 || box.bottom > image.bottom + 0.5)
            .map((box) => `${Math.round(box.left)},${Math.round(box.top)} ${Math.round(box.width)}×${Math.round(box.height)}`);
        });
        expect(outside, 'text boxes of the banner that are not on its image').toEqual([]);
      }
    });
  }
}
