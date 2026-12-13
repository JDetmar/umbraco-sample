// Bundle-size budgets (TST-03, ES-047): fail the build when a compressed bundle grows past its budget.
import { readFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { themes } from './themes.mjs';

const budgets = [
  // Each theme's stylesheet is the one a page loads, so each has the whole budget (docs/themes.md).
  ...themes.map((theme) => ({ file: `site-${theme}.css`, bytes: 10 * 1024 })),
  // A tab icon is a mark drawn in a few shapes; every page of the site requests it (docs/themes.md, "The tab icon"). The
  // site sends it uncompressed (StaticAssetCompression compresses only CSS and JavaScript), so its budget is raw bytes.
  ...themes.map((theme) => ({ file: `icon-${theme}.svg`, bytes: 512, compressed: false })),
  // The module only enhances the navigation; the site works without it, so it stays small.
  { file: 'site.js', bytes: 3 * 1024 },
];

let over = false;
for (const { file, bytes, compressed = true } of budgets) {
  const content = readFileSync(new URL(`../../src/UmbracoSample.Views/wwwroot/dist/${file}`, import.meta.url));
  const size = compressed ? gzipSync(content).length : content.length;
  console.log(`${file}: ${size} bytes${compressed ? ' gzipped' : ''} (budget ${bytes})`);
  if (size > bytes) {
    console.error(`${file} is over its budget by ${size - bytes} bytes.`);
    over = true;
  }
}

if (over) process.exit(1);
