// Every image media item records its pixel size, matching the committed file, so the site can put width and height on
// each <img> and the page does not shift as images load (Lighthouse CLS budget). An upload gets these from Umbraco;
// seeded media carry them in uSync, written by scripts/sample-content.mjs or by hand for the fixtures.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const mediaRoot = join(root, 'src/UmbracoSample.Flagship/uSync/v17/Media');
const seedRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia');

/** Width and height from a PNG's IHDR chunk, which always follows the 8-byte signature. */
const pngSize = (bytes) => ({ width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) });
const value = (text, alias) => new RegExp(`<${alias}>\\s*<Value><!\\[CDATA\\[([^\\]]*)\\]\\]></Value>`).exec(text)?.[1];

const images = readdirSync(mediaRoot)
  .filter((file) => file.endsWith('.config'))
  .map((file) => ({ file, text: readFileSync(join(mediaRoot, file), 'utf8') }))
  .filter(({ text }) => text.includes('<ContentType>Image</ContentType>'));

test('there are image media items to check', () => {
  assert.ok(images.length > 0);
});

test('every image media item records the pixel size of its file', () => {
  const wrong = images.flatMap(({ file, text }) => {
    const src = /"src":\s*"\/media\/([^"]+)"/.exec(text)?.[1];
    if (!src) return [`${file}: no file`];
    const actual = pngSize(readFileSync(join(seedRoot, src)));
    const recorded = { width: Number(value(text, 'umbracoWidth')), height: Number(value(text, 'umbracoHeight')) };
    return recorded.width === actual.width && recorded.height === actual.height
      ? []
      : [`${file}: records ${recorded.width}x${recorded.height}, ${src} is ${actual.width}x${actual.height}`];
  });
  assert.deepEqual(wrong, []);
});

test('the size reader reads a PNG header', () => {
  const header = Buffer.alloc(24);
  header.writeUInt32BE(1200, 16);
  header.writeUInt32BE(675, 20);
  assert.deepEqual(pngSize(header), { width: 1200, height: 675 });
});
