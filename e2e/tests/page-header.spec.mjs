// The page header with its title on an image (docs/components/page-header.md), rendered in every theme. axe cannot
// judge text over an image (it reports such nodes as incomplete), so this is the gate for what the reader sees: the
// colour the browser actually paints over the all-white photograph, the worst case for light text, against the title's
// colour; the title's size; the banner covering its text on a phone; the hidden title; and the link's focus ring.
// frontend/test/tokens.test.mjs proves the same pairs from the tokens over every photograph; this proves the page uses them.
import { expect, expectTheme, test } from './fixtures.mjs';
import { themes, themeUrl } from './pages.mjs';

const onImage = { path: '/fixture-page-header-on-image/', minimum: 4.5, opacity: '--scrim-text' };
const titleOnly = { path: '/fixture-page-header-title-only/', minimum: 3, opacity: '--scrim-title' };
const hiddenTitle = '/fixture-page-header-hidden-title/';

// WCAG 2.2 relative luminance and contrast of 8-bit sRGB colours, as the success criteria define them.
const luminance = (rgb) => {
  const [r, g, b] = rgb.map((v) => v / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const contrast = (a, b) => {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
};
// An opaque sRGB colour as getComputedStyle serializes it: rgb(r, g, b); rgba(...) means alpha < 1.
const rgbOf = (css) => {
  const match = css.trim().match(/^rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)$/);
  if (!match) throw new Error(`not an opaque rgb colour: ${css}`);
  return match.slice(1).map(Number);
};
// An opaque colour token as the stylesheet carries it: #rrggbb, or #rgb where the minifier shortened it.
const hexOf = (value) => {
  const match = value.trim().match(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i);
  if (!match) throw new Error(`not an opaque hex colour: ${value}`);
  const hex = match[1];
  const pairs = hex.length === 3 ? [...hex].map((digit) => digit + digit) : hex.match(/../g);
  return pairs.map((pair) => parseInt(pair, 16));
};

/** The colour the browser painted at one point of the window, read from a screenshot of that point. */
async function paintedAt(page, x, y) {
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
async function open(page, theme, path) {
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
async function emptyPointOf(banner) {
  const box = await banner.boundingBox();
  return [Math.round(box.x + box.width / 2), Math.round(box.y + box.height - 12)];
}

for (const theme of themes) {
  test.describe(`the page header on an image (${theme})`, () => {
    for (const fixture of [onImage, titleOnly]) {
      test(`${fixture.path}: the title is at least ${fixture.minimum}:1 against the overlay on a white photograph`, async ({ page }) => {
        const banner = await open(page, theme, fixture.path);

        // The overlay is drawn, at the strength the banner's text calls for.
        const overlay = await banner.evaluate((el, property) => ({
          opacity: getComputedStyle(el, '::before').opacity,
          token: getComputedStyle(document.documentElement).getPropertyValue(property).trim(),
        }), fixture.opacity);
        expect(Number(overlay.opacity)).toBe(Number(overlay.token));

        // What is painted is the scrim over the white photograph, channel by channel as the token test blends it, so
        // the measurement below is of the worst case and not of something darker.
        const [x, y] = await emptyPointOf(banner);
        const painted = await paintedAt(page, x, y);
        const scrim = hexOf(await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--color-scrim')));
        const expected = scrim.map((channel) => Math.round(255 * (1 - Number(overlay.token)) + channel * Number(overlay.token)));
        painted.forEach((channel, i) => expect(Math.abs(channel - expected[i]), `painted rgb(${painted}), expected rgb(${expected})`).toBeLessThanOrEqual(2));

        // Every piece of text on the image is on-image, so the title stands for all of it.
        const onImageColour = hexOf(await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--color-on-image')));
        const colours = await banner.locator('.c-page-header__body :is(p, h1, a)').evaluateAll((elements) =>
          elements.map((el) => `${el.tagName.toLowerCase()}.${el.className}: ${getComputedStyle(el).color}`));
        expect(colours.length).toBeGreaterThan(0);
        for (const colour of colours) {
          expect(rgbOf(colour.split(': ')[1]), colour).toEqual(onImageColour);
        }

        const title = rgbOf(await page.locator('.c-page-header__title').evaluate((el) => getComputedStyle(el).color));
        const ratio = contrast(title, painted);
        expect(ratio, `title rgb(${title}) on painted rgb(${painted}) is ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(fixture.minimum);
      });
    }

    test('the title alone on the image is large text at 320 and 1280 pixels wide', async ({ page, isMobile }) => {
      test.skip(isMobile, 'the viewport is set here, so the desktop project alone runs it');
      for (const width of [320, 1280]) {
        await page.setViewportSize({ width, height: 800 });
        await open(page, theme, titleOnly.path);
        const { size, weight } = await page.locator('.c-page-header__title').evaluate((el) => ({
          size: parseFloat(getComputedStyle(el).fontSize),
          weight: Number(getComputedStyle(el).fontWeight),
        }));
        // WCAG large text: 18 points (24 px), or 14 points (18.66 px) when bold.
        expect(size >= 24 || (size >= 18.66 && weight >= 700), `${width}px: ${size}px at weight ${weight}`).toBe(true);
      }
    });

    test('on a phone the image and the overlay cover the whole banner, all its text included', async ({ page, isMobile }) => {
      test.skip(!isMobile, 'the phone project runs it');
      const banner = await open(page, theme, onImage.path);

      const layout = await banner.evaluate((el) => {
        const box = (rect) => [rect.left, rect.top, rect.right, rect.bottom].map(Math.round);
        const image = el.querySelector('.c-page-header__image').getBoundingClientRect();
        const overlay = getComputedStyle(el, '::before');
        // Painted text only: a visually hidden note is clipped to nothing, but its line box still reaches past the edge.
        const walker = document.createTreeWalker(el.querySelector('.c-page-header__body'), NodeFilter.SHOW_TEXT);
        const text = [];
        for (let node = walker.nextNode(); node; node = walker.nextNode()) {
          if (node.parentElement.closest('.visually-hidden')) continue;
          const range = document.createRange();
          range.selectNodeContents(node);
          text.push(...[...range.getClientRects()].filter((rect) => rect.width > 0 && rect.height > 0));
        }
        return {
          banner: box(el.getBoundingClientRect()),
          image: box(image),
          overlay: [overlay.position, overlay.top, overlay.right, overlay.bottom, overlay.left],
          title: box(el.querySelector('.c-page-header__title').getBoundingClientRect()),
          textOffImage: text.filter((rect) => rect.left < image.left || rect.right > image.right || rect.top < image.top || rect.bottom > image.bottom).length,
          height: el.getBoundingClientRect().height,
          minHeight: parseFloat(getComputedStyle(el).minHeight),
        };
      });
      expect(layout.height, 'the long text makes the banner taller than its least height, so wrapped text is checked').toBeGreaterThan(layout.minHeight);
      expect(layout.image, 'the image fills the banner').toEqual(layout.banner);
      expect(layout.overlay, 'the overlay fills the banner').toEqual(['absolute', '0px', '0px', '0px', '0px']);
      expect(layout.textOffImage, 'no line of text is off the image').toBe(0);
      expect(layout.title[1]).toBeGreaterThanOrEqual(layout.image[1]);
      expect(layout.title[3]).toBeLessThanOrEqual(layout.image[3]);
    });

    test('a hidden title is the page\'s one h1 for assistive technology, not drawn, and leaves no overlay', async ({ page }) => {
      const banner = await open(page, theme, hiddenTitle);

      const heading = page.getByRole('heading', { level: 1, name: 'Page header fixture: a hidden title' });
      await expect(heading).toHaveCount(1);
      await expect(page.locator('h1')).toHaveCount(1);
      const box = await heading.boundingBox();
      expect(box.width * box.height, 'the title is not drawn').toBeLessThanOrEqual(1);
      expect(await banner.evaluate((el) => getComputedStyle(el, '::before').content)).toBe('none');
    });

    test('the link on the image is underlined and its focus ring is the on-image colour, at least 3:1', async ({ page, isMobile }) => {
      test.skip(isMobile, 'keyboard focus is a desktop journey');
      const banner = await open(page, theme, onImage.path);

      // Reach the link by keyboard, so :focus-visible applies as it does for a real keyboard user.
      const link = banner.locator('.c-page-header__link a');
      for (let i = 0; i < 50 && !(await link.evaluate((el) => el === document.activeElement)); i++) {
        await page.keyboard.press('Tab');
      }
      await expect(link).toBeFocused();

      const onImageColour = hexOf(await page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--color-on-image')));
      const style = await link.evaluate((el) => {
        const computed = getComputedStyle(el);
        return { colour: computed.color, line: computed.textDecorationLine, ring: computed.outlineColor, ringStyle: computed.outlineStyle };
      });
      expect({
        colour: rgbOf(style.colour),
        line: style.line,
        ring: rgbOf(style.ring),
        ringStyle: style.ringStyle,
      }).toEqual({ colour: onImageColour, line: 'underline', ring: onImageColour, ringStyle: 'solid' });

      const [x, y] = await emptyPointOf(banner);
      const painted = await paintedAt(page, x, y);
      const ratio = contrast(rgbOf(style.ring), painted);
      expect(ratio, `ring ${style.ring} on painted rgb(${painted}) is ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(3);
    });
  });
}
