// What the page header's specs share: opening a banner on its image, the colour the browser paints at a point, and
// WCAG contrast (page-header.spec.mjs, page-header-video.spec.mjs, reflow.spec.mjs).
import { expect, expectTheme } from './fixtures.mjs';
import { themeUrl } from './pages.mjs';

// WCAG 2.2 relative luminance and contrast of 8-bit sRGB colours, as the success criteria define them.
const luminance = (rgb) => {
  const [r, g, b] = rgb.map((v) => v / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
export const contrast = (a, b) => {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
};
// An opaque sRGB colour as getComputedStyle serializes it: rgb(r, g, b); rgba(...) means alpha < 1.
export const rgbOf = (css) => {
  const match = css.trim().match(/^rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)$/);
  if (!match) throw new Error(`not an opaque rgb colour: ${css}`);
  return match.slice(1).map(Number);
};
// An opaque colour token as the stylesheet carries it: #rrggbb, or #rgb where the minifier shortened it.
export const hexOf = (value) => {
  const match = value.trim().match(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i);
  if (!match) throw new Error(`not an opaque hex colour: ${value}`);
  const hex = match[1];
  const pairs = hex.length === 3 ? [...hex].map((digit) => digit + digit) : hex.match(/../g);
  return pairs.map((pair) => parseInt(pair, 16));
};

/** The colour the browser painted at one point of the window, read from a screenshot of that point. */
export async function paintedAt(page, x, y) {
  const png = await page.screenshot({ clip: { x, y, width: 1, height: 1 } });
  // Decoded in a blank page, which no content security policy governs, so the site's own policy stays as it is.
  const blank = await page.context().newPage();
  try {
    return await blank.evaluate(async (data) => {
      const image = new Image();
      image.src = `data:image/png;base64,${data}`;
      await image.decode();
      const canvas = document.createElement('canvas');
      canvas.width = 1;
      canvas.height = 1;
      const context = canvas.getContext('2d');
      context.drawImage(image, 0, 0, 1, 1, 0, 0, 1, 1);
      return [...context.getImageData(0, 0, 1, 1).data].slice(0, 3);
    }, png.toString('base64'));
  } finally {
    await blank.close();
  }
}

/**
 * Opens a fixture in a theme with every image decoded, so the banner shows its photograph and not the scrim colour.
 * A photograph that failed to load would leave the scrim colour behind the text, which passes any contrast check, so
 * the banner's photograph must have loaded.
 */
export async function openBanner(page, theme, path) {
  await page.goto(themeUrl(theme, path));
  await expectTheme(page, theme);
  await page.evaluate(() => Promise.all([...document.images].map((img) => img.decode().catch(() => undefined))));
  const loaded = await page.locator('.c-page-header__image').evaluate((img) => img.complete && img.naturalWidth > 0);
  expect(loaded, 'the banner photograph loaded').toBe(true);
  const banner = page.locator('.c-page-header');
  await banner.scrollIntoViewIfNeeded();
  return banner;
}

/** A point of the banner with no text over it: the middle of its bottom padding, below every line of text. */
export async function emptyPointOf(banner) {
  const box = await banner.boundingBox();
  return [Math.round(box.x + box.width / 2), Math.round(box.y + box.height - 12)];
}

/**
 * Runs in the page: the boxes of the banner's painted text, line by line. A visually hidden note, such as "(opens in a
 * new tab)", is clipped to nothing, but its line box still reaches past the edge, so it is left out.
 */
export function textBoxesOf(banner) {
  const walker = document.createTreeWalker(banner.querySelector('.c-page-header__body'), NodeFilter.SHOW_TEXT);
  const boxes = [];
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    if (node.parentElement.closest('.visually-hidden')) continue;
    const range = document.createRange();
    range.selectNodeContents(node);
    for (const { left, top, right, bottom, width, height } of range.getClientRects()) {
      if (width > 0 && height > 0) boxes.push({ left, top, right, bottom });
    }
  }
  return boxes;
}
