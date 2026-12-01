// Token rules (ARC-05, CMP-01, ES-035), for every theme (docs/themes.md): the colour pairs its bundle uses meet
// WCAG 2.2 contrast, and the bundle sets colours only through tokens, never raw colours.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { coloursInUse, coloursUsedAsText, rawColourDeclarations } from '../scripts/colour-policy.mjs';
import { themes } from '../scripts/themes.mjs';

const tokensOf = (theme) => JSON.parse(readFileSync(new URL(`../build/${theme}/tokens.json`, import.meta.url), 'utf8'));
const bundleOf = (theme) => readFileSync(new URL(`../../src/UmbracoSample.Flagship/wwwroot/dist/site-${theme}.css`, import.meta.url), 'utf8');

function luminance(hex) {
  const channels = hex.replace('#', '').match(/../g).map((part) => parseInt(part, 16) / 255);
  const [r, g, b] = channels.map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

export function contrast(a, b) {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (light + 0.05) / (dark + 0.05);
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
  ['ColorBrand', 'ColorOnAccent', 4.5, 'the light button on the call to action\'s accent band'],
  ['ColorOnAccent', 'ColorAccent', 3, 'focus outline on the call to action\'s accent band'],
  // No stylesheet sets background-coloured text on the accent today (buttons and the accent band use on-accent); kept so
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

// Each theme's own pairs: those its theme.css adds, and those it promises beyond the shared ones.
const themePairs = {
  plain: [],
  // The brass notice link and the spruce bands use only shared pairs (ColorInverseAccent and ColorOnInverse on
  // ColorInverse), so spruce adds none of its own today.
  spruce: [],
};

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

  test(`${theme}: colour tokens are opaque six-digit hex values`, () => {
    for (const [name, value] of Object.entries(tokens).filter(([key]) => key.startsWith('Color'))) {
      assert.match(value, /^#[0-9a-f]{6}$/i, `${name} must be #rrggbb so contrast is computed on the real colour`);
    }
  });

  test(`${theme}: the bundle sets colours only through tokens`, () => {
    assert.deepEqual(rawColourDeclarations(css), []);
  });

  test(`${theme}: every colour the bundle uses for text or background is covered by a contrast pair`, () => {
    const covered = new Set(pairs.flatMap(([fg, bg]) => [fg, bg]));
    const toTokenName = (cssName) => cssName.replace(/(^|-)([a-z])/g, (_, __, c) => c.toUpperCase());
    const uncovered = [...coloursInUse(css)].map(toTokenName).filter((name) => !covered.has(name));
    assert.deepEqual(uncovered, [], 'add a contrast pair for each colour used as text or background');
  });

  // Appearing in some pair is not enough for text: the focus colour was covered as a 3:1 outline pair and still
  // failed axe as error text. A colour set with `color:` needs a pair at the 4.5:1 text minimum.
  test(`${theme}: every colour the bundle uses as text has a 4.5:1 text pair`, () => {
    const textPairs = new Set(pairs.filter(([, , minimum]) => minimum >= 4.5).map(([fg]) => fg));
    const toTokenName = (cssName) => cssName.replace(/(^|-)([a-z])/g, (_, __, c) => c.toUpperCase());
    const missing = [...coloursUsedAsText(css)].map(toTokenName).filter((name) => !textPairs.has(name));
    assert.deepEqual(missing, [], 'add a 4.5:1 pair with each of these as the foreground');
  });

  test(`${theme}: every transition, animation and view transition is inside prefers-reduced-motion: no-preference`, () => {
    const outside = motionOutsideNoPreference(css);
    assert.deepEqual(outside, [], 'wrap motion in @media (prefers-reduced-motion: no-preference)');
  });

  test(`${theme}: headings use only installed fonts`, () => {
    assert.doesNotMatch(css, /@font-face/i);
    const lastFamily = [tokens.FontFamilyHeading].flat().join(',').split(',').at(-1).trim();
    assert.ok(['serif', 'sans-serif'].includes(lastFamily), `the heading stack ends in a generic family, not ${lastFamily}`);
  });
}

test('contrast calculation matches known WCAG values', () => {
  assert.equal(contrast('#000000', '#ffffff').toFixed(1), '21.0');
  assert.equal(contrast('#777777', '#ffffff').toFixed(2), '4.48');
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
