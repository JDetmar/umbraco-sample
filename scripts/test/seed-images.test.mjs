// The seed images are reproducible, small, abstract PNGs at the paths their uSync media items expect (docs/seed-media.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { draw, encodePng, images, palette } from '../seed-images.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const colours = palette(JSON.parse(readFileSync(join(root, 'frontend/tokens/color.json'), 'utf8')));
const seedRoot = join(root, 'src/UmbracoSample.Web/SeedMedia');

test('the committed images are exactly what the script draws', () => {
  for (const image of images) {
    const committed = readFileSync(join(seedRoot, image.path));
    assert.ok(committed.equals(draw(image.path, image.width, image.height, colours)), `${image.path} differs: run node scripts/seed-images.mjs`);
  }
});

test('drawing is deterministic and each name gives its own image', () => {
  assert.ok(draw('a.png', 40, 20, colours).equals(draw('a.png', 40, 20, colours)));
  assert.ok(!draw('a.png', 40, 20, colours).equals(draw('b.png', 40, 20, colours)));
});

test('the images stay small', () => {
  const total = images.reduce((sum, image) => sum + readFileSync(join(seedRoot, image.path)).length, 0);
  assert.ok(total < 300_000, `${total} bytes`);
});

test('a PNG has the signature, a header for its size and an end', () => {
  const png = encodePng(2, 1, new Uint8Array([255, 0, 0, 0, 0, 255]));
  assert.deepEqual([...png.subarray(0, 8)], [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  assert.equal(png.toString('ascii', 12, 16), 'IHDR');
  assert.equal(png.readUInt32BE(16), 2);
  assert.equal(png.readUInt32BE(20), 1);
  assert.equal(png.toString('ascii', png.length - 8, png.length - 4), 'IEND');
});

test('every image a uSync media item names is seeded, and every seeded image is named by one', () => {
  const mediaDir = join(root, 'src/UmbracoSample.Web/uSync/v17/Media');
  const named = readdirSync(mediaDir)
    .flatMap((file) => [...readFileSync(join(mediaDir, file), 'utf8').matchAll(/"src": "\/media\/([^"]+\.(?:png|jpg|jpeg|webp|gif))"/g)].map((m) => m[1]))
    .sort();
  assert.deepEqual(images.map((image) => image.path).sort(), named);
});

test('the palette comes only from the design tokens', () => {
  const tokens = JSON.parse(readFileSync(join(root, 'frontend/tokens/color.json'), 'utf8'));
  const values = JSON.stringify(tokens);
  for (const colour of [colours.background, ...colours.shapes]) {
    const hex = `#${colour.map((c) => c.toString(16).padStart(2, '0')).join('')}`;
    assert.ok(values.includes(hex), hex);
  }
});
