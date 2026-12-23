// The page header's background video (docs/components/page-header.md, "Background video"), on the real pages: when the
// video is requested and shown, that it stops by itself, the control that pauses and plays it, what the reader sees
// over it in every theme, and every case that keeps the still image. The script's own decisions are unit-tested in
// frontend/test/page-header-video.test.mjs; this proves a browser and the site carry them out.
//
// The seed videos are two seconds long, so a run of three plays would end by itself after six, on a clock of its own.
// Every test therefore plays them at a tenth of the speed, but for the one that waits for the run to end.
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from './fixtures.mjs';
import { contrast, emptyPointOf, hexOf, openBanner, paintedAt, rgbOf, textBoxesOf } from './banner.mjs';
import { themes, themeUrl } from './pages.mjs';

const everyField = '/fixture-page-header-video/';
const white = { path: '/fixture-page-header-video-white/', minimum: 4.5, opacity: '--scrim-text' };
const whiteTitleOnly = { path: '/fixture-page-header-video-title-only/', minimum: 3, opacity: '--scrim-title' };

const pauseName = 'Pause background video';
const playName = 'Play background video';
const videoOf = (page) => page.locator('.c-page-header video');
const controlOf = (page) => page.locator('.c-page-header__control');
const named = (page, name) => page.locator('.c-page-header').getByRole('button', { name, exact: true });

/** The addresses of every video the page has asked for, from now on. */
function videoRequests(page) {
  const requests = [];
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.endsWith('.mp4')) requests.push(request.url());
  });
  return requests;
}

/** From its first play on, every video on the page plays at this rate. */
const playAt = (page, rate) => page.addInitScript((value) => {
  window.videoRate = value;
  document.addEventListener('play', (event) => {
    event.target.playbackRate = window.videoRate;
  }, true);
}, rate);

test.beforeEach(({ page }) => playAt(page, 0.1));

/** Waits until the video is on screen and moving, slowly enough to be still playing whenever the test looks. */
async function playingSlowly(page) {
  await expect(named(page, pauseName)).toBeVisible();
  await expect(videoOf(page)).toBeVisible();
  expect(await videoOf(page).evaluate((video) => video.playbackRate)).toBe(0.1);
  await expect.poll(() => videoOf(page).evaluate((video) => !video.paused && video.currentTime > 0)).toBe(true);
}

const stateOf = (page) => videoOf(page).evaluate((video) => ({ paused: video.paused, time: video.currentTime }));

