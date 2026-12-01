// The seed images are reproducible, small, abstract PNGs at the paths their uSync media items expect (docs/seed-media.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { draw, drawImage, drawSample, encodePng, files, images, palette, samplePalette, SAMPLE_VERSION } from '../seed-images.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const themes = Object.fromEntries(['plain', 'spruce'].map((theme) => [theme, JSON.parse(readFileSync(join(root, `frontend/tokens/themes/${theme}/color.json`), 'utf8'))]));
const colours = palette(themes.plain);
const seedRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia');

test('the committed images are exactly what the script draws', () => {
  for (const image of images) {
    const committed = readFileSync(join(seedRoot, image.path));
    assert.ok(committed.equals(drawImage(image, themes)), `${image.path} differs: run node scripts/seed-images.mjs`);
  }
});

test('drawing is deterministic and each name gives its own image', () => {
  assert.ok(draw('a.png', 40, 20, colours).equals(draw('a.png', 40, 20, colours)));
  assert.ok(!draw('a.png', 40, 20, colours).equals(draw('b.png', 40, 20, colours)));
  const sample = samplePalette(themes.spruce);
  for (const kind of ['hero', 'card', 'portrait', 'award']) {
    assert.ok(drawSample(kind, 'a.png', 48, 24, sample).equals(drawSample(kind, 'a.png', 48, 24, sample)), kind);
  }
});

/** Every file under SeedMedia, as paths relative to it: what the project publishes (SeedMedia/**). */
const onDisk = (dir = seedRoot, prefix = '') =>
  readdirSync(dir, { withFileTypes: true }).flatMap((entry) =>
    entry.isDirectory() ? onDisk(join(dir, entry.name), `${prefix}${entry.name}/`) : [`${prefix}${entry.name}`]);

test('the seed media stays small: everything under SeedMedia, not only the listed files', () => {
  const total = onDisk().reduce((sum, path) => sum + readFileSync(join(seedRoot, path)).length, 0);
  assert.ok(total < 300_000, `${total} bytes`);
});

test('SeedMedia holds exactly the listed images and files, so nothing stale or stray ships', () => {
  assert.deepEqual(onDisk().sort(), [...images, ...files].map((seed) => seed.path).sort());
});

test('no two seed images are the same', () => {
  const seen = new Map();
  for (const image of images) {
    const bytes = readFileSync(join(seedRoot, image.path)).toString('base64');
    assert.ok(!seen.has(bytes), `${image.path} is the same as ${seen.get(bytes)}`);
    seen.set(bytes, image.path);
  }
});

test('a PNG has the signature, a header for its size and an end', () => {
  const png = encodePng(2, 1, new Uint8Array([255, 0, 0, 0, 0, 255]));
  assert.deepEqual([...png.subarray(0, 8)], [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  assert.equal(png.toString('ascii', 12, 16), 'IHDR');
  assert.equal(png.readUInt32BE(16), 2);
  assert.equal(png.readUInt32BE(20), 1);
  assert.equal(png.toString('ascii', png.length - 8, png.length - 4), 'IEND');
});

test('every file a uSync media item names is seeded, none is extra, and each declared size is the real one', () => {
  const mediaDir = join(root, 'src/UmbracoSample.Flagship/uSync/v17/Media');
  const items = readdirSync(mediaDir).map((file) => readFileSync(join(mediaDir, file), 'utf8'));
  const named = items
    .flatMap((text) => [...text.matchAll(/"src": "\/media\/([^"]+)"|<umbracoFile>\s*<Value><!\[CDATA\[\/media\/([^\]]+)\]\]>/g)].map((m) => m[1] ?? m[2]))
    .sort();
  assert.deepEqual([...images, ...files].map((seed) => seed.path).sort(), named);

  for (const text of items) {
    const path = text.match(/<umbracoFile>\s*<Value><!\[CDATA\[\/media\/([^\]]+)\]\]>/)?.[1];
    const bytes = text.match(/<umbracoBytes>\s*<Value><!\[CDATA\[(\d+)\]\]>/)?.[1];
    if (path && bytes) assert.equal(Number(bytes), readFileSync(join(seedRoot, path)).length, path);
  }
});

test('the committed downloads are exactly what the script makes, and real files of their type', () => {
  for (const file of files) {
    const committed = readFileSync(join(seedRoot, file.path));
    assert.ok(committed.equals(file.make()), `${file.path} differs: run node scripts/seed-images.mjs`);
  }
  const pdf = readFileSync(join(seedRoot, 'fixtures/annual-report.pdf')).toString('latin1');
  assert.ok(pdf.startsWith('%PDF-1.4') && pdf.trimEnd().endsWith('%%EOF'));
  assert.equal(readFileSync(join(seedRoot, 'fixtures/figures.xlsx')).readUInt32LE(0), 0x04034b50, 'a zip, as every xlsx is');
  assert.equal(readFileSync(join(seedRoot, 'fixtures/notes.txt')).length, 512);
});

test('the palettes come only from the theme tokens: fixtures from plain, the sample site from spruce', () => {
  const values = (theme) => JSON.stringify(themes[theme]).toLowerCase();
  const asHex = (colour) => `#${colour.map((c) => c.toString(16).padStart(2, '0')).join('')}`;
  for (const colour of [colours.background, ...colours.shapes]) assert.ok(values('plain').includes(asHex(colour)), asHex(colour));
  for (const colour of Object.values(samplePalette(themes.spruce))) assert.ok(values('spruce').includes(asHex(colour)), asHex(colour));
});

test('the sample images live under the current version, so a redraw reaches environments that hold the old files', () => {
  for (const image of images.filter((i) => i.kind !== 'fixture')) assert.ok(image.path.startsWith(`sample/${SAMPLE_VERSION}/`), image.path);
});
