// Every image media item records its pixel size, matching the committed file, so the site can put width and height on
// each <img> and the page does not shift as images load (Lighthouse CLS budget). An upload gets these from Umbraco;
// seeded media carry them in uSync, written by scripts/sample-content.mjs or by hand for the fixtures.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, mkdtempSync, mkdirSync, writeFileSync, rmSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { tmpdir } from 'node:os';
import { imageSize, mediaFile } from '../media-item.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const mediaRoot = join(root, 'src/UmbracoSample.Flagship/uSync/v17/Media');
const seedRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia');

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
    const actual = imageSize(readFileSync(join(seedRoot, src)), src);
    const recorded = { width: Number(value(text, 'umbracoWidth')), height: Number(value(text, 'umbracoHeight')) };
    return recorded.width === actual.width && recorded.height === actual.height
      ? []
      : [`${file}: records ${recorded.width}x${recorded.height}, ${src} is ${actual.width}x${actual.height}`];
  });
  assert.deepEqual(wrong, []);
});

// The shared size reader (scripts/media-item.mjs). Every fixture is built from bytes, with its size written in as a
// literal (ES-004); no image is committed for these tests.

/** A PNG header, signature and IHDR chunk, with width 1200 and height 675. */
const pngHeader = () => {
  const header = Buffer.alloc(24);
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]).copy(header, 0);
  header.writeUInt32BE(13, 8);
  header.write('IHDR', 12, 'latin1');
  header.writeUInt32BE(1200, 16);
  header.writeUInt32BE(675, 20);
  return header;
};

const SOI = [0xff, 0xd8];
/** APP0 (JFIF), length 16. */
const APP0 = [0xff, 0xe0, 0x00, 0x10, 0x4a, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00];
/** DQT, length 67: one table of 64 ones. */
const DQT = [0xff, 0xdb, 0x00, 0x43, 0x00, ...Array(64).fill(1)];
/** COM, length 7: "hello". */
const COM = [0xff, 0xfe, 0x00, 0x07, 0x68, 0x65, 0x6c, 0x6c, 0x6f];
/** A frame header of the given type, length 17: precision 8, height 675 (0x02A3), width 1200 (0x04B0), three components. */
const sof = (marker) => [0xff, marker, 0x00, 0x11, 0x08, 0x02, 0xa3, 0x04, 0xb0, 0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01];
const jpeg = (...parts) => Buffer.from(parts.flat());

test('the size reader reads a PNG header', () => {
  assert.deepEqual(imageSize(pngHeader(), 'header.png'), { width: 1200, height: 675 });
});

test('the size reader reads a baseline JPEG', () => {
  assert.deepEqual(imageSize(jpeg(SOI, APP0, DQT, sof(0xc0)), 'baseline.jpg'), { width: 1200, height: 675 });
});

test('the size reader reads a progressive JPEG, past a comment', () => {
  assert.deepEqual(imageSize(jpeg(SOI, APP0, COM, sof(0xc2)), 'progressive.jpg'), { width: 1200, height: 675 });
});

test('the size reader skips FF fill bytes before a marker', () => {
  assert.deepEqual(imageSize(jpeg(SOI, APP0, DQT, [0xff], sof(0xc0)), 'filled.jpg'), { width: 1200, height: 675 });
  assert.deepEqual(imageSize(jpeg(SOI, [0xff, 0xff], APP0, COM, [0xff], sof(0xc2)), 'filled.jpg'), { width: 1200, height: 675 });
});

const failures = [
  ['a JPEG that ends in fill bytes', () => jpeg(SOI, APP0, [0xff, 0xff]), /ends inside a marker/],
  ['an extended sequential JPEG (SOF1)', () => jpeg(SOI, APP0, sof(0xc1)), /SOF1/],
  ['a lossless JPEG (SOF3)', () => jpeg(SOI, APP0, sof(0xc3)), /SOF3/],
  ['a segment length of 1', () => jpeg(SOI, [0xff, 0xe0, 0x00, 0x01], sof(0xc0)), /length 1, under 2/],
  ['a segment that runs past the end of the file', () => jpeg(SOI, [0xff, 0xe0, 0x00, 0x20, 0x00, 0x00]), /past the end/],
  ['a file cut off inside a segment length', () => jpeg(SOI, [0xff, 0xe0, 0x00]), /inside a segment length/],
  ['a frame header with a stated length of 2', () => jpeg(SOI, [0xff, 0xc0, 0x00, 0x02], DQT), /too short for a size/],
  ['a PNG cut off just after its IHDR tag', () => pngHeader().subarray(0, 16), /IHDR/],
  ['a JPEG that ends before any frame header', () => jpeg(SOI, APP0, DQT), /before any frame header/],
  ['a byte other than FF where a marker belongs', () => jpeg(SOI, [0x00, 0xe0, 0x00, 0x04, 0x00, 0x00]), /no JPEG marker/],
  ['a GIF', () => Buffer.from('GIF89a\x01\x00\x01\x00', 'latin1'), /not a PNG or JPEG/],
  ['an empty file', () => Buffer.alloc(0), /not a PNG or JPEG/],
];
for (const [what, bytes, reason] of failures) {
  test(`the size reader refuses ${what}, naming the file`, () => {
    assert.throws(() => imageSize(bytes(), 'seed/broken.img'), (error) => {
      assert.ok(!(error instanceof RangeError), `a bounds check fails first, not Node: ${error.message}`);
      assert.match(error.message, /^seed\/broken\.img: /);
      assert.match(error.message, reason);
      return true;
    });
  });
}

test('a media file records its src, pixel size, byte size and lower-cased extension', () => {
  const temp = mkdtempSync(join(tmpdir(), 'media-item-'));
  try {
    mkdirSync(join(temp, 'site'));
    writeFileSync(join(temp, 'site', 'Photo.PNG'), pngHeader());
    assert.deepEqual(mediaFile(temp, 'site/Photo.PNG'), { src: '/media/site/Photo.PNG', width: 1200, height: 675, bytes: 24, extension: 'png' });
  } finally {
    rmSync(temp, { recursive: true, force: true });
  }
});
