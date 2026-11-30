// Seed images for the media store (docs/seed-media.md): abstract shapes in the design tokens' colours, written as
// PNG with Node's own zlib, so no dependency is added. Pure and deterministic: the same name always gives the same
// bytes, and scripts/test/seed-images.test.mjs checks the committed files against a fresh run.
import { deflateSync } from 'node:zlib';

// CRC-32 as PNG defines it.
const crcTable = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k += 1) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});
const crc32 = (bytes) => {
  let c = 0xffffffff;
  for (const byte of bytes) c = crcTable[(c ^ byte) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
};

const chunk = (type, data) => {
  const out = Buffer.alloc(12 + data.length);
  out.writeUInt32BE(data.length, 0);
  out.write(type, 4, 'ascii');
  data.copy(out, 8);
  out.writeUInt32BE(crc32(out.subarray(4, 8 + data.length)), 8 + data.length);
  return out;
};

/** Encodes RGB pixels (width × height × 3 bytes) as a PNG: 8-bit truecolour, each row filtered with Sub. */
export function encodePng(width, height, rgb) {
  const raw = Buffer.alloc((width * 3 + 1) * height);
  for (let y = 0; y < height; y += 1) {
    const row = y * (width * 3 + 1);
    raw[row] = 1;
    for (let x = 0; x < width * 3; x += 1) {
      const value = rgb[y * width * 3 + x];
      raw[row + 1 + x] = (value - (x >= 3 ? rgb[y * width * 3 + x - 3] : 0)) & 0xff;
    }
  }

  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header.set([8, 2, 0, 0, 0], 8);
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(raw, { level: 9 })),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

// A small seeded generator (mulberry32), so each image's shapes follow from its name alone.
const random = (seed) => () => {
  let t = (seed += 0x6d2b79f5);
  t = Math.imul(t ^ (t >>> 15), t | 1);
  t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};
const seedOf = (name) => [...name].reduce((hash, c) => (Math.imul(hash, 31) + c.charCodeAt(0)) >>> 0, 7);

const hex = (value) => [1, 3, 5].map((i) => Number.parseInt(value.slice(i, i + 2), 16));

/** The flat colours an image may use, from the design tokens: the surface behind, the rest for shapes. */
export function palette(tokens) {
  const c = tokens.color;
  return { background: hex(c.surface.$value), shapes: [c.link.$value, c.focus.$value, c.callout.note.$value, c.callout.warning.$value, c.border.$value].map(hex) };
}

/**
 * Draws one abstract image: overlapping circles and bars on the surface colour, each edge smoothed with 2×2
 * samples. No text, no figures, nothing recognisable.
 */
export function draw(name, width, height, colours) {
  const next = random(seedOf(name));
  const shapes = Array.from({ length: 5 }, (_, i) => {
    const colour = colours.shapes[Math.floor(next() * colours.shapes.length)];
    return i % 2 === 0
      ? { kind: 'circle', x: next() * width, y: next() * height, r: (0.15 + next() * 0.3) * Math.min(width, height), colour }
      : { kind: 'bar', x: next() * width * 0.7, y: next() * height * 0.8, w: (0.2 + next() * 0.4) * width, h: (0.06 + next() * 0.12) * height, colour };
  });
  const inside = (shape, px, py) =>
    shape.kind === 'circle'
      ? (px - shape.x) ** 2 + (py - shape.y) ** 2 <= shape.r ** 2
      : px >= shape.x && px <= shape.x + shape.w && py >= shape.y && py <= shape.y + shape.h;

  const rgb = new Uint8Array(width * height * 3);
  for (let y = 0; y < height; y += 1) {
    for (let x = 0; x < width; x += 1) {
      const sum = [0, 0, 0];
      for (const [dx, dy] of [[0.25, 0.25], [0.75, 0.25], [0.25, 0.75], [0.75, 0.75]]) {
        let colour = colours.background;
        for (const shape of shapes) if (inside(shape, x + dx, y + dy)) colour = shape.colour;
        for (let i = 0; i < 3; i += 1) sum[i] += colour[i];
      }
      for (let i = 0; i < 3; i += 1) rgb[(y * width + x) * 3 + i] = Math.round(sum[i] / 4);
    }
  }

  return encodePng(width, height, rgb);
}

/** The seed images: the path under the media root that each uSync media item expects, and its size. */
export const images = [
  { path: 'fixtures/hero-with-alt.png', width: 1200, height: 675 },
  { path: 'fixtures/hero-without-alt.png', width: 1200, height: 675 },
  { path: 'fixtures/logo-1.png', width: 320, height: 160 },
  { path: 'fixtures/logo-2.png', width: 320, height: 160 },
  { path: 'fixtures/logo-3.png', width: 320, height: 160 },
];

// Run directly: node scripts/seed-images.mjs, to write the images under the Web project's SeedMedia folder.
if (import.meta.url === `file://${process.argv[1]}`) {
  const { readFileSync, writeFileSync, mkdirSync } = await import('node:fs');
  const { dirname, join } = await import('node:path');
  const root = join(dirname(new URL(import.meta.url).pathname), '..');
  const colours = palette(JSON.parse(readFileSync(join(root, 'frontend/tokens/color.json'), 'utf8')));
  let total = 0;
  for (const image of images) {
    const file = join(root, 'src/UmbracoSample.Web/SeedMedia', image.path);
    mkdirSync(dirname(file), { recursive: true });
    const png = draw(image.path, image.width, image.height, colours);
    writeFileSync(file, png);
    total += png.length;
    console.log(`${image.path}: ${png.length} bytes`);
  }
  console.log(`total: ${total} bytes`);
}
