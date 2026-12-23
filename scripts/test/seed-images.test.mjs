// The seed images are reproducible, small, abstract PNGs at the paths their uSync media items expect (docs/seed-media.md).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { constants, crc32, deflateSync, inflateSync } from 'node:zlib';
import { imageSize } from '../media-item.mjs';
import { videos } from '../seed-video.mjs';
import { chooseSeedImage, draw, drawImage, drawSample, encodePng, files, images, palette, pngDifference, readPng, samplePalette, SAMPLE_VERSION } from '../seed-images.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const themes = Object.fromEntries(['plain', 'spruce'].map((theme) => [theme, JSON.parse(readFileSync(join(root, `frontend/tokens/themes/${theme}/color.json`), 'utf8'))]));
const colours = palette(themes.plain);
const seedRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia');

// The images are compared by what they show, not byte for byte: the compressed bytes depend on the zlib that Node links,
// which differs between Node builds (Homebrew's Node uses the system's zlib), while the pixels do not.
test('the committed images show exactly what the script draws', () => {
  const differenceOf = (image) => {
    try {
      return pngDifference(readFileSync(join(seedRoot, image.path)), drawImage(image, themes));
    } catch (error) {
      return `does not read as a PNG (${error.message})`;
    }
  };
  const differences = images.map((image) => [image.path, differenceOf(image)]).filter(([, difference]) => difference).map(([path, difference]) => `${path}: ${difference}`);
  assert.deepEqual(differences, [], `${differences.length} committed images differ from the drawing; if the drawing changed on purpose, run node scripts/seed-images.mjs (docs/seed-media.md)`);
});

// PNGs built by hand for the tests below, without readPng or encodePng, so neither checks itself.
const SIGNATURE = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
const chunk = (type, data) => {
  const out = Buffer.alloc(12 + data.length);
  out.writeUInt32BE(data.length, 0);
  out.write(type, 4, 'latin1');
  data.copy(out, 8);
  out.writeUInt32BE(crc32(out.subarray(4, 8 + data.length)), 8 + data.length);
  return out;
};
const ihdr = (width, height) => {
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header.set([8, 2, 0, 0, 0], 8); // 8-bit truecolour, as the script writes.
  return chunk('IHDR', header);
};
const IEND = chunk('IEND', Buffer.alloc(0));
const pngOf = (width, height, idatData, ...more) => Buffer.concat([SIGNATURE, ihdr(width, height), chunk('IDAT', idatData), ...more, IEND]);
/** The compressed pixel data of a PNG this script wrote: its one IDAT chunk follows the signature and the IHDR. */
const idatOf = (png) => {
  assert.equal(png.toString('latin1', 37, 41), 'IDAT');
  return png.subarray(41, 41 + png.readUInt32BE(33));
};
/** RGB rows filtered with one PNG filter type for every row, as another encoder might choose. */
const filterRows = (width, height, rgb, type) => {
  const stride = width * 3;
  const at = (x, y) => (x < 0 || y < 0 ? 0 : rgb[y * stride + x]);
  const out = Buffer.alloc((stride + 1) * height);
  for (let y = 0; y < height; y += 1) {
    out[y * (stride + 1)] = type;
    for (let x = 0; x < stride; x += 1) {
      const [a, b, c] = [at(x - 3, y), at(x, y - 1), at(x - 3, y - 1)];
      const p = a + b - c;
      const paeth = Math.abs(p - a) <= Math.abs(p - b) && Math.abs(p - a) <= Math.abs(p - c) ? a : Math.abs(p - b) <= Math.abs(p - c) ? b : c;
      out[y * (stride + 1) + 1 + x] = (at(x, y) - [0, a, b, (a + b) >> 1, paeth][type]) & 0xff;
    }
  }
  return out;
};
const sampleRgb = (width, height) => Uint8Array.from({ length: width * height * 3 }, (_, i) => (i * 37 + 11 * (i % 7)) & 0xff);

test('an image compressed differently still shows the same picture', () => {
  const drawn = drawImage(images.find((image) => image.kind === 'portrait'), themes);
  const rows = inflateSync(idatOf(drawn));
  const variants = [{ level: 0 }, { level: 1 }, { level: 6, memLevel: 9 }, { level: 9, strategy: constants.Z_FILTERED }].map((options) => [options, pngOf(240, 240, deflateSync(rows, options))]);
  // Some zlib build may happen to match the drawing's bytes for one variant; level 0 stores the rows, so it never does.
  assert.ok(variants.some(([, other]) => !other.equals(drawn)), 'every variant gave the same bytes, so this test proves nothing');
  for (const [options, other] of variants) assert.equal(pngDifference(other, drawn), null, JSON.stringify(options));
});

