// Block labels: the back office (Umbraco 14 and later) renders block labels with Umbraco Flavored Markdown,
// so a property is written {=alias}. The AngularJS {{alias}} form from Umbraco 13 and earlier shows literally to
// editors. Every label must use the new form, and every {=alias} must name a property its element type has.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const root = new URL('../../src/UmbracoSample.Web/uSync/v17/', import.meta.url).pathname;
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

test('the block configurations were found', () => {
  assert.ok(blocks.length >= 20, `found only ${blocks.length} block labels`);
});

test('no block label uses the old {{alias}} syntax', () => {
  const old = blocks.filter((b) => /\{\{|\}\}/.test(b.label));
  assert.deepEqual(old.map((b) => `${b.file}: ${b.label}`), []);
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
