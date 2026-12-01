// The site module's coverage by source line, from the V8 coverage the end-to-end tests collect in Chromium (ES-002:
// a diagnostic, never a gate). Pure functions over plain data, so the arithmetic is tested without a browser.
import { lineRanges } from './coverage-policy.mjs';

const BASE64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';

// One Base64 VLQ field list, such as "AAgBC" -> [0, 0, 16, 1].
export function decodeVlq(segment) {
  const values = [];
  let value = 0;
  let shift = 0;
  for (const character of segment) {
    const digit = BASE64.indexOf(character);
    if (digit < 0) throw new Error(`Not a source map VLQ digit: ${character}`);
    value += (digit & 31) << shift;
    if (digit & 32) {
      shift += 5;
    } else {
      values.push(value & 1 ? -(value >>> 1) : value >>> 1);
      value = 0;
      shift = 0;
    }
  }

  if (shift !== 0) throw new Error(`Unfinished VLQ value in ${segment}`);
  return values;
}

// A source map's mappings as absolute positions: [{ line, column, source, sourceLine }], lines and columns from 0.
// Segments that map to no source are left out.
export function decodeMappings(mappings) {
  const out = [];
  let source = 0;
  let sourceLine = 0;
  let sourceColumn = 0;
  let name = 0;
  mappings.split(';').forEach((text, line) => {
    let column = 0;
    for (const segment of text.split(',')) {
      if (segment === '') continue;
      const fields = decodeVlq(segment);
      column += fields[0];
      if (fields.length >= 4) {
        source += fields[1];
        sourceLine += fields[2];
        sourceColumn += fields[3];
        if (fields.length >= 5) name += fields[4];
        out.push({ line, column, source, sourceLine });
      }
    }
  });

  return out;
}

// Which characters of a script ran, from V8 block coverage: every range of every function, painted outermost first,
// so the innermost range that holds a character decides its count. Several runs of the same script are combined: a
// character ran if it ran in any of them.
export function executed(length, runs) {
  const ran = new Uint8Array(length);
  for (const functions of runs) {
    const counts = new Int32Array(length).fill(-1);
    const ranges = functions.flatMap((fn) => fn.ranges).sort((a, b) => a.startOffset - b.startOffset || b.endOffset - a.endOffset);
    for (const range of ranges) {
      counts.fill(range.count, range.startOffset, Math.min(range.endOffset, length));
    }

    counts.forEach((count, offset) => {
      if (count > 0) ran[offset] = 1;
    });
  }

  return ran;
}

// Each source file's lines, from 1, that the bundle maps code to, and whether any of that code ran.
export function sourceLines(map, script, ran) {
  const lineStarts = [0];
  for (let i = 0; i < script.length; i++) {
    if (script[i] === '\n') lineStarts.push(i + 1);
  }

  const files = new Map(map.sources.map((source) => [source, new Map()]));
  for (const { line, column, source, sourceLine } of decodeMappings(map.mappings)) {
    const offset = lineStarts[line] + column;
    const lines = files.get(map.sources[source]);
    if (offset >= script.length || !lines) continue;
    lines.set(sourceLine + 1, (lines.get(sourceLine + 1) ?? false) || ran[offset] === 1);
  }

  return [...files].sort(([a], [b]) => a.localeCompare(b)).map(([file, lines]) => {
    const notRun = [...lines].filter(([, hit]) => !hit).map(([number]) => number);
    return { file, lines: lines.size, covered: lines.size - notRun.length, notRun: lineRanges(notRun) };
  });
}

export function toMarkdown(files, tests) {
  const rate = (covered, total) => (total === 0 ? 'n/a' : `${((100 * covered) / total).toFixed(1)}% (${covered}/${total})`);
  return [
    '### Coverage of the site module by the end-to-end tests (diagnostic, ES-002)',
    '',
    `Collected in Chromium from ${tests} test${tests === 1 ? '' : 's'} and mapped to source lines through the build's source map. No floor.`,
    '',
    '| File | Lines | Lines not run |',
    '|---|---|---|',
    ...files.map((file) => `| ${file.file} | ${rate(file.covered, file.lines)} | ${file.notRun || ''} |`),
    '',
  ].join('\n');
}
