// Web font policy (docs/themes.md, "Fonts"; decided 2026-12-01): a theme may ship web fonts only self-hosted, as woff2,
// with font-display: swap, and within a budget of 2 files and 100 KB. Checked on each built theme stylesheet, so every
// source file and every future theme is covered.

/** At most this many font files per theme. */
export const maxFiles = 2;
/** At most this many bytes of woff2 per theme: 100 KB, counted as 100,000 bytes here and in Lighthouse. */
export const maxBytes = 100_000;

/** Every @font-face block in a stylesheet, with its descriptors as a lower-cased map. */
export function fontFaces(css) {
  const withoutComments = css.replace(/\/\*[\s\S]*?\*\//g, '');
  return [...withoutComments.matchAll(/@font-face\s*\{([^}]*)\}/gi)].map((match) => {
    const descriptors = {};
    // Declarations end at a semicolon outside parentheses, so a data: URL's own semicolon stays in its src.
    for (const declaration of match[1].split(/;(?![^(]*\))/)) {
      const colon = declaration.indexOf(':');
      if (colon > 0) descriptors[declaration.slice(0, colon).trim().toLowerCase()] = declaration.slice(colon + 1).trim();
    }
    return descriptors;
  });
}

/** The url() values in a src descriptor. */
export const urlsOf = (src = '') => [...src.matchAll(/url\(\s*(['"]?)([^'")]+)\1\s*\)/gi)].map((m) => m[2]);

/**
 * Every way a stylesheet's fonts break the policy. A face is either downloaded (url) or local only, such as a metric
 * fallback; a downloaded face must be a same-origin woff2 with font-display: swap.
 */
export function fontFaceProblems(css) {
  const problems = [];
  for (const face of fontFaces(css)) {
    const name = face['font-family'] ?? '(unnamed)';
    const urls = urlsOf(face.src);
    if (urls.length === 0) continue;
    for (const url of urls) {
      if (/^([a-z]+:)?\/\//i.test(url) || /^data:/i.test(url)) problems.push(`${name}: ${url} is not self-hosted`);
      else if (!/\.woff2(\?|#|$)/i.test(url)) problems.push(`${name}: ${url} is not woff2`);
    }
    if (!/format\(\s*['"]?woff2['"]?\s*\)/i.test(face.src)) problems.push(`${name}: src does not declare format('woff2')`);
    if ((face['font-display'] ?? '').toLowerCase() !== 'swap') problems.push(`${name}: font-display is not swap`);
  }
  return problems;
}

/** The distinct font files a stylesheet downloads. */
export const fontFiles = (css) => [...new Set(fontFaces(css).flatMap((face) => urlsOf(face.src)))];

/** The families of the faces a stylesheet downloads, wherever url() sits in their src. */
export const downloadedFamilies = (css) =>
  fontFaces(css)
    .filter((face) => urlsOf(face.src).length > 0)
    .map((face) => (face['font-family'] ?? '').replace(/^['"]|['"]$/g, ''));

/** A stylesheet that imports another at run time, which could fetch fonts from anywhere; the built bundles inline every import. */
export const runtimeImports = (css) => [...css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/@import\s+[^;]+;?/gi)].map((m) => m[0]);

/** Whether a stylesheet holds only @font-face rules (and comments). */
export const onlyFontFaces = (css) => css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/@font-face\s*\{[^}]*\}/gi, '').trim() === '';
