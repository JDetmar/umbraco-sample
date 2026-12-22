// Seed media for the media store (docs/seed-media.md): abstract images in the themes' token colours, written as PNG
// with Node's own zlib, the small PDF, text and spreadsheet downloads, and one JPEG photograph given as bytes (Node cannot
// encode JPEG without a package), so no dependency is added. Pure and deterministic:
// the same name always gives the same picture, and scripts/test/seed-images.test.mjs checks the committed files against a
// fresh run. The compressed bytes of a PNG are not stable: they depend on the zlib that Node links (its own, or the
// system's, as Homebrew's Node uses), so images are compared by chunks, header and pixels (pngDifference), never byte
// for byte.
import { crc32 as zlibCrc32, deflateSync, inflateSync } from 'node:zlib';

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

const SIGNATURE = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);

/** Reverses the PNG row filters (None, Sub, Up, Average, Paeth) of 8-bit truecolour rows, giving the RGB samples. */
function unfilter(filtered, width, height) {
  const step = 3; // Bytes from a sample to the same sample of the pixel on its left.
  const stride = width * step;
  if (filtered.length !== height * (stride + 1)) throw new Error(`the pixel data is ${filtered.length} bytes, the header needs ${height * (stride + 1)}`);
  const pixels = Buffer.alloc(height * stride);
  for (let y = 0; y < height; y += 1) {
    const type = filtered[y * (stride + 1)];
    for (let x = 0; x < stride; x += 1) {
      const a = x >= step ? pixels[y * stride + x - step] : 0;
      const b = y > 0 ? pixels[(y - 1) * stride + x] : 0;
      const c = x >= step && y > 0 ? pixels[(y - 1) * stride + x - step] : 0;
      const p = a + b - c;
      const paeth = Math.abs(p - a) <= Math.abs(p - b) && Math.abs(p - a) <= Math.abs(p - c) ? a : Math.abs(p - b) <= Math.abs(p - c) ? b : c;
      const predictor = [0, a, b, (a + b) >> 1, paeth][type];
      if (predictor === undefined) throw new Error(`row ${y + 1} has filter type ${type}, which PNG does not define`);
      pixels[y * stride + x] = (filtered[y * (stride + 1) + 1 + x] + predictor) & 0xff;
    }
  }
  return pixels;
}

/**
 * Reads a PNG of the kind encodePng writes (8-bit truecolour, not interlaced) into what it shows, apart from how it was
 * compressed and filtered: its chunk types in order (a run of IDAT chunks counts as one), the data of every chunk but
 * IDAT, the IHDR fields, and the RGB pixels, row after row. Any other kind of PNG throws, rather than being compared by
 * rules this file does not test. It also throws on a missing signature, a truncated chunk, a wrong CRC, an IEND that
 * carries data, an empty image, a zlib stream that fails its checksum or has bytes after its end, and pixel data of the
 * wrong size for the header. The CRCs are checked with zlib's crc32, not this file's, so a fault in one does not hide
 * in the other.
 */