test.describe('playing', () => {
  test('the image is the largest paint, the video starts only after the load event, and nothing moves', async ({ page }) => {
    await page.goto(everyField);
    const boxes = () => page.evaluate(() => [...document.querySelectorAll('.c-page-header, .c-page-header__body > *, main > :nth-child(2), footer')]
      .map((element) => element.getBoundingClientRect()).map(({ x, y, width, height }) => [x, y, width, height]));
    const before = await boxes();
    await playingSlowly(page);

    expect(await boxes(), 'the banner and what follows it stay where they were').toEqual(before);
    const seen = await page.evaluate(async () => {
      const entries = (type) => new Promise((resolve) => {
        new PerformanceObserver((list) => resolve(list.getEntries())).observe({ type, buffered: true });
        // An observer with nothing buffered never calls back.
        setTimeout(() => resolve([]), 500);
      });
      const paints = await entries('largest-contentful-paint');
      const shifts = await entries('layout-shift');
      const [navigation] = performance.getEntriesByType('navigation');
      const videos = performance.getEntriesByType('resource').filter((entry) => new URL(entry.name).pathname.endsWith('.mp4'));
      return {
        largest: paints.at(-1)?.element?.className,
        shift: shifts.reduce((sum, entry) => sum + entry.value, 0),
        videos: videos.length,
        early: videos.filter((entry) => entry.startTime < navigation.loadEventStart).length,
      };
    });
    // A small clip never outranks a photograph drawn larger, so this holds the image to being the largest paint; that the
    // video cannot come first rests on the next checks: it is not even requested until the page has loaded.
    expect(seen.largest).toBe('c-page-header__image');
    expect(seen.shift).toBe(0);
    expect(seen.videos).toBeGreaterThan(0);
    expect(seen.early, 'videos requested before the load event').toBe(0);
  });

  test('it plays silently inside the image\'s box, out of the accessibility tree', async ({ page }) => {
    await page.goto(everyField);
    await playingSlowly(page);

    const state = await videoOf(page).evaluate((video) => ({
      muted: video.muted,
      inline: video.playsInline,
      controls: video.controls,
      fullscreen: document.fullscreenElement !== null,
      sound: video.webkitAudioDecodedByteCount,
      hidden: video.getAttribute('aria-hidden'),
      focusable: (video.focus(), document.activeElement === video),
      width: video.videoWidth,
    }));
    expect(state).toEqual({ muted: true, inline: true, controls: false, fullscreen: false, sound: 0, hidden: 'true', focusable: false, width: 160 });
    expect(await videoOf(page).boundingBox()).toEqual(await page.locator('.c-page-header__image').boundingBox());
    await expect(page.locator('h1')).toHaveCount(1);
    await expect(page.getByRole('img', { name: 'Abstract circles and bars in blue, orange and grey' }).first()).toBeAttached();
  });

  test('after three plays the image returns, and the control starts three more', async ({ page }) => {
    // Recorded in the page, so a slow machine cannot miss a state. Sped up, so two runs stay well inside the test's time.
    await playAt(page, 2);
    await page.addInitScript(() => {
      window.ends = 0;
      window.names = [];
      document.addEventListener('ended', () => { window.ends += 1; }, true);
      document.addEventListener('DOMContentLoaded', () => {
        const name = document.querySelector('.c-page-header__control .visually-hidden');
        const note = () => { if (window.names.at(-1) !== name.textContent) window.names.push(name.textContent); };
        note();
        new MutationObserver(note).observe(name, { childList: true, characterData: true, subtree: true });
      });
    });
    await page.goto(everyField);
    const names = [playName];
    for (const ends of [3, 6]) {
      await expect.poll(() => page.evaluate(() => window.ends), { timeout: 12_000 }).toBe(ends);
      await expect(named(page, playName)).toBeVisible();
      await expect(videoOf(page)).toBeHidden();
      await expect(page.locator('.c-page-header__image')).toBeVisible();
      names.push(pauseName, playName);
      expect(await page.evaluate(() => window.names), 'the control never offered to play during a run').toEqual(names);
      if (ends === 3) await controlOf(page).click();
    }
  });
});

