// What a seed media item records about its file (docs/seed-media.md): the pixel size of a PNG or JPEG from its header,
// its byte size and its extension, so a generator can write an image media item as an upload would. Node built-ins
// only. Every read is bounds-checked first, so a short or malformed file fails with an error that names it, never with
// a guessed size or a bare RangeError (ES-034).
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

const PNG_SIGNATURE = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

/** The size from a PNG's IHDR chunk, which always follows the 8-byte signature. */
function pngSize(bytes, name) {
  if (bytes.length < 24 || bytes.toString('latin1', 12, 16) !== 'IHDR') throw new Error(`${name}: the PNG has no complete IHDR chunk`);
  return { width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) };
}

/**
 * The size from a JPEG's first SOF0 (baseline) or SOF2 (progressive) segment, found by walking the segments by their
 * stated length. Any other SOF is refused: the site serves only those two. EXIF orientation is ignored.
 */
function jpegSize(bytes, name) {
  let at = 2;
  while (at < bytes.length) {
    if (bytes[at] !== 0xff) throw new Error(`${name}: no JPEG marker at byte ${at}`);
    // Any number of FF fill bytes may come before a marker (ITU-T T.81, B.1.1.2): the marker code is the first byte after them.
    while (at + 1 < bytes.length && bytes[at + 1] === 0xff) at += 1;
    if (at + 2 > bytes.length) throw new Error(`${name}: the JPEG ends inside a marker at byte ${at}`);
    const marker = bytes[at + 1];
    if (at + 4 > bytes.length) throw new Error(`${name}: the JPEG ends inside a segment length at byte ${at + 2}`);
    const length = bytes.readUInt16BE(at + 2);
    if (length < 2) throw new Error(`${name}: JPEG segment at byte ${at} has length ${length}, under 2`);
    if (at + 2 + length > bytes.length) throw new Error(`${name}: JPEG segment at byte ${at} runs past the end of the file`);
    if (marker === 0xc0 || marker === 0xc2) {
      // Length (2), precision (1), height (2), width (2).
      if (length < 7) throw new Error(`${name}: JPEG frame header at byte ${at} has length ${length}, too short for a size`);
      return { width: bytes.readUInt16BE(at + 7), height: bytes.readUInt16BE(at + 5) };
    }
    if (marker >= 0xc1 && marker <= 0xcf && ![0xc4, 0xc8, 0xcc].includes(marker)) {
      throw new Error(`${name}: JPEG frame type SOF${marker - 0xc0} is not baseline or progressive`);
    }
    at += 2 + length;
  }
  throw new Error(`${name}: the JPEG ends before any frame header`);
}

/** The pixel size of a PNG or JPEG file's bytes; `name` names the file in any error. */
export function imageSize(bytes, name) {
  if (bytes.length >= 8 && PNG_SIGNATURE.every((b, i) => bytes[i] === b)) return pngSize(bytes, name);
  if (bytes.length >= 2 && bytes[0] === 0xff && bytes[1] === 0xd8) return jpegSize(bytes, name);
  throw new Error(`${name}: not a PNG or JPEG file`);
}

/**
 * A seed media file under `root`, at `path` under the media root: its public `src`, pixel size, byte size and
 * lower-cased extension.
 */
export function mediaFile(root, path) {
  const bytes = readFileSync(join(root, path));
  return { src: `/media/${path}`, ...imageSize(bytes, path), bytes: bytes.length, extension: path.split('.').pop().toLowerCase() };
}
