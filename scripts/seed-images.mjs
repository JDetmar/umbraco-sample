// Seed media for the media store (docs/seed-media.md): abstract images in the design tokens' colours, written as PNG
// with Node's own zlib, and the small PDF, text and spreadsheet downloads, so no dependency is added. Pure and deterministic: the same name always gives the same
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

/** The flat colours an image may use, from the plain theme's tokens: the surface behind, the rest for shapes. */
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
  // The sample site (docs/sample-site.md): heroes, card images, abstract portraits (no faces) and award marks.
  ...['home', 'enterprise', 'workforce', 'sustainability'].map((name) => ({ path: `sample/hero-${name}.png`, width: 1200, height: 675 })),
  ...[1, 2, 3, 4, 5, 6].map((n) => ({ path: `sample/card-${n}.png`, width: 800, height: 450 })),
  // Portraits for ten of the twelve people; two have none (scripts/sample-content.mjs, NO_PHOTO).
  ...[1, 2, 3, 4, 6, 7, 8, 9, 10, 11].map((n) => ({ path: `sample/portrait-${String(n).padStart(2, '0')}.png`, width: 240, height: 240 })),
  ...[1, 2, 3, 4].map((n) => ({ path: `sample/award-${n}.png`, width: 320, height: 160 })),
];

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

/** The seed files that are not images: the downloads the fixtures and the sample site's media centre link to. */
export const files = [
  { path: 'fixtures/annual-report.pdf', make: () => pdf('Fixture annual report', 'Synthetic content for the downloads tests.') },
  { path: 'fixtures/notes.txt', make: () => text('Fixture notes.\nSynthetic content for the downloads tests.\n', 512) },
  { path: 'fixtures/figures.xlsx', make: () => xlsx([['Region', 'Figure'], ['North', '12'], ['South', '9']]) },
  { path: 'sample/annual-review.pdf', make: () => pdf('Example Advisory Group annual review', 'A synthetic document for the sample site.') },
  { path: 'sample/fact-sheet.txt', make: () => text('Example Advisory Group fact sheet\n\nA synthetic fact sheet for the sample site. Every figure is invented.\n') },
];

// Run directly: node scripts/seed-images.mjs, to write the images under the Flagship project's SeedMedia folder.
if (import.meta.url === `file://${process.argv[1]}`) {
  const { readFileSync, writeFileSync, mkdirSync } = await import('node:fs');
  const { dirname, join } = await import('node:path');
  const root = join(dirname(new URL(import.meta.url).pathname), '..');
  const colours = palette(JSON.parse(readFileSync(join(root, 'frontend/tokens/themes/plain/color.json'), 'utf8')));
  let total = 0;
  for (const image of images) {
    const file = join(root, 'src/UmbracoSample.Flagship/SeedMedia', image.path);
    mkdirSync(dirname(file), { recursive: true });
    const png = draw(image.path, image.width, image.height, colours);
    writeFileSync(file, png);
    total += png.length;
    console.log(`${image.path}: ${png.length} bytes`);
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
