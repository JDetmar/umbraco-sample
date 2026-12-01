import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import { themes } from './scripts/themes.mjs';

// One stylesheet per theme (dist/site-<theme>.css, docs/themes.md) and one shared first-party module, at stable paths;
// the layout links its site's theme and appends a content hash for caching (asp-append-version). The module is served
// from 'self', so the content security policy is unchanged.
export default defineConfig({
  publicDir: false,
  // Asset URLs in the stylesheets are relative to the stylesheet, so a theme's font resolves under /dist/.
  base: './',
  build: {
    outDir: fileURLToPath(new URL('../src/UmbracoSample.Views/wwwroot/dist', import.meta.url)),
    emptyOutDir: true,
    cssMinify: 'lightningcss',
    // The layout loads one module; nothing to preload and no polyfill to inject.
    modulePreload: false,
    // Never inline an asset as a data: URL: fonts are files from 'self' (docs/themes.md, "Fonts").
    assetsInlineLimit: 0,
    rollupOptions: {
      input: {
        ...Object.fromEntries(themes.map((theme) => [`site-${theme}`, fileURLToPath(new URL(`src/themes/${theme}/site.css`, import.meta.url))])),
        site: fileURLToPath(new URL('src/site.js', import.meta.url)),
      },
      // A theme's font gets a content hash in its name, since the layout appends a version only to the stylesheet.
      output: {
        assetFileNames: (asset) => (asset.names.some((name) => name.endsWith('.woff2')) ? 'fonts/[name]-[hash][extname]' : '[name][extname]'),
        entryFileNames: '[name].js',
      },
    },
  },
});
