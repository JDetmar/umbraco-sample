import { test } from 'node:test';
import assert from 'node:assert/strict';
import { decodeMappings, decodeVlq, executed, sourceLines, toMarkdown } from '../js-coverage.mjs';

test('VLQ fields decode, negative and multi-digit values included', () => {
  assert.deepEqual(decodeVlq('AAAA'), [0, 0, 0, 0]);
  assert.deepEqual(decodeVlq('AAgBC'), [0, 0, 16, 1]);
  assert.deepEqual(decodeVlq('D'), [-1]);
  assert.throws(() => decodeVlq('g'), /Unfinished/);
  assert.throws(() => decodeVlq('*'), /Not a source map VLQ digit/);
});

test('mappings become absolute positions, and segments without a source are left out', () => {
  assert.deepEqual(decodeMappings('AAAA,C;AACA,aACA'), [
    { line: 0, column: 0, source: 0, sourceLine: 0 },
    { line: 1, column: 0, source: 0, sourceLine: 1 },
    { line: 1, column: 13, source: 0, sourceLine: 2 },
  ]);
});

test('the innermost range decides whether a character ran, and any run counts', () => {
  const script = [{ ranges: [{ startOffset: 0, endOffset: 10, count: 1 }] }, { ranges: [{ startOffset: 2, endOffset: 6, count: 0 }, { startOffset: 3, endOffset: 4, count: 2 }] }];
  assert.deepEqual([...executed(10, [script])], [1, 1, 0, 1, 0, 0, 1, 1, 1, 1]);
  const other = [{ ranges: [{ startOffset: 0, endOffset: 10, count: 1 }] }];
  assert.deepEqual([...executed(10, [script, other])], [1, 1, 1, 1, 1, 1, 1, 1, 1, 1]);
});

// Generated: "a();\nfunction f(){b()}\n". Source line 1 is the call; lines 2 and 3 are f, which never runs.
const script = 'a();\nfunction f(){b()}\n';
const map = { sources: ['src/x.js'], mappings: 'AAAA;AACA,aACA' };
const neverCallsF = [{ ranges: [{ startOffset: 0, endOffset: script.length, count: 1 }] }, { ranges: [{ startOffset: 5, endOffset: 22, count: 0 }] }];

test('a source line ran when any code mapped to it ran', () => {
  assert.deepEqual(sourceLines(map, script, executed(script.length, [neverCallsF])), [{ file: 'src/x.js', lines: 3, covered: 1, notRun: '2-3' }]);
});

test('the summary lists each file with the lines no test ran', () => {
  const markdown = toMarkdown([{ file: 'src/x.js', lines: 3, covered: 1, notRun: '2-3' }], 4);
  assert.match(markdown, /from 4 tests/);
  assert.match(markdown, /\| src\/x\.js \| 33\.3% \(1\/3\) \| 2-3 \|/);
});
