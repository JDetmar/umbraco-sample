// Token rules (ARC-05, CMP-01, ES-035), for every theme (docs/themes.md): the colour pairs its bundle uses meet
// WCAG 2.2 contrast, and the bundle sets colours only through tokens, never raw colours.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { coloursInUse, coloursUsedAsText, rawColourDeclarations } from '../scripts/colour-policy.mjs';
import { themes } from '../scripts/themes.mjs';

const tokensOf = (theme) => JSON.parse(readFileSync(new URL(`../build/${theme}/tokens.json`, import.meta.url), 'utf8'));
const bundleOf = (theme) => readFileSync(new URL(`../../src/UmbracoSample.Views/wwwroot/dist/site-${theme}.css`, import.meta.url), 'utf8');

const channelsOf = (hex) => hex.replace('#', '').match(/../g).map((part) => parseInt(part, 16) / 255);

/** WCAG relative luminance of gamma-encoded sRGB channels, each 0 to 1. */
function channelLuminance(channels) {
  const [r, g, b] = channels.map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

const luminance = (hex) => channelLuminance(channelsOf(hex));
const ratioOf = (a, b) => (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);

export function contrast(a, b) {
  return ratioOf(luminance(a), luminance(b));
}

/**
 * The worst contrast of text over an overlay of the given colour and opacity, laid over any photograph at all
 * (docs/themes.md, "Text on an image"). Browsers blend in gamma-encoded sRGB, channel by channel:
 * shown = opacity × overlay + (1 − opacity) × photo. Each shown channel rises with the photo's, and luminance rises with
 * each channel, so every photograph composites to a luminance between those of an all-black and an all-white one. If
 * the text's luminance lies inside that range, some photograph matches it and the ratio falls to 1:1; otherwise the
 * worst photograph is the end nearer the text.
 */
export function compositeContrast(text, overlay, opacity) {
  const shown = (photo) => channelsOf(overlay).map((c) => opacity * c + (1 - opacity) * photo);
  const [darkest, lightest] = [channelLuminance(shown(0)), channelLuminance(shown(1))];
  const textLuminance = luminance(text);
  if (textLuminance >= darkest && textLuminance <= lightest) return 1;
  return ratioOf(textLuminance, textLuminance > lightest ? lightest : darkest);
}

/**
 * Why a theme fails a composite pair, or null when it passes: text in one colour over an overlay of another colour at
 * an opacity token, over every photograph from black to white.
 */
export function compositeFailure(theme, tokens, [text, overlay, opacityToken, minimum]) {
  const opacity = tokens[opacityToken];
  if (!tokens[text] || !tokens[overlay] || opacity === undefined) return `${theme}: missing token ${text}, ${overlay} or ${opacityToken}`;
  if (typeof opacity !== 'number' || !(opacity >= 0 && opacity <= 1)) return `${theme}: ${opacityToken} must be a number from 0 to 1, not ${opacity}`;
  const ratio = compositeContrast(tokens[text], tokens[overlay], opacity);
  return ratio >= minimum
    ? null
    : `${theme}: ${text} ${tokens[text]} over ${overlay} ${tokens[overlay]} at ${opacityToken} ${opacity}, over a photograph from black to white, is ${ratio.toFixed(2)}:1, below ${minimum}:1`;
}

// Heading sizes (ES-035, docs/themes.md "Shape and type"): a theme may set font.size.h1 to h3, in one of two forms whose
// rem part keeps the text zoomable (WCAG 1.4.4). The amount of rem must be above zero in a fixed size and in the
// clamp's preferred (middle) term; otherwise the size is viewport-only and does not grow with zoom.
const headingSizeTokens = ['FontSizeH1', 'FontSizeH2', 'FontSizeH3'];
const pxPerRem = 16;
const unsigned = String.raw`(\d+(?:\.\d+)?|\.\d+)`;
const fixedRem = new RegExp(`^${unsigned}rem$`);
const fluidRem = new RegExp(`^clamp\\(${unsigned}rem, ${unsigned}rem \\+ ${unsigned}vw, ${unsigned}rem\\)$`);

/**
 * The smallest size, in px, of `<n>rem` or `clamp(<n>rem, <n>rem + <n>vw, <n>rem)`, spaced as written: the fixed size,
 * or the clamp's floor. Null for any other form, or when the fixed size or the clamp's preferred term has no rem.
 */
export function smallestPx(value) {
  if (typeof value !== 'string') return null;
  const fixed = fixedRem.exec(value);
  if (fixed) return Number(fixed[1]) > 0 ? Number(fixed[1]) * pxPerRem : null;
  const fluid = fluidRem.exec(value);
  if (fluid) return Number(fluid[2]) > 0 ? Number(fluid[1]) * pxPerRem : null;
  return null;
}

/** Why a theme's heading sizes fail the form rule, or null when all three pass. */
export function headingSizeFailure(theme, tokens) {
  const wrong = headingSizeTokens.filter((name) => smallestPx(tokens[name]) === null);
  return wrong.length === 0
    ? null
    : `${theme}: ${wrong.map((name) => `${name} ${JSON.stringify(tokens[name])}`).join(', ')} must be <n>rem or clamp(<n>rem, <n>rem + <n>vw, <n>rem), with a rem amount above zero in the size or the middle term`;
}

/**
 * A font weight written plainly: digits, with or without decimals, from 1 to 1000, as a number or a string. Anything
 * else is NaN, such as "0x190", which Number() reads as 400 and a stylesheet drops.
 */
export function cssWeight(value) {
  const weight = /^\d+(\.\d+)?$/.test(String(value)) ? Number(value) : NaN;
  return weight >= 1 && weight <= 1000 ? weight : NaN;
}

/**
 * Why a theme's smallest h1 is not large text, or null when it is: 24px, or 18.66px at a display weight of 700 or more
 * (WCAG 2.2 large text). The page header title is an h1 alone on its image at 3:1 (ScrimTitle), which only large text
 * may use; it takes its weight from font.weight.display (base.css).
 */
export function largeTitleFailure(theme, tokens) {
  const px = smallestPx(tokens.FontSizeH1);
  if (px === null) return `${theme}: FontSizeH1 ${JSON.stringify(tokens.FontSizeH1)} is not in a size form the test can read`;
  const bold = cssWeight(tokens.FontWeightDisplay) >= 700;
  if (px >= 24 || (bold && px >= 18.66)) return null;
  return `${theme}: the smallest h1 is ${px}px at weight ${tokens.FontWeightDisplay}, below large text (24px, or 18.66px at 700 or more), which the 3:1 title-on-image pair needs`;
}

/**
 * Why a theme's display weight is not a weight of at least 400, or null when it is. The h1 takes font.weight.display (base.css), and
 * any theme can put the page title on an image, where a light face thins the strokes the 3:1 title pair relies on. A
 * missing weight, or one not written as a plain number, fails.
 */
export function displayWeightFailure(theme, tokens) {
  const value = tokens.FontWeightDisplay;
  if (cssWeight(value) >= 400) return null;
  return `${theme}: FontWeightDisplay ${JSON.stringify(value)} is not a weight from 400 to 1000; the page title can sit on an image in any theme`;
}

// Field height (ES-035, docs/themes.md "Shape and type"): a theme may make form fields taller with size.field, never
// lower than size.target, the shared 44px minimum. Both are read as built, and only as <n>rem, so no unit or function
// can hide a lower height.
/**
 * Why a theme's size.field is lower than its size.target, or is not a plain rem length, or null when the field is at
 * least the target.
 */
export function fieldHeightFailure(theme, tokens) {
  const [field, target] = [tokens.SizeField, tokens.SizeTarget];
  const [fieldRem, targetRem] = [field, target].map((value) => (typeof value === 'string' ? fixedRem.exec(value) : null));
  if (!fieldRem || !targetRem) {
    return `${theme}: SizeField ${JSON.stringify(field)} and SizeTarget ${JSON.stringify(target)} must both be <n>rem`;
  }
  if (Number(fieldRem[1]) >= Number(targetRem[1])) return null;
  return `${theme}: SizeField ${field} is lower than SizeTarget ${target}; a theme may make fields taller, never lower`;
}

// [foreground, background, minimum ratio, why]
// The focus outline is offset from the element (base.css), so it is drawn against the band behind it: background,
// paper or surface on light bands, the inverse colour on dark ones; never against a button's own fill.
const lightGrounds = [
  ['ColorBackground', 'white'],
  ['ColorPaper', 'paper bands'],
  ['ColorSurface', 'surface bands and cards'],
];
const onEachLightGround = (fg, minimum, why) => lightGrounds.map(([bg, where]) => [fg, bg, minimum, `${why} on ${where}`]);

// The pairs the shared stylesheets (src/shared.css and everything it imports) use. Every theme supplies these tokens,
// so every theme must pass every one.
const sharedPairs = [
  ...onEachLightGround('ColorText', 4.5, 'body text'),
  ...onEachLightGround('ColorTextMuted', 4.5, 'muted text'),
  ...onEachLightGround('ColorLink', 4.5, 'links and breadcrumbs'),
  ...onEachLightGround('ColorBrand', 4.5, 'headings, the wordmark and secondary button text'),
  ...onEachLightGround('ColorAccentInk', 4.5, 'eyebrow labels and navigation group headings'),
  ...onEachLightGround('ColorFocus', 3, 'focus outline'),
  ...onEachLightGround('ColorError', 4.5, 'form error text, also the error summary edge and invalid field borders'),
  ...onEachLightGround('ColorBorder', 3, 'field and card edges (non-text contrast)'),
  ['ColorOnAccent', 'ColorAccent', 4.5, 'primary button text'],
  ['ColorCtaText', 'ColorCtaBand', 4.5, 'call to action text'],
  ['ColorCtaHeading', 'ColorCtaBand', 4.5, 'call to action heading'],
  ['ColorCtaOnButton', 'ColorCtaButton', 4.5, 'the call to action\'s button text'],
  ['ColorCtaText', 'ColorCtaBand', 3, 'focus outline on the call to action'],
  // The key figures' rule (ColorFiguresRule) is decoration, so it has no pair (docs/components/key-figures.md).
  ['ColorFiguresText', 'ColorFiguresBand', 4.5, 'key figures heading and figures'],
  ['ColorFiguresLabel', 'ColorFiguresBand', 4.5, 'key figure labels'],
  ['ColorFiguresFocus', 'ColorFiguresBand', 3, 'focus outline on the key figures'],
  ['ColorContactText', 'ColorContactBand', 4.5, 'contact panel headings, name and text'],
  ['ColorContactMuted', 'ColorContactBand', 4.5, 'contact panel role and text paragraph'],
  ['ColorContactLink', 'ColorContactBand', 4.5, 'links in the contact panel'],
  ['ColorContactFocus', 'ColorContactBand', 3, 'focus outline on the contact panel'],
  // No stylesheet sets background-coloured text on the accent today (buttons use on-accent, and the call to action its own roles); kept so
  // a theme whose on-accent differs from its background stays safe if one does.
  ['ColorBackground', 'ColorAccent', 4.5, 'background-coloured text on the accent'],
  ['ColorBackground', 'ColorBrand', 4.5, 'search button text on hover'],
  ['ColorOnInverse', 'ColorInverse', 4.5, 'the header call-to-action pill, and text on a theme\'s dark bands'],
  // The inverse roles below are every theme's to supply; spruce's notice and footer use them today.
  ['ColorOnInverseMuted', 'ColorInverse', 4.5, 'muted text on dark bands, such as the footer small print'],
  ['ColorInverseAccent', 'ColorInverse', 4.5, 'links on dark bands, such as the notice link'],
  ['ColorFocusInverse', 'ColorInverse', 3, 'focus outline on dark bands'],
  ['ColorAccent', 'ColorBackground', 3, 'navigation current-item underline, selected tab bar, quote and feature-tile rules, chevrons (non-text contrast)'],
  ['ColorAccent', 'ColorSurface', 3, 'the in-page navigation edge on its surface panel (non-text contrast)'],
  ['ColorCalloutInfo', 'ColorSurface', 3, 'information callout edge'],
  ['ColorCalloutInfo', 'ColorBackground', 3, 'information callout edge against the page'],
  ['ColorCalloutNote', 'ColorSurface', 3, 'note callout edge'],
  ['ColorCalloutNote', 'ColorBackground', 3, 'note callout edge against the page'],
  ['ColorCalloutWarning', 'ColorSurface', 3, 'warning callout edge'],
  ['ColorCalloutWarning', 'ColorBackground', 3, 'warning callout edge against the page'],
];

// Text on a photograph, under an overlay (docs/components/page-header.md, docs/themes.md "Text on an image"):
// [text, overlay colour, overlay opacity, minimum ratio, why]. The photograph can be anything, so each pair is checked
// over every photograph from black to white (compositeContrast). The focus ring on the image is the text colour, so the
// 4.5:1 text pair covers its 3:1 too.
const compositePairs = [
  ['ColorOnImage', 'ColorScrim', 'ScrimText', 4.5, 'the page header eyebrow, intro, link and focus ring on its image'],
  ['ColorOnImage', 'ColorScrim', 'ScrimTitle', 3, 'the page header title, large text, alone on its image'],
  ['ColorOnInverse', 'ColorScrim', 'ScrimText', 3, "the ring of the page header video's control, over any frame"],
  ['ColorOnInverse', 'ColorScrim', 'ScrimTitle', 3, 'the same ring where only the title is on the image'],
];

/**
 * The least contrast that a shape in one colour with a ring in another keeps against a ground of any lightness: on each
 * ground the better of the two counts. A page header whose title is hidden has no overlay, so the ground is the frame.
 */
export function ringedContrast(fill, ring) {
  const grounds = Array.from({ length: 1001 }, (_, step) => step / 1000);
  return Math.min(...grounds.map((ground) => Math.max(ratioOf(luminance(fill), ground), ratioOf(luminance(ring), ground))));
}

// Each theme's own pairs: those its theme.css adds, and those it promises beyond the shared ones.
const themePairs = {
  plain: [],
  // The brass notice link and the spruce bands use only shared pairs (ColorInverseAccent and ColorOnInverse on
  // ColorInverse), so spruce adds none of its own today.
  spruce: [],
  // Heather's plum bands and harbour's navy ones use the same shared inverse pairs as spruce's. Harbour's striped rules
  // and both marks are decorative and carry no meaning, so they need no pair; heather's moss header rule is still
  // checked, as ColorAccent on ColorBackground.
  heather: [],
  harbour: [],
};

// The build merges tokens/base and the theme's folder, every JSON file at any depth (scripts/build-tokens.mjs), with its
// log silenced, so a token defined twice, in two files or over a base token, would replace the other without a word. A
// theme sets only its own tokens (docs/themes.md); a shared value stays shared.

/**
 * Every token in a parsed token file, as [path, type]. A token's type is its own $type, or else the nearest enclosing
 * group's (DTCG type inheritance, which style-dictionary follows); undefined when neither sets one. A group's $root is a
 * token at the group's own path (DTCG), and style-dictionary builds it under the group's name.
 */
export function tokenEntries(json) {
  const entries = [];
  const walk = (node, path, inherited) => {
    if (!node || typeof node !== 'object') return;
    const type = typeof node.$type === 'string' ? node.$type : inherited;
    if ('$value' in node) return entries.push([path.join('.'), type]);
    for (const [key, child] of Object.entries(node)) {
      if (key === '$root') walk(child, path, type);
      else if (!key.startsWith('$')) walk(child, [...path, key], type);
    }
  };
  walk(json, [], undefined);
  return entries;
}

const tokenTypes = (folder) => {
  const dir = new URL(`../tokens/${folder}/`, import.meta.url);
  return readdirSync(dir, { recursive: true })
    .filter((name) => name.endsWith('.json'))
    .flatMap((file) => tokenEntries(JSON.parse(readFileSync(new URL(file, dir), 'utf8'))));
};

const tokenPaths = (folder) => tokenTypes(folder).map(([path]) => path);

const duplicates = (paths) => [...new Set(paths.filter((path, index) => paths.indexOf(path) !== index))];

// Two groups are a theme's own (docs/themes.md): mark.*, sizes only a theme with a mark needs, and chrome.*, lengths
// only the theme's own theme.css uses, such as header or footer padding. Every other token, every theme sets.
const themeOwnGroups = ['mark.', 'chrome.'];

/** The paths every theme must set: all but those in a theme's own groups, sorted. */
export function sharedTokenPaths(paths) {
  return paths.filter((path) => !themeOwnGroups.some((group) => path.startsWith(group))).sort();
}

/** The stylesheet text with its comments taken out (the same rule as theme-css.test.mjs). */
const withoutComments = (css) => css.replace(/\/\*[\s\S]*?\*\//g, '');

/**
 * The --chrome-* custom properties a stylesheet uses through var(), with or without a fallback. A declaration alone is
 * not a use, and a longer name (--chrome-a-b) never counts as a shorter one (--chrome-a). Pass text without comments.
 */
export function chromeUses(css) {
  return new Set([...css.matchAll(/var\(\s*(--chrome-[A-Za-z0-9_-]+)/g)].map((match) => match[1]));
}

/** The custom properties a stylesheet reads through var() without a fallback and defines nowhere. */
export function undefinedProperties(css) {
  const rules = withoutComments(css);
  const defined = new Set([...rules.matchAll(/(?:^|[;{\s])(--[\w-]+)\s*:/g)].map((match) => match[1]));
  return [...new Set([...rules.matchAll(/var\(\s*(--[\w-]+)\s*\)/g)].map((match) => match[1]))].filter((name) => !defined.has(name));
}

/** The names a theme defines that its theme.css (without comments) never uses, in the order given. */
export function unusedChromeTokens(names, themeCss) {
  const used = chromeUses(themeCss);
  return names.filter((name) => !used.has(name));
}

/**
 * A message for each chrome.* token whose type is not dimension: a colour there would escape the contrast pairs, and
 * any other type has no place in a length group.
 */
export function chromeTypeFailures(entries) {
  return entries
    .filter(([path, type]) => /^chrome(\.|$)/.test(path) && type !== 'dimension')
    .map(([path, type]) => `${path} has type ${type ?? '(none)'}; every chrome.* token is a dimension`);
}

/** The --chrome-* custom properties a built tokens.css declares: the names style-dictionary gave the chrome.* tokens. */
const declaredChromeTokens = (tokensCss) => [...withoutComments(tokensCss).matchAll(/(?:^|[;{\s])(--chrome-[A-Za-z0-9_-]+)\s*:/g)].map((match) => match[1]);

test('no token is defined twice in the base tokens or in a theme', () => {
  assert.deepEqual(duplicates(tokenPaths('base')), [], 'base defines tokens twice');
  for (const theme of themes) {
    assert.deepEqual(duplicates(tokenPaths(`themes/${theme}`)), [], `${theme} defines tokens twice`);
  }
});

test('no theme redefines a base token', () => {
  const base = new Set(tokenPaths('base'));
  for (const theme of themes) {
    assert.deepEqual(tokenPaths(`themes/${theme}`).filter((path) => base.has(path)), [], `${theme} redefines base tokens`);
  }
});

// Apart from a theme's own groups, mark.* and chrome.* (themeOwnGroups).
test('every theme sets the same tokens', () => {
  const sets = themes.map((theme) => [theme, sharedTokenPaths(tokenPaths(`themes/${theme}`))]);
  for (const [theme, paths] of sets.slice(1)) assert.deepEqual(paths, sets[0][1], `${theme} differs from ${sets[0][0]}`);
  // Parity alone would pass if every theme left the same token out. "Every custom property a bundle reads is defined"
  // below catches that for a token in use; these three must be there by name.
  for (const path of ['font.size.label', 'font.weight.label', 'size.field']) {
    assert.ok(sets[0][1].includes(path), `${sets[0][0]} does not set ${path}`);
  }
});

// Not every theme defines a chrome.* token, so a shared stylesheet that used one would fall back to nothing in the
// others. Every stylesheet under src/ outside src/themes/ is shared.
test('no shared stylesheet uses a chrome.* token', () => {
  const src = new URL('../src/', import.meta.url);
  const shared = readdirSync(src, { recursive: true })
    .map((name) => name.split('\\').join('/'))
    .filter((name) => name.endsWith('.css') && !name.startsWith('themes/'));
  assert.ok(shared.length > 0, 'found no shared stylesheet under src/');
  for (const name of shared) {
    const uses = [...chromeUses(withoutComments(readFileSync(new URL(name, src), 'utf8')))];
    assert.deepEqual(uses, [], `src/${name} uses a theme's own chrome.* token; only that theme's theme.css may`);
  }
});

for (const theme of themes) {
  test(`${theme}: every chrome.* token is a dimension`, () => {
    assert.deepEqual(chromeTypeFailures(tokenTypes(`themes/${theme}`)), []);
  });

  test(`${theme}: theme.css uses every chrome.* token it defines`, () => {
    const names = declaredChromeTokens(readFileSync(new URL(`../build/${theme}/tokens.css`, import.meta.url), 'utf8'));
    const themeCss = withoutComments(readFileSync(new URL(`../src/themes/${theme}/theme.css`, import.meta.url), 'utf8'));
    assert.deepEqual(unusedChromeTokens(names, themeCss), [], `src/themes/${theme}/theme.css: use each of these through var(), or remove the token`);
  });
}

test('a custom property read without a fallback must be defined somewhere in the stylesheet', () => {
  assert.deepEqual(undefinedProperties(':root{--a:1rem;--a-b:2rem}.x{--c:0;margin:var(--a) var( --a-b );gap:calc(var(--c) * 2)}'), []);
  assert.deepEqual(undefinedProperties(':root{--a-b:1rem}/* --a:1rem; */.x{margin:var(--a);gap:var(--a);padding:var(--d,0)}'), ['--a']);
});

test('a token takes its own $type, or else its nearest group\'s', () => {
  assert.deepEqual(
    tokenEntries({ chrome: { $type: 'dimension', a: { $value: '1rem' }, b: { $type: 'color', $value: '#fff' } } }),
    [['chrome.a', 'dimension'], ['chrome.b', 'color']],
  );
  assert.deepEqual(
    tokenEntries({ $type: 'color', x: { $type: 'dimension', y: { z: { $value: '1rem' } } }, w: { $value: '#000' }, v: { $value: 2, $type: 'number' } }),
    [['x.y.z', 'dimension'], ['w', 'color'], ['v', 'number']],
  );
  assert.deepEqual(tokenEntries({ chrome: { a: { $value: '1rem' } } }), [['chrome.a', undefined]]);
  // A group's $root is a token named like the group, beside the group's other tokens.
  assert.deepEqual(
    tokenEntries({ chrome: { $type: 'dimension', pad: { $root: { $value: '1rem' }, wide: { $value: '2rem' } }, bar: { $root: { $type: 'color', $value: '#111' } } } }),
    [['chrome.pad', 'dimension'], ['chrome.pad.wide', 'dimension'], ['chrome.bar', 'color']],
  );
});

test('a theme\'s own groups are left out of the shared set, and nothing else is', () => {
  const base = ['color.text', 'shape.radius'];
  assert.deepEqual(sharedTokenPaths([...base, 'chrome.header-padding']), sharedTokenPaths(base));
  assert.deepEqual(sharedTokenPaths([...base, 'mark.size']), sharedTokenPaths(base));
  assert.notDeepEqual(sharedTokenPaths([...base, 'color.x']), sharedTokenPaths(base));
  assert.notDeepEqual(sharedTokenPaths([...base, 'chromes.x']), sharedTokenPaths(base));
  assert.notDeepEqual(sharedTokenPaths([...base, 'chrome']), sharedTokenPaths(base));
  assert.deepEqual(sharedTokenPaths(['shape.radius', 'color.text']), ['color.text', 'shape.radius']);
});

test('a chrome.* use is var(--chrome-<name>, with or without a fallback', () => {
  assert.deepEqual([...chromeUses('.c-header{padding:var(--chrome-header-padding)}')], ['--chrome-header-padding']);
  assert.deepEqual([...chromeUses('.c-header{padding:var(--chrome-header-padding, 1rem)}')], ['--chrome-header-padding']);
  assert.deepEqual([...chromeUses('.c-header{padding:var( --chrome-a)}')], ['--chrome-a']);
  assert.deepEqual([...chromeUses('.c-header{padding:calc(var(--chrome-a) + var(--chrome-b_2))}')], ['--chrome-a', '--chrome-b_2']);
  assert.deepEqual([...chromeUses('.c-header{padding:var(--chrome-a-b)}')], ['--chrome-a-b']);
  assert.deepEqual([...chromeUses(':root{--chrome-a:1rem}')], [], 'a declaration alone is not a use');
  assert.deepEqual([...chromeUses('.x{color:var(--color-chrome)}')], [], 'another token that mentions chrome is not a use');
  assert.deepEqual([...chromeUses(withoutComments('/* var(--chrome-a) */.x{margin:0}'))], [], 'a use in a comment does not count');
});

test('a shared stylesheet that uses a chrome.* token is caught', () => {
  assert.deepEqual([...chromeUses(withoutComments('.c-card{margin:var(--chrome-x)}'))], ['--chrome-x']);
  assert.deepEqual([...chromeUses(withoutComments('.c-card{margin:var(--space-2)}'))], []);
});

test('a chrome.* token that theme.css does not use is reported', () => {
  assert.deepEqual(unusedChromeTokens(['--chrome-a', '--chrome-b'], '.c-header{padding:var(--chrome-a)}'), ['--chrome-b']);
  assert.deepEqual(unusedChromeTokens(['--chrome-a'], '.c-header{padding:var(--chrome-ab)}'), ['--chrome-a']);
  assert.deepEqual(unusedChromeTokens(['--chrome-a'], ':root{--chrome-a:2rem}'), ['--chrome-a'], 'redeclaring is not using');
  assert.deepEqual(unusedChromeTokens(['--chrome-a', '--chrome-b'], '.c-header{padding:var(--chrome-a) var(--chrome-b, 0)}'), []);
  assert.deepEqual(unusedChromeTokens([], ''), []);
});

test('a chrome.* token of any type but dimension is reported', () => {
  const failures = chromeTypeFailures([
    ['chrome.a', 'dimension'],
    ['chrome.b', 'color'],
    ['chrome.c', undefined],
    ['color.x', 'color'],
    ['chromes.d', 'color'],
  ]);
  assert.deepEqual(failures, [
    'chrome.b has type color; every chrome.* token is a dimension',
    'chrome.c has type (none); every chrome.* token is a dimension',
  ]);
});

test('the chrome.* names are read from the declarations in a built tokens.css', () => {
  const built = ':root {\n  --color-text: #111; /** --chrome-in-comment: 1rem */\n  --chrome-header-padding: 1.5rem;\n  --chrome-nav-offset: var(--chrome-header-padding);\n}\n.x{padding:var(--chrome-used)}';
  assert.deepEqual(declaredChromeTokens(built), ['--chrome-header-padding', '--chrome-nav-offset']);
});

// The key figures take every colour from color.figures.* (docs/themes.md), so a theme can make the band light without
// touching a shared stylesheet: their stylesheet names no inverse token, and the shared inverse group does not name them.
test('the key figures take no inverse token and are not in the shared inverse group', () => {
  const source = (path) => readFileSync(new URL(path, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');
  const inverseTokens = source('../src/components/key-figures.css').match(/--[a-z0-9-]*inverse[a-z0-9-]*/gi) ?? [];
  assert.deepEqual(inverseTokens, [], 'src/components/key-figures.css: use the color.figures.* tokens in place of these');
  const named = source('../src/patterns.css').match(/\.c-key-figure[a-z0-9_-]*/gi) ?? [];
  assert.deepEqual(named, [], 'src/patterns.css: take the key figures out of the inverse group; their colours live in key-figures.css');
});

// The contact panel takes every colour from color.contact.* (docs/themes.md), so a theme can make it light without
// touching a shared stylesheet: its stylesheet names no inverse token, and the shared inverse group does not name it. The
// directory and key contacts share contact.css but sit on light cards. Its links' underline is checked in the browser
// (e2e/tests/print.spec.mjs).
test('the contact panel takes no inverse token and is not in the shared inverse group', () => {
  const source = (path) => readFileSync(new URL(path, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');
  const inverseTokens = source('../src/components/contact.css').match(/--[a-z0-9-]*inverse[a-z0-9-]*/gi) ?? [];
  assert.deepEqual(inverseTokens, [], 'src/components/contact.css: use the color.contact.* tokens in place of these');
  const named = source('../src/patterns.css').match(/\.c-contact-panel[a-z0-9_-]*/gi) ?? [];
  assert.deepEqual(named, [], 'src/patterns.css: take the contact panel out of the inverse group; its colours live in contact.css');
});

test('every theme has its own list of contrast pairs', () => {
  assert.deepEqual(Object.keys(themePairs).sort(), themes);
});

for (const theme of themes) {
  const tokens = tokensOf(theme);
  const pairs = [...sharedPairs, ...(themePairs[theme] ?? [])];
  const css = bundleOf(theme);

  for (const [fg, bg, minimum, why] of pairs) {
    test(`${theme}: ${fg} on ${bg} meets ${minimum}:1 (${why})`, () => {
      assert.ok(tokens[fg] && tokens[bg], `missing token ${fg} or ${bg}`);
      const ratio = contrast(tokens[fg], tokens[bg]);
      assert.ok(ratio >= minimum, `${fg} ${tokens[fg]} on ${bg} ${tokens[bg]} is ${ratio.toFixed(2)}:1`);
    });
  }

  for (const pair of compositePairs) {
    const [text, overlay, opacityToken, minimum, why] = pair;
    test(`${theme}: ${text} over ${overlay} at ${opacityToken} meets ${minimum}:1 over any photograph (${why})`, () => {
      const failure = compositeFailure(theme, tokens, pair);
      assert.equal(failure, null, failure ?? undefined);
    });
  }

  test(`${theme}: the page header video's control stands out at 3:1 from any frame with no overlay`, () => {
    const least = ringedContrast(tokens.ColorInverse, tokens.ColorOnInverse);
    assert.ok(least >= 3, `ColorInverse ringed in ColorOnInverse falls to ${least.toFixed(2)}:1 on some frame`);
  });

  test(`${theme}: the heading sizes use an allowed form with a positive rem term`, () => {
    const failure = headingSizeFailure(theme, tokens);
    assert.equal(failure, null, failure ?? undefined);
  });

  test(`${theme}: size.field is at least size.target, both in rem`, () => {
    const failure = fieldHeightFailure(theme, tokens);
    assert.equal(failure, null, failure ?? undefined);
  });

  test(`${theme}: the smallest h1 is large text, as the 3:1 title-on-image pair assumes`, () => {
    const failure = largeTitleFailure(theme, tokens);
    assert.equal(failure, null, failure ?? undefined);
  });

  test(`${theme}: the display weight is at least 400`, () => {
    const failure = displayWeightFailure(theme, tokens);
    assert.equal(failure, null, failure ?? undefined);
  });

  test(`${theme}: colour tokens are opaque six-digit hex values`, () => {
    for (const [name, value] of Object.entries(tokens).filter(([key]) => key.startsWith('Color'))) {
      assert.match(value, /^#[0-9a-f]{6}$/i, `${name} must be #rrggbb so contrast is computed on the real colour`);
    }
  });

  // A token every theme left out would pass the comparison between themes, and var() would then fall back to nothing.
  test(`${theme}: every custom property the bundle reads is defined in it`, () => {
    assert.deepEqual(undefinedProperties(css), []);
  });

  test(`${theme}: the bundle sets colours only through tokens`, () => {
    assert.deepEqual(rawColourDeclarations(css), []);
  });

  test(`${theme}: every colour the bundle uses for text or background is covered by a contrast pair`, () => {
    const covered = new Set([...pairs, ...compositePairs].flatMap(([fg, bg]) => [fg, bg]));
    const toTokenName = (cssName) => cssName.replace(/(^|-)([a-z])/g, (_, __, c) => c.toUpperCase());
    const uncovered = [...coloursInUse(css)].map(toTokenName).filter((name) => !covered.has(name));
    assert.deepEqual(uncovered, [], 'add a contrast pair for each colour used as text or background');
  });

  // Appearing in some pair is not enough for text: the focus colour was covered as a 3:1 outline pair and still
  // failed axe as error text. A colour set with `color:` needs a pair at the 4.5:1 text minimum.
  test(`${theme}: every colour the bundle uses as text has a 4.5:1 text pair`, () => {
    const textPairs = new Set([
      ...pairs.filter(([, , minimum]) => minimum >= 4.5).map(([fg]) => fg),
      ...compositePairs.filter(([, , , minimum]) => minimum >= 4.5).map(([text]) => text),
    ]);
    const toTokenName = (cssName) => cssName.replace(/(^|-)([a-z])/g, (_, __, c) => c.toUpperCase());
    const missing = [...coloursUsedAsText(css)].map(toTokenName).filter((name) => !textPairs.has(name));
    assert.deepEqual(missing, [], 'add a 4.5:1 pair with each of these as the foreground');
  });

  test(`${theme}: every transition, animation and view transition is inside prefers-reduced-motion: no-preference`, () => {
    const outside = motionOutsideNoPreference(css);
    assert.deepEqual(outside, [], 'wrap motion in @media (prefers-reduced-motion: no-preference)');
  });

}

test('contrast calculation matches known WCAG values', () => {
  assert.equal(contrast('#000000', '#ffffff').toFixed(1), '21.0');
  assert.equal(contrast('#777777', '#ffffff').toFixed(2), '4.48');
});

test('composite contrast is measured against the worst photograph', () => {
  // White text over black at 0.54 and 0.42, over a white photograph: the four themes' values (docs/themes.md).
  assert.equal(compositeContrast('#ffffff', '#000000', 0.54).toFixed(2), '4.59');
  assert.equal(compositeContrast('#ffffff', '#000000', 0.42).toFixed(2), '3.04');
  assert.equal(compositeContrast('#ffffff', '#000000', 0.41).toFixed(2), '2.94');
  // Dark text is judged against the black photograph's end: a white overlay at 0.3 over a black photograph shows each
  // channel at 0.3, luminance 0.0732, which is 2.46:1 against black.
  assert.equal(compositeContrast('#000000', '#ffffff', 0.3).toFixed(2), '2.46');
  // Text whose luminance falls between the two ends matches some photograph exactly.
  assert.equal(compositeContrast('#777777', '#000000', 0.5), 1);
  // An opaque overlay is the plain pair.
  assert.equal(compositeContrast('#ffffff', '#1b1b1f', 1).toFixed(4), contrast('#ffffff', '#1b1b1f').toFixed(4));
  // The tinted minimums in docs/themes.md: plain's inverse needs 0.599 for 4.5:1 and 0.467 for 3:1.
  assert.ok(compositeContrast('#ffffff', '#1b1b1f', 0.6) >= 4.5 && compositeContrast('#ffffff', '#1b1b1f', 0.598) < 4.5);
  assert.ok(compositeContrast('#ffffff', '#1b1b1f', 0.468) >= 3 && compositeContrast('#ffffff', '#1b1b1f', 0.466) < 3);
});

test('a theme with a weaker overlay fails and names the theme and the ratio', () => {
  const weaker = { ColorOnImage: '#ffffff', ColorScrim: '#000000', ScrimText: 0.53, ScrimTitle: 0.42 };
  const failure = compositeFailure('weaker', weaker, compositePairs[0]);
  assert.match(failure ?? '', /^weaker: .* is 4\.42:1, below 4\.5:1$/);
  assert.equal(compositeFailure('weaker', { ...weaker, ScrimText: 0.54 }, compositePairs[0]), null);
  assert.match(compositeFailure('weaker', { ...weaker, ScrimTitle: '0.42' }, compositePairs[1]) ?? '', /must be a number from 0 to 1/);
  assert.match(compositeFailure('weaker', { ...weaker, ScrimTitle: 1.2 }, compositePairs[1]) ?? '', /must be a number from 0 to 1/);
});

test('a heading size reads only the two rem forms, with a rem amount above zero', () => {
  // The base scale's clamps (l, xl, xxl): their floors are 21, 30 and 38px.
  assert.equal(smallestPx('clamp(1.3125rem, 1.23rem + 0.36vw, 1.5rem)'), 21);
  assert.equal(smallestPx('clamp(1.875rem, 1.6rem + 1.19vw, 2.5rem)'), 30);
  assert.equal(smallestPx('clamp(2.375rem, 1.76rem + 2.62vw, 3.75rem)'), 38);
  assert.equal(smallestPx('1.5rem'), 24);
  assert.equal(smallestPx('.75rem'), 12);
  // Any amount of rem above zero in the preferred term zooms.
  assert.equal(smallestPx('clamp(1.5rem, 0.01rem + 4vw, 5rem)'), 24);
  for (const rejected of [
    '24px', '3vw', '1.5em', 'clamp(1rem, 3vw, 2rem)', 'clamp(1rem,1rem + 1vw,2rem)', 'calc(1rem + 2vw)', 'var(--x)',
    '1.5rem ', '-1rem', '0rem', '0.0rem', 'clamp(1.5rem, 0rem + 4vw, 5rem)', undefined,
  ]) {
    assert.equal(smallestPx(rejected), null, `accepted ${JSON.stringify(rejected)}`);
  }
});

test('a theme with a heading size in another form fails and names each token', () => {
  const sizes = { FontSizeH1: 'clamp(2.375rem, 1.76rem + 2.62vw, 3.75rem)', FontSizeH2: '2rem', FontSizeH3: '1.5rem' };
  assert.equal(headingSizeFailure('sized', sizes), null);
  const failure = headingSizeFailure('sized', { ...sizes, FontSizeH2: '32px', FontSizeH3: undefined }) ?? '';
  assert.match(failure, /^sized: FontSizeH2 "32px", FontSizeH3 undefined must be/);
  assert.doesNotMatch(failure, /FontSizeH1/);
  assert.match(headingSizeFailure('sized', { ...sizes, FontSizeH1: 'clamp(1.5rem, 0rem + 4vw, 5rem)' }) ?? '', /^sized: FontSizeH1 /);
});

test('a field may be as tall as the target or taller, never lower, and both are read only as <n>rem', () => {
  const sized = (field, target = '2.75rem') => fieldHeightFailure('t', { SizeField: field, SizeTarget: target });
  for (const [field, target] of [['2.75rem', '2.75rem'], ['3rem', '2.75rem'], ['3.5rem', '2.75rem'], ['.5rem', '.25rem']]) {
    assert.equal(sized(field, target), null, `rejected ${field} against ${target}`);
  }
  for (const lower of ['2.5rem', '2.7499rem', '0rem']) {
    assert.equal(sized(lower), `t: SizeField ${lower} is lower than SizeTarget 2.75rem; a theme may make fields taller, never lower`);
  }
  for (const rejected of [
    '44px', '2.75em', 'calc(2.75rem + 1px)', 'clamp(2.75rem, 2rem + 1vw, 3rem)', 'var(--size-target)', '2.75rem ',
    '-3rem', '', undefined, '2.75REM',
  ]) {
    assert.match(sized(rejected) ?? '', /^t: SizeField .* must both be <n>rem$/, `accepted ${JSON.stringify(rejected)}`);
  }
  assert.equal(sized('3rem', '44px'), 't: SizeField "3rem" and SizeTarget "44px" must both be <n>rem');
  assert.match(fieldHeightFailure('t', { SizeTarget: '2.75rem' }) ?? '', /^t: SizeField undefined and SizeTarget "2\.75rem" must both be <n>rem$/);
});

test('the smallest h1 must be 24px, or 18.66px at a display weight of 700 or more', () => {
  const h1 = (px, weight) => ({ FontSizeH1: `${px / 16}rem`, FontWeightDisplay: weight });
  assert.equal(largeTitleFailure('t', h1(24, 600)), null);
  assert.match(largeTitleFailure('t', h1(23.99, 600)) ?? '', /^t: the smallest h1 is 23\.99px at weight 600, below large text/);
  assert.equal(largeTitleFailure('t', h1(18.66, 700)), null);
  assert.match(largeTitleFailure('t', h1(18.65, 700)) ?? '', /below large text/);
  assert.equal(largeTitleFailure('t', h1(18.66, '700')), null, 'a weight written as a string still counts as bold');
  assert.match(largeTitleFailure('t', h1(19, 650)) ?? '', /below large text/);
  assert.match(largeTitleFailure('t', h1(19, '0x2bc')) ?? '', /below large text/, 'a weight a stylesheet drops is not bold');
  // The h1 takes the display weight, so a bold heading weight no longer counts.
  assert.match(
    largeTitleFailure('t', { FontSizeH1: '1.16625rem', FontWeightHeading: 700, FontWeightDisplay: 600 }) ?? '',
    /^t: the smallest h1 is 18\.66px at weight 600, below large text/,
  );
  // The floor is read, not the maximum: 22.4px at the smallest viewport, 48px at the largest.
  assert.match(largeTitleFailure('t', { FontSizeH1: 'clamp(1.4rem, 1rem + 2vw, 3rem)', FontWeightDisplay: 600 }) ?? '', /22\.4px/);
  assert.match(largeTitleFailure('t', { FontSizeH1: '24px', FontWeightDisplay: 700 }) ?? '', /not in a size form/);
  assert.match(largeTitleFailure('t', { FontWeightDisplay: 700 }) ?? '', /not in a size form/);
});

test('the display weight must be at least 400', () => {
  assert.match(
    displayWeightFailure('light', { FontWeightDisplay: 399 }) ?? '',
    /^light: FontWeightDisplay 399 is not a weight from 400 to 1000; the page title can sit on an image in any theme$/,
  );
  assert.match(displayWeightFailure('t', { FontWeightDisplay: 0 }) ?? '', /^t: FontWeightDisplay 0 is not a weight/);
  assert.equal(displayWeightFailure('t', { FontWeightDisplay: 400 }), null);
  assert.equal(displayWeightFailure('t', { FontWeightDisplay: 700 }), null);
  assert.equal(displayWeightFailure('t', { FontWeightDisplay: '400' }), null, 'a weight written as a string still counts');
  assert.match(displayWeightFailure('t', {}) ?? '', /^t: FontWeightDisplay undefined is not a weight/);
  for (const refused of ['bold', '0x190', '4e2', ' 400 ', '+400', '', null, 1001]) {
    assert.match(displayWeightFailure('t', { FontWeightDisplay: refused }) ?? '', /^t: FontWeightDisplay .* is not a weight/, `accepted ${JSON.stringify(refused)}`);
  }
  assert.match(
    displayWeightFailure('t', { FontWeightHeading: 700, FontWeightDisplay: 300 }) ?? '',
    /^t: FontWeightDisplay 300/,
    'the heading weight is not read',
  );
});

test('the colour policy catches every kind of raw colour', () => {
  for (const raw of ['color:red', 'color:#fff', 'background:oklch(70% .1 200)', 'border:1px solid rgb(0 0 0)', 'outline:2px solid hsl(0 0% 0%)', 'box-shadow:0 0 2px color(srgb 1 0 0)', 'color:lab(50% 0 0)', 'color:hwb(0 0% 0%)', 'background-color:white', '--c:red', '--brand-2:red', 'background-image:linear-gradient(red,blue)', 'border-image:linear-gradient(red,blue) 1', 'background:linear-gradient(red,red) 0 100%/0 2px no-repeat', 'border-bottom:2px solid #0000']) {
    assert.equal(rawColourDeclarations(`.x{${raw}}`).length, 1, `missed ${raw}`);
  }
  // Only the first :root (the generated tokens) is exempt; a hand-written one later is checked.
  assert.equal(rawColourDeclarations(':root{--color-text:#111}.x{color:var(--color-text)}:root{color:red}').length, 1, 'missed a second :root');
  for (const ok of ['color:var(--color-text)', 'border:1px solid var(--color-border)', 'outline:var(--focus-width) solid var(--color-focus)', 'background:transparent', 'color:currentcolor', 'text-decoration:underline', '--gap:1rem', '--c:var(--color-text)', 'background-image:linear-gradient(to right,var(--color-surface),var(--color-background))', 'background:linear-gradient(currentColor,currentColor) 0 100%/0 2px no-repeat']) {
    assert.deepEqual(rawColourDeclarations(`.x{${ok}}`), [], `wrongly flagged ${ok}`);
  }
});

test('a custom property may use CSS math functions, and a raw colour in one is still reported', () => {
  for (const ok of ['--header-gutter:max(1rem, calc((100% - 76rem) / 2))', '--g:min(100%, 40rem)', '--g:clamp(1rem, 2vw + 1rem, 3rem)', '--g:max(var(--space-1), calc(calc(100% - var(--measure)) / 2))', '--g:calc(var(--space-2) * 2 + 1px)']) {
    assert.deepEqual(rawColourDeclarations(`.x{${ok}}`), [], `wrongly flagged ${ok}`);
  }
  for (const raw of ['--x:#fff', '--x:red', '--x:rgb(0 0 0)', '--x:color-mix(in srgb, red, blue)', '--x:max(1rem, red)']) {
    assert.equal(rawColourDeclarations(`.x{${raw}}`).length, 1, `missed ${raw}`);
  }
  // The math words are allowed in custom properties only: outside one, this expression is still reported.
  assert.equal(rawColourDeclarations('.x{outline:calc(2px + 1px) solid var(--color-focus)}').length, 1, 'math words allowed outside a custom property');
});

/**
 * Motion left once every prefers-reduced-motion: no-preference block is taken out: transition and animation
 * declarations, @view-transition rules and ::view-transition-* pseudo-element rules.
 */
function motionOutsideNoPreference(css) {
  const rest = withoutMotionBlocks(css);
  return [
    ...(rest.match(/(?:^|[;{\s])(transition|animation)(-[a-z-]+)?\s*:[^;}]+/gi) ?? []),
    ...(rest.match(/@view-transition\b|::view-transition[a-z-]*/gi) ?? []),
  ];
}

/** The stylesheet with every prefers-reduced-motion: no-preference block taken out, braces balanced. */
function withoutMotionBlocks(css) {
  let out = '';
  let index = 0;
  const opener = /@media\s*\(\s*prefers-reduced-motion\s*:\s*no-preference\s*\)\s*\{/gi;
  for (let match = opener.exec(css); match; match = opener.exec(css)) {
    out += css.slice(index, match.index);
    let depth = 1;
    let i = opener.lastIndex;
    while (depth > 0 && i < css.length) {
      if (css[i] === '{') depth += 1;
      else if (css[i] === '}') depth -= 1;
      i += 1;
    }
    index = i;
    opener.lastIndex = i;
  }
  return out + css.slice(index);
}

test('the text-colour check reads only color declarations', () => {
  assert.deepEqual([...coloursUsedAsText(':root{--color-a:#000}.x{color:var(--color-text);background:var(--color-surface);outline:1px solid var(--color-focus)}')], ['color-text']);
});

test('the motion check takes out exactly the no-preference blocks', () => {
  assert.equal(withoutMotionBlocks('a{color:red}@media (prefers-reduced-motion:no-preference){a{transition:color 1s}}'), 'a{color:red}');
  assert.deepEqual(motionOutsideNoPreference('@media (prefers-reduced-motion:no-preference){@view-transition{navigation:auto}::view-transition-old(root){animation-duration:1s}}'), []);
  const caught = motionOutsideNoPreference('@view-transition{navigation:auto}::view-transition-new(root){animation-duration:1s}');
  assert.ok(caught.includes('@view-transition') && caught.includes('::view-transition-new'), JSON.stringify(caught));
  assert.ok(caught.some((m) => m.includes('animation-duration')), JSON.stringify(caught));
});
