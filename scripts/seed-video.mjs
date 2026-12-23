// Seed video for the media store (docs/seed-media.md), and the corpus of the MP4 reader's tests
// (tests/UmbracoSample.Domain.Tests/Media/corpus), written with Node built-ins only, so no video tool is a dependency
// (specs/20261214-215738-page-header-background-video, research R4). Pure and deterministic: the same call always gives the
// same bytes, and scripts/test/seed-video.test.mjs checks the committed files byte for byte.
//
// The video is H.264 Constrained Baseline: one intra frame whose macroblocks are raw samples (I_PCM), then frames in which
// every macroblock is skipped, which repeat it. That needs no transform and no entropy coder. References below are to
// ITU-T H.264 and ISO/IEC 14496-12.

import { SAMPLE_VERSION } from './seed-images.mjs';

const FPS = 10;
const MACROBLOCK = 16;

/** Writes bits, most significant first, with H.264's Exp-Golomb codes (clause 9.1). */
class Bits {
  #bytes = [];
  #count = 0;

  u(value, bits) {
    for (let i = bits - 1; i >= 0; i -= 1) {
      if (this.#count % 8 === 0) this.#bytes.push(0);
      if ((value >>> i) & 1) this.#bytes[this.#bytes.length - 1] |= 0x80 >> this.#count % 8;
      this.#count += 1;
    }
    return this;
  }

  ue(value) {
    const length = 32 - Math.clz32(value + 1);
    return this.u(0, length - 1).u(value + 1, length);
  }

  se(value) {
    return this.ue(value > 0 ? 2 * value - 1 : -2 * value);
  }

  align() {
    while (this.#count % 8 !== 0) this.u(0, 1);
    return this;
  }

  bytes(values) {
    if (this.#count % 8 !== 0) throw new Error('bytes must start on a byte');
    for (const value of values) this.#bytes.push(value);
    this.#count += values.length * 8;
    return this;
  }

  /** The bytes with the stop bit that ends every NAL unit's payload (clause 7.3.2.11). */
  end() {
    return Buffer.from(this.u(1, 1).align().#bytes);
  }
}

/** A NAL unit: its header byte, then the payload with a 03 after any two zero bytes that a value of 3 or less follows (7.4.1). */
function nal(refIdc, type, payload) {
  const out = [(refIdc << 5) | type];
  let zeros = 0;
  for (const byte of payload) {
    if (zeros === 2 && byte <= 3) {
      out.push(3);
      zeros = 0;
    }
    out.push(byte);
    zeros = byte === 0 ? zeros + 1 : 0;
  }
  return Buffer.from(out);
}

/** An RGB colour as 8-bit BT.709 limited-range Y, Cb and Cr, which the stream declares. */
export function ycbcr([r, g, b]) {
  const [R, G, B] = [r / 255, g / 255, b / 255];
  const y = 0.2126 * R + 0.7152 * G + 0.0722 * B;
  return [16 + 219 * y, 128 + (224 * (B - y)) / 1.8556, 128 + (224 * (R - y)) / 1.5748].map(Math.round);
}

const LEVEL = 30; // Level 3.0.
const PROFILE = [66, 0xe0, LEVEL]; // Constrained Baseline: "avc1.42E01E".

/** The sequence parameter set (7.3.2.1.1): the size in macroblocks, cropped to the picture's own. */
function sequenceParameters(width, height) {
  const [across, down] = [Math.ceil(width / MACROBLOCK), Math.ceil(height / MACROBLOCK)];
  const [right, bottom] = [(across * MACROBLOCK - width) / 2, (down * MACROBLOCK - height) / 2];
  const bits = new Bits().bytes(PROFILE)
    .ue(0) // seq_parameter_set_id
    .ue(0) // log2_max_frame_num_minus4: the frame number wraps at 16
    .ue(2) // pic_order_cnt_type 2: frames are shown in the order they are decoded
    .ue(1).u(0, 1) // one reference frame, no gaps
    .ue(across - 1).ue(down - 1)
    .u(1, 1).u(1, 1) // frames only, 8x8 inference
    .u(right || bottom ? 1 : 0, 1);
  if (right || bottom) bits.ue(0).ue(right).ue(0).ue(bottom);
  bits.u(1, 1) // The video's usability information (annex E), to declare the colours:
    .u(0, 1).u(0, 1) // no aspect ratio, no overscan
    .u(1, 1).u(5, 3).u(0, 1).u(1, 1).u(1, 8).u(1, 8).u(1, 8) // limited range, BT.709 throughout
    .u(0, 1).u(0, 1).u(0, 1).u(0, 1).u(0, 1).u(0, 1); // no chroma location, timing, HRD, picture structure or restrictions
  return nal(3, 7, bits.end());
}

/** The picture parameter set (7.3.2.2), every option off. */
const pictureParameters = () => nal(3, 8, new Bits().ue(0).ue(0).u(0, 1).u(0, 1).ue(0).ue(0).ue(0).u(0, 1).u(0, 2).se(0).se(0).se(0).u(0, 1).u(0, 1).u(0, 1).end());

/** The first frame: an intra slice (7.3.3) of I_PCM macroblocks, each the colour that <code>colourAt</code> gives its place. */
function keyFrame(width, height, colourAt) {
  const [across, down] = [Math.ceil(width / MACROBLOCK), Math.ceil(height / MACROBLOCK)];
  const bits = new Bits().ue(0).ue(7).ue(0).u(0, 4).ue(0).u(0, 1).u(0, 1).se(0);
  for (let row = 0; row < down; row += 1) {
    for (let column = 0; column < across; column += 1) {
      const [y, cb, cr] = ycbcr(colourAt((column + 0.5) / across, (row + 0.5) / down));
      bits.ue(25).align().bytes(Buffer.alloc(256, y)).bytes(Buffer.alloc(64, cb)).bytes(Buffer.alloc(64, cr));
    }
  }
  return nal(3, 5, bits.end());
}

/** A later frame: a predicted slice that skips every macroblock, so it shows the frame before it again. */
function repeatFrame(number, macroblocks) {
  return nal(2, 1, new Bits().ue(0).ue(5).ue(0).u(number % 16, 4).u(0, 1).u(0, 1).u(0, 1).se(0).ue(macroblocks).end());
}

/** The samples of a still video: each frame's NAL units, with a four-byte length in place of a start code. */
function stillVideo(width, height, seconds, colourAt) {
  const macroblocks = Math.ceil(width / MACROBLOCK) * Math.ceil(height / MACROBLOCK);
  const sample = (unit) => Buffer.concat([u32(unit.length), unit]);
  return [
    sample(keyFrame(width, height, colourAt)),
    ...Array.from({ length: seconds * FPS - 1 }, (_, i) => sample(repeatFrame(i + 1, macroblocks))),
  ];
}

const u16 = (...values) => { const out = Buffer.alloc(values.length * 2); values.forEach((v, i) => out.writeUInt16BE(v, i * 2)); return out; };
const u32 = (...values) => { const out = Buffer.alloc(values.length * 4); values.forEach((v, i) => out.writeUInt32BE(v >>> 0, i * 4)); return out; };

/** A box: its size, its four-letter type and its content. */
export function box(type, ...content) {
  const body = Buffer.concat(content);
  return Buffer.concat([u32(body.length + 8), Buffer.from(type, 'latin1'), body]);
}

const UPRIGHT = [0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000];
const QUARTER_TURN = [0, 0x10000, 0, -0x10000, 0, 0, 0, 0, 0x40000000];
const TIMESCALE = 1000;

/** The sample entry of an H.264 track, with the decoder's parameter sets in its avcC box (ISO/IEC 14496-15). */
function sampleEntry(codec, width, height) {
  const [sps, pps] = [sequenceParameters(width, height), pictureParameters()];
  const configuration = Buffer.concat([Buffer.from([1, ...PROFILE, 0xff, 0xe1]), u16(sps.length), sps, Buffer.from([1]), u16(pps.length), pps]);
  return box(codec, Buffer.alloc(6), u16(1), Buffer.alloc(16), u16(width, height), u32(0x480000, 0x480000, 0), u16(1), Buffer.alloc(32), u16(24, 0xffff), box('avcC', configuration));
}

/** A track. <code>offset</code> is where its samples start in the file, one after another. */
function track({ id, handler, codec, entries, width, height, seconds, headerSeconds, mediaSeconds, matrix, samples, offset, extra }) {
  const isVideo = handler === 'vide';
  const entry = isVideo ? sampleEntry(codec, width, height) : box(codec, Buffer.alloc(6), u16(1), Buffer.alloc(8), u16(1, 16), u32(0), u32(TIMESCALE << 16));
  return box('trak',
    box('tkhd', u32(3, 0, 0, id, 0, headerSeconds * TIMESCALE, 0, 0), u16(0, 0, isVideo ? 0 : 0x100, 0), u32(...matrix), u32(width << 16, height << 16)),
    box('mdia',
      box('mdhd', u32(0, 0, 0, TIMESCALE, mediaSeconds * TIMESCALE), u16(0x55c4, 0)),
      box('hdlr', u32(0, 0), Buffer.from(handler, 'latin1'), u32(0, 0, 0), Buffer.from('Seed\0', 'latin1')),
      box('minf',
        isVideo ? box('vmhd', u32(1, 0, 0)) : box('smhd', u32(0, 0)),
        box('dinf', box('dref', u32(0, 1), box('url ', u32(1)))),
        box('stbl',
          box('stsd', u32(0, entries), ...Array.from({ length: entries }, () => entry)),
          box('stts', u32(0, 1, samples.length, (seconds * TIMESCALE) / samples.length)),
          ...(isVideo ? [box('stss', u32(0, 1, 1))] : []),
          box('stsc', u32(0, 1, 1, samples.length, 1)),
          box('stsz', u32(0, 0, samples.length, ...samples.map((s) => s.length))),
          box('stco', u32(0, 1, offset))))),
    ...extra);
}

const FTYP = box('ftyp', Buffer.from('isom', 'latin1'), u32(0x200), Buffer.from('isomiso2avc1mp41', 'latin1'));

/**
 * An MP4 file. Everything beyond the picture, its size and its length is there for the reader's corpus: what a file could
 * state that the site must refuse, or must accept although it is unusual.
 */
export function mp4({
  width = 160, height = 90, seconds = 2, colourAt = () => [255, 255, 255], samples = stillVideo(width, height, seconds, colourAt),
  handlers = ['vide'], codec = 'avc1', entries = 1, matrix = UPRIGHT, movieSeconds = seconds, headerSeconds = seconds, mediaSeconds = seconds,
  brand = FTYP, beforeMovie = [], inMovie = [], inTrack = [], afterMovie = [],
} = {}) {
  const media = box('mdat', ...samples);
  const movie = (offset) => box('moov',
    box('mvhd', u32(0, 0, 0, TIMESCALE, movieSeconds * TIMESCALE, 0x10000), u16(0x100, 0), u32(0, 0, ...UPRIGHT, 0, 0, 0, 0, 0, 0, handlers.length + 1)),
    ...handlers.map((handler, i) => track({ id: i + 1, handler, codec: handler === 'vide' ? codec : 'mp4a', entries, width, height, seconds, headerSeconds, mediaSeconds, matrix, samples, offset, extra: inTrack })),
    ...inMovie);
  // The movie box comes first, so a browser can start before it has the whole file; its length does not depend on the offset.
  const before = [brand, ...beforeMovie];
  const start = Buffer.concat([...before, movie(0)]).length + 8;
  return Buffer.concat([...before, movie(start), media, ...afterMovie]);
}

const WHITE = () => [255, 255, 255];
/** Two tones, and black where the page header's control sits, so its contrast is checked over the darkest frame there is. */
const TWO_TONE = (x, y) => (x > 0.6 && y > 0.5 ? [0, 0, 0] : y < 0.5 ? [31, 78, 121] : [214, 224, 232]);
/** The sample site's clip: broad bands in its theme's greens. */
const BANDS = (x, y) => (x + y < 0.7 ? [18, 53, 45] : x + y < 1.3 ? [31, 77, 66] : [46, 100, 87]);

/** The seed videos, at their paths under the media root. */
export const videos = [
  { path: 'fixtures/page-header-white.mp4', make: () => mp4({ colourAt: WHITE }) },
  { path: 'fixtures/page-header-video.mp4', make: () => mp4({ colourAt: TWO_TONE }) },
  // On dev as well, where fixtures are not published: the post-deployment smoke test asks Blob storage for ranges of it.
  { path: `sample/${SAMPLE_VERSION}/background.mp4`, make: () => mp4({ colourAt: BANDS }) },
];

const key = (name) => { const value = Buffer.from(name, 'latin1'); return Buffer.concat([u32(value.length + 8), Buffer.from('mdta', 'latin1'), value]); };
const LOCATION = 'com.apple.quicktime.location.ISO6709';
const POSITION = Buffer.from('+00.0000+000.0000/', 'latin1');
const XYZ = box('\u00a9xyz', u16(POSITION.length, 0x15c7), POSITION);
const LOCI = box('loci', u32(0), u16(0x55c4), Buffer.from('\0\0', 'latin1'), u32(0, 0, 0), Buffer.from('earth\0\0', 'latin1'));
const HANDLER = box('hdlr', u32(0, 0), Buffer.from('mdta', 'latin1'), u32(0, 0, 0), Buffer.alloc(1));
const keyed = (name) => [HANDLER, box('keys', u32(0, 1), key(name)), box('ilst', box('\0\0\0\u0001', box('data', u32(1, 0), POSITION)))];
const isoMeta = (...children) => box('meta', u32(0), ...children);
const quickTimeMeta = (...children) => box('meta', ...children);
const HTML = Buffer.from('<!doctype html><script>alert(1)</script>', 'latin1');

// The corpus's own files need no picture, so they stay a few hundred bytes: the reader looks at structure only.
const NO_PICTURE = [Buffer.from([0, 0, 0, 1, 0x09])];
const small = (options = {}) => mp4({ samples: NO_PICTURE, ...options });
/** A file with the size of its first box of a type overwritten. */
const resized = (type, size) => { const file = small(); file.writeUInt32BE(size, file.indexOf(type, 0, 'latin1') - 4); return file; };

/**
 * The reader's corpus: valid-* must be accepted and invalid-<reason>-* refused for that reason. The two size limits are
 * tested in memory instead, so the repository holds no 4 MB files.
 */
export const corpus = {
  'valid-longest.mp4': () => small({ seconds: 20 }),
  'valid-largest-frame.mp4': () => small({ width: 1920, height: 1080 }),
  'valid-portrait-upright.mp4': () => small({ width: 608, height: 1080 }),
  'valid-avc3.mp4': () => small({ codec: 'avc3' }),
  'valid-other-metadata.mp4': () => small({ inMovie: [box('udta', isoMeta(...keyed('com.apple.quicktime.make')), u32(0))] }),
  'valid-html-in-free-box.mp4': () => mp4({ beforeMovie: [box('free', HTML)] }),
  'valid-html-in-media-data.mp4': () => mp4({ samples: [...stillVideo(160, 90, 2, WHITE), HTML] }),
  'invalid-toolong-every-header.mp4': () => small({ seconds: 21 }),
  'invalid-toolong-track-header-only.mp4': () => small({ headerSeconds: 21 }),
  'invalid-toolong-media-header-only.mp4': () => small({ mediaSeconds: 21 }),
  'invalid-toowideortall-wide.mp4': () => small({ width: 1922, height: 1080 }),
  'invalid-toowideortall-tall.mp4': () => small({ width: 1920, height: 1082 }),
  'invalid-toowideortall-portrait.mp4': () => small({ width: 1080, height: 1920 }),
  'invalid-toowideortall-turned-portrait.mp4': () => small({ width: 1920, height: 1080, matrix: QUARTER_TURN }),
  'invalid-hasaudio.mp4': () => small({ handlers: ['vide', 'soun'] }),
  'invalid-hasaudio-only.mp4': () => small({ handlers: ['soun'] }),
  'invalid-haslocationmetadata-xyz.mp4': () => small({ inMovie: [box('udta', XYZ)] }),
  'invalid-haslocationmetadata-loci-in-track.mp4': () => small({ inTrack: [box('udta', LOCI)] }),
  'invalid-haslocationmetadata-iso-meta.mp4': () => small({ inMovie: [box('udta', isoMeta(...keyed(LOCATION)))] }),
  'invalid-haslocationmetadata-quicktime-meta.mp4': () => small({ inMovie: [quickTimeMeta(...keyed(LOCATION))] }),
  'invalid-haslocationmetadata-track-meta.mp4': () => small({ inTrack: [isoMeta(...keyed(LOCATION))] }),
  'invalid-haslocationmetadata-file-meta.mp4': () => small({ afterMovie: [isoMeta(...keyed(LOCATION))] }),
  'invalid-haslocationmetadata-item.mp4': () => small({ inMovie: [box('udta', isoMeta(HANDLER, box('ilst', XYZ)))] }),
  'invalid-morethanonetrack.mp4': () => small({ handlers: ['vide', 'vide'] }),
  'invalid-noth264-hevc.mp4': () => small({ codec: 'hvc1' }),
  'invalid-noth264-two-sample-entries.mp4': () => small({ entries: 2 }),
  'invalid-notmp4-html.mp4': () => HTML,
  'invalid-notmp4-html-before-ftyp.mp4': () => Buffer.concat([HTML, small()]),
  'invalid-notmp4-quicktime.mp4': () => small({ brand: box('ftyp', Buffer.from('qt  ', 'latin1'), u32(0x200), Buffer.from('qt  ', 'latin1')) }),
  'invalid-notmp4-empty.mp4': () => Buffer.alloc(0),
  'invalid-unreadable-no-movie.mp4': () => Buffer.concat([FTYP, box('mdat', Buffer.alloc(8))]),
  'invalid-unreadable-two-movies.mp4': () => { const file = small(); const at = file.indexOf('moov', 0, 'latin1') - 4; return Buffer.concat([file, file.subarray(at, at + file.readUInt32BE(at))]); },
  'invalid-unreadable-fragmented.mp4': () => small({ afterMovie: [box('moof', box('mfhd', u32(0, 1)))] }),
  'invalid-unreadable-announces-fragments.mp4': () => small({ inMovie: [box('mvex', box('trex', u32(0, 1, 1, 0, 0, 0)))] }),
  'invalid-unreadable-no-duration.mp4': () => small({ movieSeconds: 0 }),
  'invalid-unreadable-truncated.mp4': () => { const file = small(); return file.subarray(0, file.length - 4); },
  'invalid-unreadable-box-past-the-end.mp4': () => resized('trak', 0x7fffffff),
  'invalid-unreadable-box-under-its-header.mp4': () => resized('mdia', 7),
  'invalid-unreadable-box-of-size-zero.mp4': () => resized('mdia', 0),
  'invalid-unreadable-long-size-past-the-end.mp4': () => Buffer.concat([small(), u32(1), Buffer.from('free', 'latin1'), u32(0xffffffff, 0xffffffff)]),
  'invalid-unreadable-too-many-boxes.mp4': () => small({ inMovie: [box('udta', ...Array.from({ length: 600 }, () => box('free')))] }),
};

// Run directly: node scripts/seed-video.mjs, to write the seed videos and the corpus.
if (import.meta.url === `file://${process.argv[1]}`) {
  const { mkdirSync, readdirSync, rmSync, writeFileSync } = await import('node:fs');
  const { dirname, join } = await import('node:path');
  const root = join(dirname(new URL(import.meta.url).pathname), '..');
  for (const { path, make } of videos) {
    const file = join(root, 'src/UmbracoSample.Flagship/SeedMedia', path);
    mkdirSync(dirname(file), { recursive: true });
    const bytes = make();
    writeFileSync(file, bytes);
    console.log(`${path}: ${bytes.length} bytes`);
  }
  // A file saved here because it once broke the reader has "-regression-" in its name, and stays.
  const folder = join(root, 'tests/UmbracoSample.Domain.Tests/Media/corpus');
  mkdirSync(folder, { recursive: true });
  for (const name of readdirSync(folder)) if (!name.includes('-regression-') && !(name in corpus)) rmSync(join(folder, name));
  for (const [name, make] of Object.entries(corpus)) writeFileSync(join(folder, name), make());
  console.log(`corpus: ${Object.keys(corpus).length} files`);
}
