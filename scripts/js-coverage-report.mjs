// Usage: node scripts/js-coverage-report.mjs <raw coverage directory> <source map> [--allow-empty]
// Reads the V8 coverage that the end-to-end tests saved for /dist/site.js (e2e/tests/fixtures.mjs), maps it to source
// lines and prints the summary as Markdown, appending it to the GitHub step summary in CI. Diagnostic only (ES-002):
// it fails only when there is nothing to report, so a broken collection is never mistaken for a clean one. With
// --allow-empty (a filtered run, which may load no page with the module) nothing to report is only a note.
import { createHash } from 'node:crypto';
import { appendFileSync, existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { executed, sourceLines, toMarkdown } from './js-coverage.mjs';

const [directory, mapFile, flag] = process.argv.slice(2);
const allowEmpty = flag === '--allow-empty';
if (!directory || !mapFile || (flag !== undefined && !allowEmpty)) {
  console.error('Usage: node scripts/js-coverage-report.mjs <raw coverage directory> <source map> [--allow-empty]');
  process.exit(2);
}

if (!existsSync(mapFile)) {
  console.error(`No source map at ${mapFile}: run make frontend first.`);
  process.exit(1);
}

const tests = existsSync(directory) ? readdirSync(directory).filter((name) => name.endsWith('.json')) : [];
const entries = tests.flatMap((name) => JSON.parse(readFileSync(join(directory, name), 'utf8')));
if (entries.length === 0) {
  console.error(`No coverage of /dist/site.js in ${directory}.`);
  process.exit(allowEmpty ? 0 : 1);
}

const scripts = new Set(entries.map((entry) => entry.source));
if (scripts.size !== 1) {
  console.error(`The tests saw ${scripts.size} different versions of /dist/site.js; restart the site after make frontend.`);
  process.exit(1);
}

const [script] = scripts;
const map = JSON.parse(readFileSync(mapFile, 'utf8'));
if (map.x_script_sha256 !== createHash('sha256').update(script).digest('hex')) {
  console.error('The source map is for a different build of /dist/site.js than the site served; restart the site after make frontend.');
  process.exit(1);
}

const ran = executed(script.length, entries.map((entry) => entry.functions));
const markdown = toMarkdown(sourceLines(map, script, ran), tests.length);
console.log(markdown);
if (process.env.GITHUB_STEP_SUMMARY) {
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, markdown);
}