test('Paeth predicts from the nearest of left, above and upper-left, a tie going to left, then above, as PNG defines', () => {
  // Worked by hand, not by the encoder: the second row is Paeth-filtered. Its first pixel predicts from the one above.
  // In its second, red is a tie between left and upper-left (a 0, b 15, c 10: left wins), green a tie between above
  // and upper-left (a 15, b 0, c 10: above wins), and blue has upper-left nearest (a 10, b 20, c 15: upper-left wins).
  const rows = Buffer.from([0, 10, 10, 15, 15, 0, 20, 4, 246, 5, 251, 7, 7, 248]);
  assert.deepEqual([...readPng(pngOf(2, 2, deflateSync(rows))).pixels], [10, 10, 15, 15, 0, 20, 0, 15, 10, 7, 7, 7]);
});

test('the pixels are read the same whichever row filter the encoder chose, and so is the comparison', () => {
  const [width, height] = [5, 4];
  const rgb = sampleRgb(width, height);
  for (const [type, name] of ['None', 'Sub', 'Up', 'Average', 'Paeth'].entries()) {
    const png = pngOf(width, height, deflateSync(filterRows(width, height, rgb, type)));
    assert.deepEqual([...readPng(png).pixels], [...rgb], name);
    assert.equal(pngDifference(png, encodePng(width, height, rgb)), null, name);
  }
});

test('one changed pixel is reported as changed pixels, with its row counted from 1', () => {
  const rgb = new Uint8Array(4 * 3 * 3).fill(200);
  const changed = rgb.slice();
  changed[(2 * 4 + 1) * 3] = 201; // The third row from the top, second pixel, red.
  assert.equal(pngDifference(encodePng(4, 3, changed), encodePng(4, 3, rgb)), 'the pixels differ in 1 of 3 rows, first in row 3 from the top');
});

test('a different size is reported as a different header, not as pixels', () => {
  const rgb = new Uint8Array(6 * 3).fill(10);
  assert.equal(pngDifference(encodePng(3, 2, rgb), encodePng(2, 3, rgb)), 'the header differs: 3×2, bit depth 8, colour type 2, methods 0/0/0 instead of 2×3, bit depth 8, colour type 2, methods 0/0/0');
});

test('an extra or changed chunk is reported as such, but pixel data split over several IDAT chunks is not', () => {
  const rows = filterRows(1, 1, [1, 2, 3], 0);
  const png = pngOf(1, 1, deflateSync(rows));
  const withGamma = (value) => pngOf(1, 1, deflateSync(rows), chunk('gAMA', Buffer.from(value)));
  assert.equal(pngDifference(withGamma([0, 0, 0xb1, 0x8f]), png), 'the chunks differ: IHDR, IDAT, gAMA, IEND instead of IHDR, IDAT, IEND');
  assert.equal(pngDifference(withGamma([0, 0, 0xb1, 0x8f]), withGamma([0, 1, 0x86, 0xa0])), "the gAMA chunk's data differs");
  const stream = deflateSync(rows);
  const split = Buffer.concat([SIGNATURE, ihdr(1, 1), chunk('IDAT', stream.subarray(0, 4)), chunk('IDAT', stream.subarray(4)), IEND]);
  assert.equal(pngDifference(split, png), null);
});

test('a damaged file fails loudly instead of comparing equal', () => {
  const rows = filterRows(2, 1, [255, 0, 0, 0, 0, 255], 1);
  const png = pngOf(2, 1, deflateSync(rows));
  const wrongCrc = Buffer.from(png);
  wrongCrc[45] ^= 1; // A byte inside the IDAT data.
  assert.throws(() => readPng(wrongCrc), /the IDAT chunk at byte 33 fails its CRC/);
  assert.throws(() => readPng(png.subarray(0, png.length - 4)), /truncated chunk/);
  assert.throws(() => readPng(Buffer.from('GIF89a')), /the signature is missing/);
  const wrongAdler = Buffer.from(deflateSync(rows));
  wrongAdler[wrongAdler.length - 1] ^= 1; // The zlib stream's own checksum, with a correct chunk CRC around it.
  assert.throws(() => readPng(pngOf(2, 1, wrongAdler)), /incorrect data check/);
  assert.throws(() => readPng(pngOf(2, 1, Buffer.concat([deflateSync(rows), Buffer.from('junk')]))), /4 bytes after the end of its zlib stream/);
  assert.throws(() => readPng(Buffer.concat([SIGNATURE, ihdr(2, 1), chunk('IDAT', deflateSync(rows)), chunk('IEND', Buffer.from('hello'))])), /IEND chunk at byte \d+ carries 5 bytes/);
  assert.throws(() => readPng(pngOf(3, 1, deflateSync(rows))), /the pixel data is 7 bytes, the header needs 10/);
  assert.throws(() => readPng(pngOf(0, 1, deflateSync(Buffer.from([0])))), /the header gives an empty image, 0×1/);
  const badFilter = Buffer.from(rows);
  badFilter[0] = 5;
  assert.throws(() => readPng(pngOf(2, 1, deflateSync(badFilter))), /row 1 has filter type 5/);
});

