// Block labels: the back office (Umbraco 14 and later) renders block labels with Umbraco Flavored Markdown,
// so a property is written {=alias}. The AngularJS {{alias}} form from Umbraco 13 and earlier shows literally to
// editors. Every label must use the new form, and every {=alias} must name a property its element type has.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('../../src/UmbracoSample.Flagship/uSync/v17/', import.meta.url).pathname;
const read = (dir) => readdirSync(join(root, dir))
  .filter((f) => f.endsWith('.config'))
  .map((f) => ({ file: `${dir}/${f}`, text: readFileSync(join(root, dir, f), 'utf8') }));

const dataTypes = read('DataTypes');
const contentTypes = read('ContentTypes');

// Element type key -> its own property aliases and the keys of its compositions.
const types = new Map(contentTypes.map(({ text }) => {
  const key = /<ContentType Key="([^"]+)"/.exec(text)?.[1];
  const aliases = [...text.matchAll(/<GenericProperty>[\s\S]*?<Alias>([^<]+)<\/Alias>/g)].map((m) => m[1]);
  const compositions = [...text.matchAll(/<Composition Key="([^"]+)"/g)].map((m) => m[1]);
  return [key, { aliases, compositions }];
}));

const aliasesOf = (key, seen = new Set()) => {
  if (seen.has(key) || !types.has(key)) return [];
  seen.add(key);
  const { aliases, compositions } = types.get(key);
  return [...aliases, ...compositions.flatMap((k) => aliasesOf(k, seen))];
};

// Each block in a Block List configuration: its element type key and its label.
const blocks = dataTypes.flatMap(({ file, text }) =>
  [...text.matchAll(/"contentElementTypeKey":\s*"([^"]+)"[^{}]*?"label":\s*"([^"]*)"/g)]
    .map(([, key, label]) => ({ file, key, label })));

test('every block in every data type was read', () => {
  const unread = dataTypes.flatMap(({ file, text }) => {
    const expected = (text.match(/"contentElementTypeKey"/g) ?? []).length;
    const found = blocks.filter((b) => b.file === file).length;
    return expected === found ? [] : [`${file}: ${found} of ${expected} blocks read`];
  });
  assert.deepEqual(unread, []);
  assert.ok(blocks.length > 0);
});

test('no label in any data type uses the old {{alias}} syntax', () => {
  // Every "label" value, read on its own, so a block the pattern above misses is still checked.
  const old = dataTypes.flatMap(({ file, text }) => [...text.matchAll(/"label":\s*"([^"]*)"/g)]
    .map(([, label]) => label)
    .filter((label) => /\{\{|\}\}/.test(label))
    .map((label) => `${file}: ${label}`));
  assert.deepEqual(old, []);
});

test('every {=alias} in a label names a property of its element type', () => {
  const missing = blocks.flatMap((b) => [...b.label.matchAll(/\{=\s*([A-Za-z0-9_]+)\s*\}/g)]
    .map(([, alias]) => alias)
    .filter((alias) => !aliasesOf(b.key).includes(alias))
    .map((alias) => `${b.file}: ${b.label} (no property ${alias})`));
  assert.deepEqual(missing, []);
});

test('the rule catches the old syntax', () => {
  assert.match('Card grid: {{heading}}', /\{\{|\}\}/);
  assert.doesNotMatch('Card grid: {=heading}', /\{\{|\}\}/);
});