test.describe('the control', () => {
  test('a click pauses the video on its frame and plays it from there', async ({ page }) => {
    await page.goto(everyField);
    await playingSlowly(page);

    await named(page, pauseName).click();
    await expect(named(page, playName)).toBeVisible();
    await expect(videoOf(page), 'the paused frame stays').toBeVisible();
    const paused = await stateOf(page);
    expect(paused.paused).toBe(true);
    expect(paused.time).toBeGreaterThan(0);
    expect(await controlOf(page).getAttribute('aria-pressed'), 'the name alone carries the state').toBeNull();

    await named(page, playName).click();
    await expect(named(page, pauseName)).toBeVisible();
    await expect.poll(async () => (await stateOf(page)).time).toBeGreaterThan(paused.time);
    expect((await stateOf(page)).paused).toBe(false);
  });

  test('the keyboard reaches it after the banner\'s link, and Enter and Space work it', async ({ page, isMobile }) => {
    test.skip(isMobile, 'keyboard focus is a desktop journey');
    await page.goto(everyField);
    await playingSlowly(page);

    const link = page.locator('.c-page-header__link a');
    for (let i = 0; i < 50 && !(await link.evaluate((el) => el === document.activeElement)); i++) {
      await page.keyboard.press('Tab');
    }
    await expect(link).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(controlOf(page)).toBeFocused();

    await page.keyboard.press('Enter');
    await expect(named(page, playName)).toBeFocused();
    expect((await stateOf(page)).paused).toBe(true);
    await page.keyboard.press('Space');
    await expect(named(page, pauseName)).toBeFocused();
    expect((await stateOf(page)).paused).toBe(false);
  });

  test('a pause is forgotten on the next page, and nothing is stored', async ({ page, context }) => {
    await page.goto(everyField);
    await playingSlowly(page);
    await named(page, pauseName).click();
    await expect(named(page, playName)).toBeVisible();
    expect(await page.evaluate(() => [localStorage.length, sessionStorage.length])).toEqual([0, 0]);
    expect(await context.cookies()).toEqual([]);

    await page.goto(white.path);
    await playingSlowly(page);
  });

  test('axe finds nothing while the video plays or while it is paused', async ({ page }) => {
    await page.goto(everyField);
    await playingSlowly(page);
    const violations = async () => (await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
      .analyze()).violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`);
    expect(await violations()).toEqual([]);
    await named(page, pauseName).click();
    await expect(named(page, playName)).toBeVisible();
    expect(await violations()).toEqual([]);
  });

  test('forced colours keep its edge and its icon', async ({ page }) => {
    await page.emulateMedia({ forcedColors: 'active' });
    await page.goto(white.path);
    await playingSlowly(page);
    const drawn = await controlOf(page).evaluate((button) => {
      const style = getComputedStyle(button);
      const icon = getComputedStyle(button.querySelector('.c-page-header__pause-icon'));
      return { adjust: style.forcedColorAdjust, edge: style.borderTopColor, width: parseFloat(style.borderTopWidth), ground: style.backgroundColor, icon: icon.fill, shown: icon.display };
    });
    expect(drawn.adjust).toBe('auto');
    expect(drawn.width).toBeGreaterThanOrEqual(1);
    expect(drawn.shown).not.toBe('none');
    expect(contrast(rgbOf(drawn.icon), rgbOf(drawn.ground))).toBeGreaterThanOrEqual(4.5);
    expect(contrast(rgbOf(drawn.edge), rgbOf(drawn.ground))).toBeGreaterThanOrEqual(3);
  });
});

test.describe('the image stays', () => {
  test('without script nothing is requested and no control is shown', async ({ browser }) => {
    const context = await browser.newContext({ javaScriptEnabled: false });
    const page = await context.newPage();
    const requests = videoRequests(page);
    await page.goto(new URL(everyField, test.info().project.use.baseURL).href, { waitUntil: 'networkidle' });
    await expect(page.locator('.c-page-header__image')).toBeVisible();
    await expect(videoOf(page)).toBeHidden();
    await expect(controlOf(page)).toBeHidden();
    expect(requests).toEqual([]);
    await context.close();
  });

  for (const [preference, prepare] of [
    ['reduced motion', (page) => page.emulateMedia({ reducedMotion: 'reduce' })],
    // No browser setting for it that Playwright can reach (research R11).
    ['save-data', (page) => page.addInitScript(() => Object.defineProperty(navigator, 'connection', { value: { saveData: true } }))],
  ]) {
    test(`with ${preference} the video is requested only when the visitor plays it`, async ({ page }) => {
      const requests = videoRequests(page);
      await prepare(page);
      await page.goto(everyField, { waitUntil: 'networkidle' });
      await expect(named(page, playName)).toBeVisible();
      await expect(videoOf(page)).toBeHidden();
      expect(requests).toEqual([]);

      await named(page, playName).click();
      await playingSlowly(page);
      expect(requests.length).toBeGreaterThan(0);
    });
  }

  test('in print, whatever the video was doing', async ({ page }) => {
    await page.goto(everyField);
    await playingSlowly(page);
    await page.emulateMedia({ media: 'print' });
    await expect(videoOf(page)).toBeHidden();
    await expect(controlOf(page)).toBeHidden();
    await expect(page.locator('.c-page-header__image')).toBeVisible();
  });

  test('turning reduced motion on pauses a video that is playing', async ({ page }) => {
    await page.goto(everyField);
    await playingSlowly(page);
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await expect(named(page, playName)).toBeVisible();
    expect((await stateOf(page)).paused).toBe(true);
  });

  for (const [failure, handle] of [
    ['cannot be fetched', (route) => route.abort()],
    ['cannot be decoded', (route) => route.fulfill({ status: 200, contentType: 'video/mp4', body: 'not a video' })],
  ]) {
    test(`a video that ${failure} leaves the header as if it had none`, async ({ page }) => {
      const errors = [];
      page.on('pageerror', (error) => errors.push(error.message));
      await page.route('**/*.mp4', handle);
      const requested = page.waitForRequest('**/*.mp4');
      await page.goto(everyField);
      await requested;
      await expect.poll(() => videoOf(page).evaluate((video) => video.error !== null)).toBe(true);
      await expect(controlOf(page)).toBeHidden();
      await expect(videoOf(page)).toBeHidden();
      await expect(page.locator('.c-page-header__image')).toBeVisible();
      expect(errors).toEqual([]);
    });
  }
});

for (const theme of themes) {
  test.describe(`over the video (${theme})`, () => {
    for (const fixture of [white, whiteTitleOnly]) {
      test(`${fixture.path}: the title is at least ${fixture.minimum}:1 against the overlay on a white frame`, async ({ page }) => {
        const banner = await openBanner(page, theme, fixture.path);
        await playingSlowly(page);

        const [strength, scrim] = await page.evaluate((property) => {
          const root = getComputedStyle(document.documentElement);
          return [Number(root.getPropertyValue(property)), root.getPropertyValue('--color-scrim')];
        }, fixture.opacity);
        expect(Number(await banner.evaluate((el) => getComputedStyle(el, '::before').opacity))).toBe(strength);
        // The worst case: the scrim over white, as the token test blends it.
        const painted = await paintedAt(page, ...await emptyPointOf(banner));
        const expected = hexOf(scrim).map((channel) => Math.round(255 * (1 - strength) + channel * strength));
        painted.forEach((channel, i) => expect(Math.abs(channel - expected[i]), `painted rgb(${painted}), expected rgb(${expected})`).toBeLessThanOrEqual(3));
        expect((await stateOf(page)).paused, 'measured while it played').toBe(false);

        const title = rgbOf(await page.locator('.c-page-header__title').evaluate((el) => getComputedStyle(el).color));
        expect(contrast(title, painted), `title rgb(${title}) on painted rgb(${painted})`).toBeGreaterThanOrEqual(fixture.minimum);
      });
    }

    test('the video is what is painted, under the same overlay as the image', async ({ page }) => {
      const banner = await openBanner(page, theme, everyField);
      await playingSlowly(page);

      // A point at the banner's edge, clear of text, in the upper half of the clip, which is one colour
      // (scripts/seed-video.mjs, TWO_TONE).
      const box = await banner.boundingBox();
      const painted = await paintedAt(page, Math.round(box.x + 6), Math.round(box.y + box.height * 0.3));
      const [strength, scrim] = await page.evaluate(() => {
        const root = getComputedStyle(document.documentElement);
        return [Number(root.getPropertyValue('--scrim-text')), root.getPropertyValue('--color-scrim')];
      });
      const expected = hexOf(scrim).map((channel, i) => Math.round([31, 78, 121][i] * (1 - strength) + channel * strength));
      // Video colours are rounded on the way to YCbCr and back.
      painted.forEach((channel, i) => expect(Math.abs(channel - expected[i]), `painted rgb(${painted}), expected rgb(${expected})`).toBeLessThanOrEqual(4));
    });

    test('the control is legible on its own ground, over any frame, with a focus ring', async ({ page, isMobile }) => {
      for (const path of [white.path, everyField]) {
        const banner = await openBanner(page, theme, path);
        await playingSlowly(page);
        const style = await controlOf(page).evaluate((button) => {
          const computed = getComputedStyle(button);
          return { icon: getComputedStyle(button.querySelector('.c-page-header__pause-icon')).fill, ground: computed.backgroundColor, edge: computed.borderTopColor };
        });
        const [icon, ground, edge] = [style.icon, style.ground, style.edge].map(rgbOf);
        expect(contrast(icon, ground), 'icon on its ground').toBeGreaterThanOrEqual(4.5);

        const box = await controlOf(page).boundingBox();
        const around = await paintedAt(page, Math.round(box.x - 6), Math.round(box.y + box.height / 2));
        expect(Math.max(contrast(edge, around), contrast(ground, around)), `edge rgb(${edge}) or ground rgb(${ground}) on rgb(${around})`).toBeGreaterThanOrEqual(3);
        expect(await banner.evaluate((el, { x, y }) => el.contains(document.elementFromPoint(x, y)), { x: box.x - 6, y: box.y + box.height / 2 })).toBe(true);
      }

      if (isMobile) return;
      // From the banner's link, so :focus-visible applies as it does for a real keyboard user.
      await page.locator('.c-page-header__link a').focus();
      await page.keyboard.press('Tab');
      await expect(controlOf(page)).toBeFocused();
      const ring = await controlOf(page).evaluate((button) => {
        const computed = getComputedStyle(button);
        return { colour: computed.outlineColor, style: computed.outlineStyle, width: parseFloat(computed.outlineWidth), ground: computed.backgroundColor, offset: parseFloat(computed.outlineOffset) };
      });
      expect(ring.style).toBe('solid');
      expect(ring.width).toBeGreaterThanOrEqual(2);
      expect(ring.offset, 'inside the control, where the ground is known').toBeLessThan(0);
      expect(contrast(rgbOf(ring.colour), rgbOf(ring.ground))).toBeGreaterThanOrEqual(3);
    });

    test('the control is large enough, inside the banner and clear of the text at every size', async ({ page, isMobile }) => {
      // 640 by 400 is a 1280 by 800 window at 200% zoom. The phone project keeps its own size.
      const sizes = isMobile ? [null] : [{ width: 320, height: 640 }, { width: 640, height: 400 }, { width: 1280, height: 800 }];
      for (const size of sizes) {
        if (size) await page.setViewportSize(size);
        const banner = await openBanner(page, theme, white.path);
        await expect(controlOf(page)).toBeVisible();
        const text = await banner.evaluate(textBoxesOf);
        expect(text.length).toBeGreaterThan(0);
        const [control, image] = await banner.evaluate((el) => ['.c-page-header__control', '.c-page-header__image'].map((selector) => {
          const { left, top, right, bottom } = el.querySelector(selector).getBoundingClientRect();
          return { left, top, right, bottom };
        }));
        const at = JSON.stringify(size ?? 'phone');
        expect(Math.min(control.right - control.left, control.bottom - control.top), at).toBeGreaterThanOrEqual(24);
        expect(control.left >= image.left && control.right <= image.right && control.top >= image.top && control.bottom <= image.bottom, `${at}: inside the banner`).toBe(true);
        const covered = text.filter((box) => box.left < control.right && box.right > control.left && box.top < control.bottom && box.bottom > control.top);
        expect(covered, `${at}: text under the control`).toEqual([]);
      }
    });

    test('with a hidden title and no text there is no overlay, and the control keeps its own ground', async ({ page }) => {
      // The class a hidden title renders with (ContentComponentFixtureTests), over the white video: no fixture holds the
      // two together, so the title-only page is changed here.
      const banner = await openBanner(page, theme, whiteTitleOnly.path);
      await page.locator('.c-page-header__title').evaluate((title) => {
        title.className = 'visually-hidden';
      });
      await playingSlowly(page);

      await expect(page.locator('h1')).toHaveCount(1);
      await expect(page.locator('h1.visually-hidden')).toHaveCount(1);
      expect(await banner.evaluate((el) => getComputedStyle(el, '::before').content)).toBe('none');
      const box = await controlOf(page).boundingBox();
      const around = await paintedAt(page, Math.round(box.x - 6), Math.round(box.y + box.height / 2));
      expect(Math.min(...around), `rgb(${around}) is the white frame itself`).toBeGreaterThanOrEqual(252);
      const ground = rgbOf(await controlOf(page).evaluate((button) => getComputedStyle(button).backgroundColor));
      expect(contrast(ground, around)).toBeGreaterThanOrEqual(3);
    });
  });
}