test('a kind of PNG the script never writes is refused, not compared by rules nothing tests', () => {
  const rows = deflateSync(Buffer.from([0, 1, 2, 3]));
  const withFormat = (format) => {
    const header = Buffer.alloc(13);
    header.writeUInt32BE(1, 0);
    header.writeUInt32BE(1, 4);
    header.set(format, 8);
    return Buffer.concat([SIGNATURE, chunk('IHDR', header), chunk('IDAT', rows), IEND]);
  };
  assert.throws(() => readPng(withFormat([8, 6, 0, 0, 0])), /only 8-bit truecolour PNGs that are not interlaced are read: bit depth 8, colour type 6/);
  assert.throws(() => readPng(withFormat([16, 2, 0, 0, 0])), /bit depth 16, colour type 2/);
  assert.throws(() => readPng(withFormat([8, 2, 0, 0, 1])), /methods 0\/0\/1/);
});

test('the script keeps a committed image that shows the same picture, and writes one that is missing, unreadable or different', () => {
  const [width, height] = [5, 4];
  const rgb = sampleRgb(width, height);
  const drawn = encodePng(width, height, rgb);
  const recompressed = pngOf(width, height, deflateSync(inflateSync(idatOf(drawn)), { level: 0 }));
  assert.ok(!recompressed.equals(drawn), 'the stored copy must differ in bytes, or keeping it proves nothing');
  assert.deepEqual(chooseSeedImage(recompressed, drawn), { bytes: recompressed, kept: true, note: 'unchanged' });
  assert.deepEqual(chooseSeedImage(null, drawn), { bytes: drawn, kept: false, note: 'written' });
  assert.deepEqual(chooseSeedImage(Buffer.from('version https://git-lfs.github.com/spec/v1\n'), drawn), { bytes: drawn, kept: false, note: 'replaced a file that does not read as a PNG (not a PNG: the signature is missing)' });
  const other = rgb.slice();
  other[0] ^= 1;
  assert.deepEqual(chooseSeedImage(encodePng(width, height, other), drawn), { bytes: drawn, kept: false, note: 'redrawn: the pixels differ in 1 of 4 rows, first in row 1 from the top' });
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

test('SeedMedia holds exactly the listed images, files and videos, so nothing stale or stray ships', () => {
  assert.deepEqual(onDisk().sort(), [...images, ...files, ...videos].map((seed) => seed.path).sort());
});

test('no two seed images show the same picture', () => {
  const seen = new Map();
  for (const image of images) {
    const read = () => {
      try {
        return readPng(readFileSync(join(seedRoot, image.path)));
      } catch (error) {
        assert.fail(`${image.path} does not read as a PNG (${error.message})`);
      }
    };
    const { width, height, pixels } = read();
    const picture = `${width}×${height}:${pixels.toString('base64')}`;
    assert.ok(!seen.has(picture), `${image.path} is the same as ${seen.get(picture)}`);
    seen.set(picture, image.path);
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
  assert.deepEqual([...images, ...files, ...videos].map((seed) => seed.path).sort(), named);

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

test('the white fixture photograph is the plain theme\'s background, white, all over', () => {
  const white = images.find((image) => image.kind === 'white');
  const { width, height, pixels } = readPng(drawImage(white, themes));
  assert.deepEqual([width, height], [1600, 900]);
  assert.ok(pixels.every((value) => value === 255), 'every channel of every pixel is 255');
});

test('the sample images live under the current version, so a redraw reaches environments that hold the old files', () => {
  for (const image of images.filter((i) => i.kind !== 'fixture' && i.kind !== 'white')) assert.ok(image.path.startsWith(`sample/${SAMPLE_VERSION}/`), image.path);
});

test('the photograph is a JPEG of 800 × 450, the one seed file the site offers as WebP too', () => {
  const photograph = readFileSync(join(seedRoot, 'fixtures/photograph.jpg'));
  assert.deepEqual([...photograph.subarray(0, 2)], [0xff, 0xd8], 'a JPEG starts with the start-of-image marker');
  assert.deepEqual(imageSize(photograph, 'fixtures/photograph.jpg'), { width: 800, height: 450 });
});
