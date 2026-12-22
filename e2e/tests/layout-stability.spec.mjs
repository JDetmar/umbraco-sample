// Layout stability while a page arrives (TST-14: the cumulative layout shift budget in lighthouserc.cjs). The browser
// paints a page before all of its HTML has arrived: as soon as the stylesheet is in, whenever the parser waits for more
// bytes or yields. Whatever is on screen then must stay where it is as the rest arrives, or the page shifts. A filter
// row whose fields shared the row out between them did that: painted with two of its three fields, the second field
// sat in the middle and jumped a quarter of the window sideways when the third arrived, and the page, still shorter
// than the window, gained a scrollbar in the same frame and moved everything sideways with it. Lighthouse scored that
// 0.177 against a budget of 0.1, now and then, as the paint happened to fall there.
//
// This checks each point where an element has just started or just ended, without depending on when a paint falls.
// It loads the finished page, then takes it back to each such point by removing every node after it: what is left is
// exactly what the parser had built then. At each point no element in the window may stand anywhere but where it ends
// up. Points inside a text are not checked: a word that arrives can still wrap a line, as text does. Nor is a web font
// that swaps in: the reference page already has its fonts.
//
// Script is off: the site module runs only once the whole page has been parsed (a module script is deferred), so the
// page as it arrives is the page without it, and the module itself must move nothing (docs/components/site-chrome.md).
import { expect, expectTheme, test } from './fixtures.mjs';
import { launchOptions } from '../launch-options.mjs';
import { flagshipTheme, pages } from './pages.mjs';

// Classic scrollbars, which take room from the page as on Windows: Playwright hides them in headless Chromium by
// default, and so would hide a page that moves sideways when its scrollbar appears. The phone project keeps overlay
// scrollbars, as phones have.
test.use({ javaScriptEnabled: false, launchOptions: { ...launchOptions, ignoreDefaultArgs: ['--hide-scrollbars'] } });

// Parts of components that still move as the page arrives, known limits recorded on TST-14 (docs/traceability.md).
// Each is a design choice that a fix would change, so each waits for the owner. Elements inside them are not checked.
const knownMovers = [
  // The hero and media-and-text centre their text on the image beside it, so the text rises as its later lines arrive.
  // Their images are checked.
  '.c-hero__body',
  '.c-media-text__body',
  // auto-fit columns share the row out between the figures, so a figure moves when the next one arrives.
  '.c-key-figures__list',
  // On a short page the footer meets the bottom of the window, so it rises as its own content arrives.
  '.c-footer',
];

/** Runs in the page: every element in the window that stands elsewhere at some point while the page arrives. */
function movesWhileArriving(exempt) {
  const describe = (element) =>
    element.tagName.toLowerCase() + (element.id ? `#${element.id}` : '') + [...element.classList].map((name) => `.${name}`).join('');
  const elements = [...document.body.querySelectorAll('*')].filter((element) => !exempt.some((selector) => element.closest(selector)));
  const final = new Map(elements.map((element) => [element, element.getBoundingClientRect()]));

  // Every node in document order, and for each element the point where it ends (the position of its last node) and the
  // point where it starts (the element alone, none of its content yet). A start whose first content is text, directly
  // or through first children (a list item, its link, then the link's words), is that text arriving, which is not
  // checked: such an element differs from its next state only by words.
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT);
  const nodes = [];
  while (walker.nextNode()) nodes.push(walker.currentNode);
  const position = new Map(nodes.map((node, i) => [node, i]));
  const firstContent = (node) =>
    [...node.childNodes].find((child) => child.nodeType === Node.ELEMENT_NODE || (child.nodeType === Node.TEXT_NODE && child.textContent.trim()));
  const startsWithText = (element) => {
    let first = firstContent(element);
    while (first?.nodeType === Node.ELEMENT_NODE) first = firstContent(first);
    return first?.nodeType === Node.TEXT_NODE;
  };
  const points = new Set();
  for (const element of document.body.querySelectorAll('*')) {
    if (!startsWithText(element)) points.add(position.get(element));
    let last = element;
    while (last.lastChild) last = last.lastChild;
    points.add(position.get(last));
  }

  const moves = new Map();
  let present = nodes.length;
  for (const point of [...points].sort((a, b) => b - a)) {
    while (present - 1 > point) nodes[--present].remove();
    const arrived = nodes[point].nodeType === Node.ELEMENT_NODE ? nodes[point] : nodes[point].parentElement;
    for (const element of elements) {
      if (!element.isConnected) continue;
      const before = element.getBoundingClientRect();
      const after = final.get(element);
      // Only what paints in the window counts, as it does for the layout shift score: an empty or one-pixel box (a
      // visually hidden label) shows nothing, and a box below the window is not seen moving.
      if (before.width * before.height <= 1 || after.width * after.height <= 1) continue;
      if (Math.min(before.top, after.top) >= window.innerHeight) continue;
      const distance = Math.max(Math.abs(before.left - after.left), Math.abs(before.top - after.top));
      const key = describe(element);
      if (distance > 0.5 && !(moves.get(key)?.distance >= distance)) {
        moves.set(key, {
          element: key,
          distance: Math.round(distance),
          whileArriving: [Math.round(before.left), Math.round(before.top)],
          final: [Math.round(after.left), Math.round(after.top)],
          justArrived: arrived ? describe(arrived) : 'body',
        });
      }
    }
  }
  return [...moves.values()].sort((a, b) => b.distance - a.distance);
}

for (const { name, path, theme } of pages) {
  test(`${name} keeps what is on screen still while the page arrives`, async ({ page }) => {
    await page.goto(path);
    await expectTheme(page, theme ?? flagshipTheme);
    // The finished page is the reference, so it must be finished: every image settled (as in visual.spec.mjs; a fixture
    // image that does not exist fails to decode, which settles it too) and the theme's fonts in.
    await page.evaluate(() =>
      Promise.all([
        ...[...document.images].map((img) => {
          img.loading = 'eager';
          return img.decode().catch(() => undefined);
        }),
        document.fonts.ready.then(() => undefined),
      ]),
    );
    expect(await page.evaluate(movesWhileArriving, knownMovers)).toEqual([]);
  });
}