export function readPng(bytes) {
  if (bytes.length < SIGNATURE.length || !bytes.subarray(0, SIGNATURE.length).equals(SIGNATURE)) throw new Error('not a PNG: the signature is missing');
  const types = [];
  // Every chunk but IDAT, whose bytes depend on the compressor: an ancillary chunk such as gAMA changes what is shown.
  const others = [];
  const idat = [];
  let header;
  for (let offset = SIGNATURE.length; offset < bytes.length;) {
    if (offset + 12 > bytes.length) throw new Error(`truncated chunk at byte ${offset}`);
    const length = bytes.readUInt32BE(offset);
    const end = offset + 12 + length;
    if (end > bytes.length) throw new Error(`truncated chunk at byte ${offset}`);
    const type = bytes.toString('latin1', offset + 4, offset + 8);
    if (zlibCrc32(bytes.subarray(offset + 4, end - 4)) !== bytes.readUInt32BE(end - 4)) throw new Error(`the ${type} chunk at byte ${offset} fails its CRC`);
    if (type === 'IEND' && length !== 0) throw new Error(`the IEND chunk at byte ${offset} carries ${length} bytes of data`);
    const data = bytes.subarray(offset + 8, end - 4);
    if (!(type === 'IDAT' && types.at(-1) === 'IDAT')) types.push(type);
    if (type === 'IHDR') header = data;
    if (type === 'IDAT') idat.push(data);
    else others.push({ type, data });
    offset = end;
  }
  if (!header || header.length !== 13) throw new Error('no 13-byte IHDR chunk');
  const [width, height] = [header.readUInt32BE(0), header.readUInt32BE(4)];
  // Bit depth, colour type, compression, filter and interlace methods, in IHDR order.
  const format = [...header.subarray(8, 13)];
  if (width === 0 || height === 0) throw new Error(`the header gives an empty image, ${width}×${height}`);
  if (format.join() !== '8,2,0,0,0') throw new Error(`only 8-bit truecolour PNGs that are not interlaced are read: bit depth ${format[0]}, colour type ${format[1]}, methods ${format.slice(2).join('/')}`);
  const stream = Buffer.concat(idat);
  const { buffer: filtered, engine } = inflateSync(stream, { info: true });
  if (engine.bytesWritten !== stream.length) throw new Error(`the IDAT data has ${stream.length - engine.bytesWritten} bytes after the end of its zlib stream`);
  return { types, others, width, height, format, pixels: unfilter(filtered, width, height) };
}

/**
 * How two PNGs differ in what they show, or null when they show the same picture however each was compressed. The
 * answer names the part that differs: the chunks, the header, another chunk's data or the pixels, with the first
 * changed row counted from 1.
 */
export function pngDifference(actual, expected) {
  const [a, e] = [readPng(actual), readPng(expected)];
  if (a.types.join() !== e.types.join()) return `the chunks differ: ${a.types.join(', ')} instead of ${e.types.join(', ')}`;
  const describe = (png) => `${png.width}×${png.height}, bit depth ${png.format[0]}, colour type ${png.format[1]}, methods ${png.format.slice(2).join('/')}`;
  if (describe(a) !== describe(e)) return `the header differs: ${describe(a)} instead of ${describe(e)}`;
  // Equal chunk types put the other chunks in the same order on both sides.
  const otherDiffers = a.others.find(({ data }, i) => !data.equals(e.others[i].data));
  if (otherDiffers) return `the ${otherDiffers.type} chunk's data differs`;
  if (a.pixels.equals(e.pixels)) return null;
  // Equal headers give equal sizes, so both hold the same number of bytes per row.
  const stride = a.pixels.length / a.height;
  const row = (png, y) => png.pixels.subarray(y * stride, (y + 1) * stride);
  const changed = Array.from({ length: a.height }, (_, y) => y).filter((y) => !row(a, y).equals(row(e, y)));
  return `the pixels differ in ${changed.length} of ${a.height} rows, first in row ${changed[0] + 1} from the top`;
}

/**
 * What to commit for a seed image, given the file already there (or null) and a fresh drawing: the file as it is when
 * it shows the same picture, since another zlib compresses the same pixels into other bytes and rewriting them would
 * change the repository with nothing to see; otherwise the drawing. The note says which, and why.
 */
