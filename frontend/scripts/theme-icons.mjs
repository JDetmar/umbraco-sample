// Theme icons (docs/themes.md, "The tab icon"): each theme's src/themes/<name>/icon.svg names its colours as tokens,
// var(--color-...), as a stylesheet does. The build writes dist/icon-<name>.svg with each token replaced by the theme's
// value, because a browser draws a tab icon as an image, where the page's custom properties do not reach.
import { readFileSync } from 'node:fs';
import { themes } from './themes.mjs';

const frontend = new URL('../', import.meta.url);

/** The attributes that may carry a colour in an icon source. */
export const colourAttributes = ['fill', 'stroke', 'color', 'stop-color', 'flood-color', 'lighting-color'];

/** The values a colour attribute may hold in an icon source: a colour token, or a keyword that names no colour. */
const allowedColour = /^(?:var\(--color-[a-z0-9-]+\)|none|currentColor|transparent)$/;

/** The icon's source, as committed. */
export function iconSource(theme) {
  return readFileSync(new URL(`src/themes/${theme}/icon.svg`, frontend), 'utf8');
}

/** The theme's tokens as the token build flattens them, with every reference resolved. */
export function themeTokens(theme) {
  return JSON.parse(readFileSync(new URL(`build/${theme}/tokens.json`, frontend), 'utf8'));
}

/**
 * Every rule an icon source breaks: a colour that is not a token, styling that could carry one (a style attribute or
 * element), anything that could load or run something (a script, an event handler, a link to another resource), or no
 * viewBox to scale it by.
 */
export function iconProblems(svg) {
  const problems = [];
  if (!/^\s*<svg\b[^>]*\bxmlns="http:\/\/www\.w3\.org\/2000\/svg"/.test(svg)) problems.push('the file does not start with an <svg> element in the SVG namespace');
  if (!/^\s*<svg\b[^>]*\bviewBox="[^"]+"/.test(svg)) problems.push('the <svg> element has no viewBox');
  const markup = svg.replace(/<!--[\s\S]*?-->/g, '');
  for (const [, name, value] of markup.matchAll(/\s([a-zA-Z:-]+)="([^"]*)"/g)) {
    if (colourAttributes.includes(name) && !allowedColour.test(value)) problems.push(`${name}="${value}" is not a colour token`);
    if (name === 'style') problems.push('a style attribute');
    if (/^on/i.test(name)) problems.push(`an event handler (${name})`);
    if (/^(?:xlink:)?href$/.test(name)) problems.push(`a reference to another resource (${name})`);
  }
  for (const element of ['style', 'script', 'image', 'foreignObject', 'use']) {
    if (new RegExp(`<${element}\\b`, 'i').test(markup)) problems.push(`a <${element}> element`);
  }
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
