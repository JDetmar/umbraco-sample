// The seed videos and the MP4 reader's corpus are reproducible and small (docs/seed-media.md). Whether the site accepts
// each is for the reader's own tests, tests/UmbracoSample.Domain.Tests/Media/Mp4CorpusTests.cs.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { box, corpus, videos, ycbcr } from '../seed-video.mjs';

const root = join(dirname(new URL(import.meta.url).pathname), '..', '..');
const seedRoot = join(root, 'src/UmbracoSample.Flagship/SeedMedia');
const corpusRoot = join(root, 'tests/UmbracoSample.Domain.Tests/Media/corpus');

const committed = [
  ...videos.map(({ path, make }) => ({ path, file: join(seedRoot, path), make })),
  ...Object.entries(corpus).map(([name, make]) => ({ path: `corpus/${name}`, file: join(corpusRoot, name), make })),
];

// Nothing in these files is compressed by a library, so unlike the PNGs they are the same bytes on every Node build.
test('every committed video and generated corpus file is byte for byte what the script makes', () => {
  const different = committed.filter(({ file, make }) => !readFileSync(file).equals(make())).map(({ path }) => path);
  assert.deepEqual(different, [], 'run node scripts/seed-video.mjs');
});

test('the corpus holds only generated files and saved regressions', () => {
  const stray = readdirSync(corpusRoot).filter((name) => !(name in corpus) && !/^(valid|invalid-[a-z0-9]+)-regression-[a-z0-9-]+\.mp4$/.test(name));
  assert.deepEqual(stray, []);
});

test('each video and corpus file stays under 30 KB', () => {
  const large = committed.filter(({ make }) => make().length > 30_000).map(({ path }) => path);
  assert.deepEqual(large, []);
});

test('a colour becomes the video-range BT.709 values a decoder expects', () => {
  assert.deepEqual(ycbcr([255, 255, 255]), [235, 128, 128]);
  assert.deepEqual(ycbcr([0, 0, 0]), [16, 128, 128]);
  assert.deepEqual(ycbcr([255, 0, 0]), [63, 102, 240]);
});

test('a box is its size, its type and its content', () => {
  assert.deepEqual([...box('free', Buffer.from([7, 8]))], [0, 0, 0, 10, 0x66, 0x72, 0x65, 0x65, 7, 8]);
});