export function chooseSeedImage(existing, drawn) {
  if (!existing) return { bytes: drawn, kept: false, note: 'written' };
  try {
    readPng(existing);
  } catch (error) {
    return { bytes: drawn, kept: false, note: `replaced a file that does not read as a PNG (${error.message})` };
  }
  const difference = pngDifference(existing, drawn);
  return difference === null ? { bytes: existing, kept: true, note: 'unchanged' } : { bytes: drawn, kept: false, note: `redrawn: ${difference}` };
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

/** Reads a theme's colour tokens (frontend/tokens/themes/<theme>/color.json), resolving {color.x} references. */
export function themeColours(tokens) {
  const flat = {};
  const walk = (node, prefix) => {
    for (const [key, value] of Object.entries(node)) {
      if (key.startsWith('$')) continue;
      if (value && typeof value === 'object' && '$value' in value) flat[`${prefix}${key}`] = value.$value;
      else if (value && typeof value === 'object') walk(value, `${prefix}${key}.`);
    }
  };
  walk(tokens.color, '');
  const resolve = (value, depth = 0) => {
    const reference = /^\{color\.(.+)\}$/.exec(value);
    if (!reference) return value;
    if (depth > 5 || !(reference[1] in flat)) throw new Error(`unresolved colour ${value}`);
    return resolve(flat[reference[1]], depth + 1);
  };
  return Object.fromEntries(Object.keys(flat).map((name) => [name, hex(resolve(flat[name]))]));
}

/** The fixtures' flat colours, from the plain theme: the surface behind, the rest for shapes. Unchanged since D1. */
export function palette(tokens) {
  const c = themeColours(tokens);
  return { background: c.surface, shapes: [c.link, c.focus, c['callout.note'], c['callout.warning'], c.border] };
}

/** Renders shapes, last on top, smoothing every edge with 2×2 samples per pixel. */
function render(width, height, background, shapes) {
  const rgb = new Uint8Array(width * height * 3);
  for (let y = 0; y < height; y += 1) {
    for (let x = 0; x < width; x += 1) {
      const sum = [0, 0, 0];
      for (const [dx, dy] of [[0.25, 0.25], [0.75, 0.25], [0.25, 0.75], [0.75, 0.75]]) {
        let colour = background;
        for (const shape of shapes) if (shape.inside(x + dx, y + dy)) colour = shape.colour;
        for (let i = 0; i < 3; i += 1) sum[i] += colour[i];
      }
      for (let i = 0; i < 3; i += 1) rgb[(y * width + x) * 3 + i] = Math.round(sum[i] / 4);
    }
  }
  return encodePng(width, height, rgb);
}

/**
 * The fixtures' drawing: overlapping circles and bars on the surface colour. No text, no figures, nothing
 * recognisable. Kept exactly as it was, so the fixture images do not change.
 */
export function draw(name, width, height, colours) {
  const next = random(seedOf(name));
  const shapes = Array.from({ length: 5 }, (_, i) => {
    const colour = colours.shapes[Math.floor(next() * colours.shapes.length)];
    if (i % 2 === 0) {
      const [cx, cy, r] = [next() * width, next() * height, (0.15 + next() * 0.3) * Math.min(width, height)];
      return { colour, inside: (px, py) => (px - cx) ** 2 + (py - cy) ** 2 <= r ** 2 };
    }
    const [bx, by, bw, bh] = [next() * width * 0.7, next() * height * 0.8, (0.2 + next() * 0.4) * width, (0.06 + next() * 0.12) * height];
    return { colour, inside: (px, py) => px >= bx && px <= bx + bw && py >= by && py <= by + bh };
  });
  return render(width, height, colours.background, shapes);
}

// Shapes for the sample site's images. Each returns { colour, inside(x, y) }.
const disc = (cx, cy, r, colour) => ({ colour, inside: (x, y) => (x - cx) ** 2 + (y - cy) ** 2 <= r * r });
const ring = (cx, cy, r, width, colour) => ({
  colour,
  inside: (x, y) => {
    const d = Math.hypot(x - cx, y - cy);
    return d <= r && d >= r - width;
  },
});
const box = (x0, y0, w, h, colour) => ({ colour, inside: (x, y) => x >= x0 && x <= x0 + w && y >= y0 && y <= y0 + h });
// The area below a gentle wave: base line y0, amplitude a, wavelength l, phase p.
const wave = (y0, a, l, p, colour) => ({ colour, inside: (x, y) => y >= y0 + a * Math.sin((2 * Math.PI * x) / l + p) });
// A quarter disc of radius r with its corner at (cx, cy), opening towards quadrant q (0 to 3).
const quarter = (cx, cy, r, q, colour) => ({
  colour,
  inside: (x, y) => {
    const [dx, dy] = [x - cx, y - cy];
    const right = q === 0 || q === 3;
    const down = q === 0 || q === 1;
    return (right ? dx >= 0 : dx <= 0) && (down ? dy >= 0 : dy <= 0) && dx * dx + dy * dy <= r * r;
  },
});
// A dot grid inside a rectangle: dots of radius r every step pixels.
const dots = (x0, y0, w, h, step, r, colour) => ({
  colour,
  inside: (x, y) => {
    if (x < x0 - r || x > x0 + w + r || y < y0 - r || y > y0 + h + r) return false;
    const nearest = (v, origin, span) => Math.min(Math.max(Math.round((v - origin) / step), 0), Math.floor(span / step)) * step + origin;
    const [gx, gy] = [nearest(x, x0, w), nearest(y, y0, h)];
    return (x - gx) ** 2 + (y - gy) ** 2 <= r * r;
  },
});
// A filled polygon (even-odd rule).
const polygon = (points, colour) => ({
  colour,
  inside: (x, y) => points.reduce((inside, [x1, y1], i) => {
    const [x2, y2] = points[(i + 1) % points.length];
    return (y1 > y) !== (y2 > y) && x < ((x2 - x1) * (y - y1)) / (y2 - y1) + x1 ? !inside : inside;
  }, false),
});
// A five-pointed star centred on (cx, cy).
const star = (cx, cy, r, colour) =>
  polygon(Array.from({ length: 10 }, (_, i) => {
    const [radius, angle] = [i % 2 ? r * 0.45 : r, -Math.PI / 2 + (i * Math.PI) / 5];
    return [cx + radius * Math.cos(angle), cy + radius * Math.sin(angle)];
  }), colour);
// A thick polyline through points.
const line = (points, width, colour) => ({
  colour,
  inside: (x, y) => points.slice(1).some(([x2, y2], i) => {
    const [x1, y1] = points[i];
    const [vx, vy] = [x2 - x1, y2 - y1];
    const t = Math.max(0, Math.min(1, ((x - x1) * vx + (y - y1) * vy) / (vx * vx + vy * vy)));
    return Math.hypot(x - (x1 + t * vx), y - (y1 + t * vy)) <= width / 2;
  }),
});

/** The sample site's colours, from the spruce theme's tokens. */
export function samplePalette(tokens) {
  const c = themeColours(tokens);
  return { spruce: c.brand, deep: c['inverse-line'], copper: c.accent, brass: c['inverse-accent'], sand: c.surface, paper: c.paper, mist: c['on-inverse-muted'], teal: c.link };
}

/**
 * Layered abstract compositions for the sample site, in the spruce palette: arcs, bands and overlapping shapes for
 * heroes and cards, geometric tiles for portraits and plain badges for awards. No people, faces, text or real marks.
 */
export function drawSample(kind, name, width, height, p) {
  const next = random(seedOf(name));
  const pick = (list) => list[Math.floor(next() * list.length)];
  const [w, h, m] = [width, height, Math.min(width, height)];

  if (kind === 'hero') {
    // A spruce field: a deep disc with a brass ring, a dot grid and a copper wave across the foot.
    const [cx, cy] = [w * (0.62 + next() * 0.2), h * (0.25 + next() * 0.2)];
    return render(w, h, p.spruce, [
      disc(cx, cy, m * 0.55, p.deep),
      ring(cx, cy, m * 0.36, m * 0.012, p.brass),
      dots(w * 0.06, h * 0.12, w * 0.22, h * 0.3, m * 0.05, m * 0.007, p.mist),
      wave(h * (0.72 + next() * 0.06), h * 0.06, w * (0.9 + next() * 0.5), next() * 6, p.copper),
      wave(h * 0.9, h * 0.03, w * 0.7, next() * 6, p.deep),
    ]);
  }

  if (kind === 'card') {
    // Three compositions in turn (card-1, card-4: lines; card-2, card-5: discs; card-3, card-6: rings), varied by name.
    const variant = (Number(/(\d+)\.png$/.exec(name)?.[1] ?? 1) - 1) % 3;
    if (variant === 0) {
      // Sand with two rising lines, as on a chart without labels.
      const steps = 6;
      const series = (base, colour) => line(Array.from({ length: steps }, (_, i) => [(w * i) / (steps - 1), h * (base - (i / steps) * 0.35 + (next() - 0.5) * 0.12)]), m * 0.035, colour);
      return render(w, h, p.sand, [box(0, h * 0.82, w, h * 0.18, p.paper), series(0.7, p.spruce), series(0.85, p.copper)]);
    }
    if (variant === 1) {
      // Deep spruce with a brass disc, a copper quarter and a mist bar.
      // Deep spruce with a brass disc, a copper quarter disc rising from the foot and a block of pale dots.
      const flip = next() < 0.5;
      const at = (x) => (flip ? w - x : x);
      const dotsLeft = flip ? w * 0.1 : w * 0.62;
      return render(w, h, p.deep, [
        disc(at(w * (0.22 + next() * 0.1)), h * (0.4 + next() * 0.2), m * (0.26 + next() * 0.08), p.brass),
        quarter(at(w * 0.62), h, m * 0.5, flip ? 3 : 2, p.copper),
        dots(dotsLeft, h * 0.1, w * 0.26, h * 0.22, m * 0.06, m * 0.012, p.mist),
      ]);
    }
    // Paper with overlapping rings and a spruce band.
    const [x, band] = [w * (0.3 + next() * 0.2), h * (0.55 + next() * 0.15)];
    return render(w, h, p.paper, [
      box(0, band, w, h - band, p.spruce),
      disc(x, h * 0.5, m * 0.3, p.copper),
      ring(x + m * 0.4, h * 0.5, m * 0.3, m * 0.03, p.teal),
    ]);
  }

  if (kind === 'portrait') {
    // A geometric tile: a two-tone ground and four quarter discs, one per cell. Abstract, nothing like a face or figure.
    const [top, bottom, a, b] = pick([[p.spruce, p.deep, p.brass, p.copper], [p.deep, p.spruce, p.mist, p.brass], [p.sand, p.paper, p.spruce, p.copper], [p.paper, p.sand, p.teal, p.spruce]]);
    const half = w / 2;
    // The centre of a quarter disc that opens towards quadrant q sits at the opposite corner of its cell.
    const centres = [[0, 0], [half, 0], [half, half], [0, half]];
    return render(w, h, top, [
      box(0, half, w, half, bottom),
      ...[[0, 0], [half, 0], [0, half], [half, half]].map(([x, y], i) => {
        const q = Math.floor(next() * 4);
        const [dx, dy] = centres[q];
        return quarter(x + dx, y + dy, half, q, i % 3 === 0 ? a : b);
      }),
    ]);
  }

  // An award: a badge with a scalloped rim, an inner ring and a star, on sand. No lettering.
  const [cx, cy, r] = [w * 0.5, h * 0.5, h * 0.42];
  // Each award its own colourway, by its number, so no two badges are the same.
  const colourways = [[p.brass, p.spruce], [p.copper, p.deep], [p.spruce, p.brass], [p.teal, p.paper]];
  const [rim, face] = colourways[(Number(/(\d+)\.png$/.exec(name)?.[1] ?? 1) - 1) % colourways.length];
  const scallops = Array.from({ length: 12 }, (_, i) => disc(cx + r * 0.88 * Math.cos((i * Math.PI) / 6), cy + r * 0.88 * Math.sin((i * Math.PI) / 6), r * 0.2, rim));
  return render(w, h, p.sand, [
    ...scallops,
    disc(cx, cy, r * 0.9, rim),
    disc(cx, cy, r * 0.72, face),
    ring(cx, cy, r * 0.6, r * 0.05, rim),
    star(cx, cy, r * 0.38, rim),
  ]);
}

// The sample images live under a versioned folder. The seeder never overwrites a file, so a redraw must use new paths
// for an environment that already holds the old files (dev) to show it: bump the version with every redraw.
export const SAMPLE_VERSION = 'v2';
const sampleImage = (file, kind, width, height) => ({ name: `sample/${file}`, path: `sample/${SAMPLE_VERSION}/${file}`, kind, width, height });

/**
 * The seed images. <code>name</code> is the image's stable identity (it seeds the drawing, and the sample content keys
 * its media item by it); <code>path</code> is where the file lives under the media root.
 */
export const images = [
  ...['hero-with-alt', 'hero-without-alt'].map((file) => ({ name: `fixtures/${file}.png`, path: `fixtures/${file}.png`, kind: 'fixture', width: 1200, height: 675 })),
  ...[1, 2, 3].map((n) => ({ name: `fixtures/logo-${n}.png`, path: `fixtures/logo-${n}.png`, kind: 'fixture', width: 320, height: 160 })),
  // The lightest photograph there is, under the page header's text (docs/components/page-header.md): the worst case for
  // light text on an image, so the end-to-end contrast check reads the overlay at its weakest.
  { name: 'fixtures/page-header-white.png', path: 'fixtures/page-header-white.png', kind: 'white', width: 1600, height: 900 },
  // The sample site (docs/sample-site.md): heroes, card images, abstract portraits (no faces) and award marks.
  ...['home', 'enterprise', 'workforce', 'sustainability'].map((name) => sampleImage(`hero-${name}.png`, 'hero', 1200, 675)),
  ...[1, 2, 3, 4, 5, 6].map((n) => sampleImage(`card-${n}.png`, 'card', 800, 450)),
  // Portraits for ten of the twelve people; two have none (scripts/sample-content.mjs, NO_PHOTO).
  ...[1, 2, 3, 4, 6, 7, 8, 9, 10, 11].map((n) => sampleImage(`portrait-${String(n).padStart(2, '0')}.png`, 'portrait', 240, 240)),
  ...[1, 2, 3, 4].map((n) => sampleImage(`award-${n}.png`, 'award', 320, 160)),
];

/** An image of one colour all over: the plain theme's background, white. */
export function drawWhite(width, height, tokens) {
  const colour = themeColours(tokens).background;
  const rgb = new Uint8Array(width * height * 3);
  for (let i = 0; i < rgb.length; i += 1) rgb[i] = colour[i % 3];
  return encodePng(width, height, rgb);
}

/** Draws one seed image: fixtures in the plain theme's colours, the sample site in the spruce theme's. */
export function drawImage(image, themes) {
  if (image.kind === 'white') return drawWhite(image.width, image.height, themes.plain);
  return image.kind === 'fixture'
    ? draw(image.name, image.width, image.height, palette(themes.plain))
    : drawSample(image.kind, image.name, image.width, image.height, samplePalette(themes.spruce));
}

/** A one-page PDF with a title and a line of text, in the PDF 1.4 syntax every reader opens; offsets are computed. */
export function pdf(title, line) {
  const escape = (text) => text.replace(/[\\()]/g, (c) => `\\${c}`);
  const stream = `BT /F1 20 Tf 72 720 Td (${escape(title)}) Tj /F1 12 Tf 0 -32 Td (${escape(line)}) Tj ET`;
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
    `<< /Length ${stream.length} >>\nstream\n${stream}\nendstream`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
  ];
  let body = '%PDF-1.4\n';
  const offsets = objects.map((object, i) => {
    const offset = body.length;
    body += `${i + 1} 0 obj\n${object}\nendobj\n`;
    return offset;
  });
  const xref = body.length;
  body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}`;
  body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
  return Buffer.from(body, 'latin1');
}

/** A plain-text file, padded with spaces to exactly <code>size</code> bytes when one is given. */
export function text(content, size) {
  const bytes = Buffer.from(content, 'utf8');
  return size && bytes.length < size ? Buffer.concat([bytes, Buffer.alloc(size - bytes.length, 0x20)]) : bytes;
}

/** A spreadsheet in the smallest valid Office Open XML form: a stored (uncompressed) zip of five parts, one sheet. */
export function xlsx(rows) {
  const cell = (value, r, c) => `<c r="${String.fromCharCode(65 + c)}${r + 1}" t="inlineStr"><is><t>${value}</t></is></c>`;
  const parts = [
    ['[Content_Types].xml', '<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>'],
    ['_rels/.rels', '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'],
    ['xl/workbook.xml', '<?xml version="1.0" encoding="UTF-8"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Figures" sheetId="1" r:id="rId1"/></sheets></workbook>'],
    ['xl/_rels/workbook.xml.rels', '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>'],
    ['xl/worksheets/sheet1.xml', `<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>${rows.map((row, r) => `<row r="${r + 1}">${row.map((v, c) => cell(v, r, c)).join('')}</row>`).join('')}</sheetData></worksheet>`],
  ];
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const [name, content] of parts) {
    const data = Buffer.from(content, 'utf8');
    const file = Buffer.from(name, 'utf8');
    const crc = crc32(data);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(data.length, 18);
    local.writeUInt32LE(data.length, 22);
    local.writeUInt16LE(file.length, 26);
    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(data.length, 20);
    central.writeUInt32LE(data.length, 24);
    central.writeUInt16LE(file.length, 28);
    central.writeUInt32LE(offset, 42);
    locals.push(local, file, data);
    centrals.push(central, file);
    offset += 30 + file.length + data.length;
  }
  const directory = Buffer.concat(centrals);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(parts.length, 8);
  end.writeUInt16LE(parts.length, 10);
  end.writeUInt32LE(directory.length, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, directory, end]);
}

// The one JPEG: a synthetic drawing, 800 × 450 px, baseline JPEG, 5388 bytes (an abstract disc and rectangle on a blue
// gradient), given as bytes because Node cannot encode JPEG without a package. It is the photograph that the shared picture
// markup offers as WebP too (docs/components/image.md, "WebP"); the PNG drawings are never offered as WebP.
const PHOTOGRAPH_JPEG = [
  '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',
  'AAVFQAUAAUUAAVAAB88A+gwFBABQAAFBABRQABQQAUAABQQFRQABVAQFRQAAUBAVFAAFUBAUAAAUBAVFAABQBRQQAUAABQQAUAAUUEAFAAAUEBUUAAFAQFRRQAFAQFRQAUABAUBQFAAQFAAFB86CvewAAFAAFQAB',
  'RQABUAABQAVFQAAUAUVFAAQUABQAAQUABQFAVAAAVFAAQUABQFAVAAAUAAVAAAUAAVFAAFABUVAABQAFRUAAVQAFBABQAAFBABQABRQABUAABQB86oPewAUAABQQFRRQABQQFRQAAUBAVFAAFUBAUAAUABAVFABR',
  'QBAUAAUABAUAAUABFFAAFAAQFABUUABFFABUUAAFAQFRQAAUBAUBQFAAQFAAFAAQFAUBQAEFAAVFAAQfPAPoMFAAVFQABVAAVFQAAUABUVAABQBRQABUAABQABUAABQFAVAAAUAAVAAAUBQFQAAFABUVAABQAFRU',
  'UABQAFRUAAFAAUEAFFAAFBABQAAFBABRQAFAQFRQAAUBAVFB86qK+gwAAUBFFRQAAUBAVFABQAEBQABRQBAUAAUABAUAAUUAQFAAFAAQFAAFAARVAAVFAAQUABUUABFUABUUAAFAQFAAFAAQFAUBQAEBQABQAEFA',
  'FFRQAEFAAVFABUAAV88A+g84oIAAqgAKCAACgAKAACCgCigAAgoACgAAgoACgKKCAAAoAAIKAAoAAIqgAoACggAAoACgigAKAAoIAAKAAoIAAqgAKCAACgAKCAoAACqAAoIAAKAAoIAAr//Z',
].join('');

/**
 * The seed files that are not drawn: the downloads the fixtures and the sample site's media centre link to, and the JPEG
 * photograph, given as bytes.
 */
export const files = [
  { path: 'fixtures/annual-report.pdf', make: () => pdf('Fixture annual report', 'Synthetic content for the downloads tests.') },
  { path: 'fixtures/notes.txt', make: () => text('Fixture notes.\nSynthetic content for the downloads tests.\n', 512) },
  { path: 'fixtures/figures.xlsx', make: () => xlsx([['Region', 'Figure'], ['North', '12'], ['South', '9']]) },
  { path: 'sample/annual-review.pdf', make: () => pdf('Example Advisory Group annual review', 'A synthetic document for the sample site.') },
  { path: 'sample/fact-sheet.txt', make: () => text('Example Advisory Group fact sheet\n\nA synthetic fact sheet for the sample site. Every figure is invented.\n') },
  { path: 'fixtures/photograph.jpg', make: () => Buffer.from(PHOTOGRAPH_JPEG, 'base64') },
];

// Run directly: node scripts/seed-images.mjs, to write the images under the Flagship project's SeedMedia folder.
if (import.meta.url === `file://${process.argv[1]}`) {
  const { existsSync, readFileSync, writeFileSync, mkdirSync, rmSync, readdirSync } = await import('node:fs');
  const { dirname, join } = await import('node:path');
  const root = join(dirname(new URL(import.meta.url).pathname), '..');
  const themes = Object.fromEntries(['plain', 'spruce'].map((theme) => [theme, JSON.parse(readFileSync(join(root, `frontend/tokens/themes/${theme}/color.json`), 'utf8'))]));
  // Earlier versions of the sample images leave the repository: an environment that already holds them keeps its copies,
  // and the media items point at the new paths. The first version sat directly in sample/, later ones in sample/v<n>/.
  const sampleRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia/sample');
  for (const entry of readdirSync(sampleRoot, { withFileTypes: true })) {
    const old = entry.isFile() ? entry.name.endsWith('.png') : /^v\d+$/.test(entry.name) && entry.name !== SAMPLE_VERSION;
    if (old) rmSync(join(sampleRoot, entry.name), { recursive: true, force: true });
  }
  let total = 0;
  for (const image of images) {
    const file = join(root, 'src/UmbracoSample.Flagship/SeedMedia', image.path);
    mkdirSync(dirname(file), { recursive: true });
    const { bytes, kept, note } = chooseSeedImage(existsSync(file) ? readFileSync(file) : null, drawImage(image, themes));
    if (!kept) writeFileSync(file, bytes);
    total += bytes.length;
    console.log(`${image.path}: ${bytes.length} bytes, ${note}`);
  }
  for (const file of files) {
    const path = join(root, 'src/UmbracoSample.Flagship/SeedMedia', file.path);
    mkdirSync(dirname(path), { recursive: true });
    const bytes = file.make();
    writeFileSync(path, bytes);
    total += bytes.length;
    console.log(`${file.path}: ${bytes.length} bytes`);
  }
  console.log(`total: ${total} bytes`);
}
