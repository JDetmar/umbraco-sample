// Theme icons (docs/themes.md, "The tab icon"): each theme's src/themes/<name>/icon.svg names its colours as tokens,
// var(--color-...), as a stylesheet does. The build writes dist/icon-<name>.svg with each token replaced by the theme's
// value, because a browser draws a tab icon as an image, where the page's custom properties do not reach.
import { readFileSync } from 'node:fs';
import { themes } from './themes.mjs';

const frontend = new URL('../', import.meta.url);

/**
 * The only elements an icon source may hold: plain shapes and groups. Anything else, such as a script, a style, an image,
 * a filter, an animation or a link, is refused, so an icon can neither load nor run anything, nor set a colour around
 * the tokens.
 */
export const allowedElements = ['svg', 'g', 'path', 'rect', 'circle', 'ellipse', 'line', 'polyline', 'polygon'];

/** The only attributes an icon source may hold: geometry, painting and the root's namespace and viewBox. */
export const allowedAttributes = [
  'xmlns', 'viewBox',
  'x', 'y', 'width', 'height', 'rx', 'ry', 'cx', 'cy', 'r', 'x1', 'y1', 'x2', 'y2', 'points', 'd', 'transform',
  'fill', 'fill-rule', 'fill-opacity', 'stroke', 'stroke-width', 'stroke-linecap', 'stroke-linejoin', 'stroke-miterlimit',
  'stroke-opacity', 'clip-rule', 'opacity',
];

/** The attributes that carry a colour. */
export const colourAttributes = ['fill', 'stroke'];

/** The values a colour attribute may hold: a colour token, or none. */
const allowedColour = /^(?:var\(--color-[a-z0-9-]+\)|none)$/;

/** The icon's source, as committed. */
export function iconSource(theme) {
  return readFileSync(new URL(`src/themes/${theme}/icon.svg`, frontend), 'utf8');
}

/** The theme's tokens as the token build flattens them, with every reference resolved. */
export function themeTokens(theme) {
  return JSON.parse(readFileSync(new URL(`build/${theme}/tokens.json`, frontend), 'utf8'));
}

const svgNamespace = 'http://www.w3.org/2000/svg';

/** A geometry or painting value: numbers, path commands, keywords and transform functions, with no reference in it. */
const plainValue = (value) => /^[-\w\s.,()%]*$/.test(value) && !/\b(?:url|var)\(/i.test(value);

/** An element's attributes as written, or null when the tag holds anything that is not a quoted attribute. */
function attributesOf(text) {
  const attributes = [];
  const attribute = /\s+([^\s=/>"']+)\s*=\s*(?:"([^"]*)"|'([^']*)')/y;
  let at = 0;
  for (let match = attribute.exec(text); match; match = attribute.exec(text)) {
    attributes.push([match[1], match[2] ?? match[3]]);
    at = attribute.lastIndex;
  }
  return /^\s*\/?\s*$/.test(text.slice(at)) ? attributes : null;
}

/**
 * Every rule an icon source breaks. It may hold only the allowed elements and attributes, every colour must be a token,
 * the root must be an <svg> in the SVG namespace with a viewBox, every tag must be closed in order, and there may be
 * nothing between the tags but comments and white space. Anything not on the lists is refused, so a new way to load, run or style something is refused too.
 */
export function iconProblems(svg) {
  const problems = [];
  const markup = svg.replace(/<!--[\s\S]*?-->/g, '');
  if (/<[!?]/.test(markup)) problems.push('a declaration, processing instruction or CDATA section');
  const tag = /<(\/?)([^\s/>]+)([^>]*)>/g;
  let last = 0;
  let root;
  let closedRoot = false;
  const open = [];
  for (const match of markup.matchAll(tag)) {
    const [whole, closing, name, rest] = match;
    const { index } = match;
    if (markup.slice(last, index).trim() !== '') problems.push(`text outside a tag: '${markup.slice(last, index).trim()}'`);
    last = index + whole.length;
    if (closedRoot) problems.push(`<${closing}${name}> after the root element is closed`);
    if (closing) {
      if (rest.trim() !== '') problems.push(`</${name}> has something after its name`);
      if (open.pop() !== name) problems.push(`</${name}> closes no open <${name}>`);
      closedRoot ||= open.length === 0;
      continue;
    }
    root ??= { name, rest };
    if (!/\/\s*$/.test(rest)) open.push(name);
    else closedRoot ||= open.length === 0;
    if (!allowedElements.includes(name)) problems.push(`a <${name}> element`);
    const attributes = attributesOf(rest);
    if (attributes === null) {
      problems.push(`<${name}> has an attribute that is not written as name="value"`);
      continue;
    }
    for (const [attribute, value] of attributes) {
      if (!allowedAttributes.includes(attribute)) problems.push(`a ${attribute} attribute on <${name}>`);
      else if (colourAttributes.includes(attribute) && !allowedColour.test(value)) problems.push(`${attribute}="${value}" is not a colour token`);
      else if (attribute === 'xmlns' ? value !== svgNamespace : !colourAttributes.includes(attribute) && !plainValue(value)) problems.push(`${attribute}="${value}" is not a plain value`);
    }
  }
  if (markup.slice(last).trim() !== '') problems.push(`text outside a tag: '${markup.slice(last).trim()}'`);
  if (open.length > 0) problems.push(`<${open.at(-1)}> is never closed`);
  const rootAttributes = new Map(root ? (attributesOf(root.rest) ?? []) : []);
  if (root?.name !== 'svg' || rootAttributes.get('xmlns') !== svgNamespace) problems.push('the root is not an <svg> element in the SVG namespace');
  if (!rootAttributes.get('viewBox')) problems.push('the <svg> element has no viewBox');
  return problems;
}

/** The token a CSS custom property names: --color-cta-on-button is ColorCtaOnButton in the flattened tokens. */
function tokenName(property) {
  return property.split('-').filter(Boolean).map((part) => part[0].toUpperCase() + part.slice(1)).join('');
}

/** The icon as the site serves it: comments and indentation gone, and every colour token replaced by its value. */
export function buildIcon(svg, tokens) {
  const problems = iconProblems(svg);
  if (problems.length > 0) throw new Error(problems.join('; '));
  return svg
    .replace(/<!--[\s\S]*?-->/g, '')
    .replace(/var\((--color-[a-z0-9-]+)\)/g, (_, property) => {
      const value = tokens[tokenName(property)];
      if (typeof value !== 'string') throw new Error(`${property} is not a colour token of this theme`);
      return value;
    })
    .replace(/>\s+</g, '><')
    .trim()
    .concat('\n');
}

/** A Vite plugin that emits every theme's icon beside its stylesheet, as dist/icon-<name>.svg. */
export function themeIcons() {
  return {
    name: 'theme-icons',
    generateBundle() {
      for (const theme of themes) {
        let source;
        try {
          source = buildIcon(iconSource(theme), themeTokens(theme));
        } catch (error) {
          throw new Error(`src/themes/${theme}/icon.svg: ${error.message}`, { cause: error });
        }
        this.emitFile({ type: 'asset', fileName: `icon-${theme}.svg`, source });
      }
    },
  };
}
