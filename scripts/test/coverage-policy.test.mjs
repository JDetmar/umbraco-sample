import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { checkFloors, lineRanges, measuredNothing, mergeReports, parseCobertura, summarise, toMarkdown } from '../coverage-policy.mjs';

const report = (pkg, lines) => `<?xml version="1.0"?>
<coverage line-rate="0" branch-rate="0"><packages><package name="${pkg}"><classes>
<class name="${pkg}.A" filename="${pkg}/Area/A.cs"><methods><method name="M"><lines>
${lines.map(([n, hits]) => `<line number="${n}" hits="${hits}" branch="False" />`).join('')}
</lines></method></methods><lines>
${lines.map(([n, hits, cond]) => `<line number="${n}" hits="${hits}" branch="${cond ? 'True' : 'False'}"${cond ? ` condition-coverage="x (${cond})"` : ''} />`).join('')}
</lines></class></classes></package></packages></coverage>`;

test('lines are counted once, not again from their methods', () => {
  const [row] = summarise(parseCobertura(report('P', [[1, 1], [2, 0]])));
  assert.equal(row.lines, 2);
  assert.equal(row.covered, 1);
  assert.equal(row.line, 50);
});

test('branches come from condition coverage', () => {
  const [row] = summarise(parseCobertura(report('P', [[1, 1, '1/2'], [2, 1, '2/2']])));
  assert.equal(row.branches, 4);
  assert.equal(row.branchesHit, 3);
  assert.equal(row.branch, 75);
});

test('a line covered by any report counts as covered', () => {
  const merged = mergeReports([parseCobertura(report('P', [[1, 0]])), parseCobertura(report('P', [[1, 3]]))]);
  assert.equal(summarise(merged)[0].covered, 1);
});

test('rows are split by top-level folder inside the assembly', () => {
  const [row] = summarise(parseCobertura(report('P', [[1, 1]])));
  assert.deepEqual(row.areas.map((area) => area.area), ['Area']);
});

test('a module below its floor fails; one at or above passes', () => {
  const summary = summarise(parseCobertura(report('P', [[1, 1], [2, 1], [3, 1], [4, 0]])));
  assert.equal(checkFloors(summary, { P: { line: 75 } }).length, 0);
  assert.match(checkFloors(summary, { P: { line: 80 } })[0], /P: line coverage 75.0% is below its floor of 80%/);
});

test('a module without a floor never fails, however low', () => {
  const summary = summarise(parseCobertura(report('P', [[1, 0]])));
  assert.deepEqual(checkFloors(summary, {}), []);
});

test('a misspelled floor fails closed instead of applying nothing', () => {
  const summary = summarise(parseCobertura(report('P', [[1, 1]])));
  assert.match(checkFloors(summary, { P: { lines: 95 } })[0], /only "line" and "branch"/);
});

test('a floor on a module with no report fails closed', () => {
  assert.equal(checkFloors([], { Missing: { line: 50 } }).length, 1);
});

test('a floor on a module with no measured lines fails closed, though another module was measured', () => {
  const summary = summarise(mergeReports([parseCobertura(report('P', [[1, 1]])), parseCobertura(report('Empty', []))]));
  assert.deepEqual(checkFloors(summary, { P: { line: 50 }, Empty: { line: 50, branch: 50 } }), ['Empty: no measured lines, but it has a floor.']);
});

test('something that is not a Cobertura report is refused', () => {
  assert.throws(() => parseCobertura('<html></html>'));
  assert.throws(() => parseCobertura(undefined));
});

test('the markdown names the floor for each assembly', () => {
  const markdown = toMarkdown(summarise(parseCobertura(report('P', [[1, 1]]))), { P: { line: 90 } });
  assert.match(markdown, /\| \*\*P\*\* \| 100\.0% \(1\/1\) \| n\/a \| line 90% \|/);
});

test('file names relative to different sources are the same file', () => {
  const withSource = (source, filename, hits) => `<coverage><sources><source>${source}</source></sources><packages><package name="P"><classes>
<class name="P.A" filename="${filename}"><lines><line number="1" hits="${hits}" /></lines></class></classes></package></packages></coverage>`;
  const merged = mergeReports([
    parseCobertura(withSource('/repo/src/P/Area/', 'A.cs', 0)),
    parseCobertura(withSource('/repo/src/', 'P/Area/A.cs', 2)),
  ]);
  const [row] = summarise(merged);
  assert.equal(row.lines, 1);
  assert.equal(row.covered, 1);
  assert.deepEqual(row.areas.map((area) => area.area), ['Area']);
});

test('lines no test ran read as compact ranges', () => {
  assert.equal(lineRanges([9, 1, 2, 3, 7, 10, 2]), '1-3, 7, 9-10');
  assert.equal(lineRanges([]), '');
});

test('each file lists the lines no test ran', () => {
  const [row] = summarise(parseCobertura(report('P', [[1, 1], [2, 0], [3, 0], [5, 0]])));
  assert.deepEqual(row.files.map(({ file, notRun }) => ({ file, notRun })), [{ file: 'Area/A.cs', notRun: '2-3, 5' }]);
});

test('the per-file table is only there when asked for, and leaves out fully covered files', () => {
  const summary = summarise(mergeReports([parseCobertura(report('P', [[1, 1], [2, 0]])), parseCobertura(report('Q', [[1, 1]]))]));
  assert.doesNotMatch(toMarkdown(summary, {}), /<details>/);
  const markdown = toMarkdown(summary, {}, { title: 'T', note: 'N', files: true });
  assert.match(markdown, /^### T\n\nN\n/);
  assert.match(markdown, /\| P \| Area\/A\.cs \| 50\.0% \(1\/2\) \| n\/a \| 2 \|/);
  assert.doesNotMatch(markdown, /\| Q \|/);
});

test('options left out keep the title and note of the fast tests', () => {
  const markdown = toMarkdown(summarise(parseCobertura(report('P', [[1, 0]]))), {}, { files: true });
  assert.match(markdown, /^### Coverage of the fast tests/);
  assert.match(markdown, /<details>/);
});

// Reports that measured nothing: no assembly at all, and an assembly with no line (the profiler did not attach).
const noPackages = '<?xml version="1.0"?>\n<coverage line-rate="0" branch-rate="0"><packages /></coverage>';
const noLines = '<?xml version="1.0"?>\n<coverage line-rate="0" branch-rate="0"><packages><package name="P"><classes /></package></packages></coverage>';
const empty = [['no packages', noPackages], ['packages with no lines', noLines]];

for (const [name, xml] of empty) {
  test(`a report with ${name} says that nothing was measured, never that every line ran`, () => {
    const summary = summarise(parseCobertura(xml));
    assert.equal(measuredNothing(summary), true);
    const markdown = toMarkdown(summary, {}, { files: true });
    assert.match(markdown, /Nothing was measured\. The reports contain no measured lines\./);
    assert.doesNotMatch(markdown, /Every measured line ran/);
    assert.doesNotMatch(markdown, /\| Assembly/);
    assert.doesNotMatch(markdown, /Only assemblies with a floor/);
  });
}

test('a report with measured lines is not empty and keeps its table', () => {
  const summary = summarise(parseCobertura(report('P', [[1, 1]])));
  assert.equal(measuredNothing(summary), false);
  const markdown = toMarkdown(summary, {});
  assert.match(markdown, /\| Assembly \/ area \|/);
  assert.match(markdown, /Only assemblies with a floor can fail the build\./);
  assert.doesNotMatch(markdown, /Nothing was measured/);
  assert.match(toMarkdown(summary, {}, { files: true }), /Every measured line ran\./);
});

test('a report whose lines all have zero hits still measured something', () => {
  assert.equal(measuredNothing(summarise(parseCobertura(report('P', [[1, 0]])))), false);
});

// The script runs in a child process with its own CI and step-summary environment, so the result does not depend on
// the runner's own CI=true, and nothing reaches the real job summary (ES-005).
const script = fileURLToPath(new URL('../coverage-report.mjs', import.meta.url));
function run(xml, args, ci) {
  const directory = mkdtempSync(join(tmpdir(), 'coverage-report-'));
  try {
    writeFileSync(join(directory, 'empty.cobertura.xml'), xml);
    const summaryFile = join(directory, 'step-summary.md');
    writeFileSync(summaryFile, '');
    const env = { ...process.env, GITHUB_STEP_SUMMARY: summaryFile };
    delete env.CI;
    if (ci !== undefined) {
      env.CI = ci;
    }

    const resolved = args.map((arg) => (typeof arg === 'function' ? arg(directory) : arg));
    const result = spawnSync(process.execPath, [script, directory, ...resolved], { env, encoding: 'utf8' });
    return { ...result, summary: readFileSync(summaryFile, 'utf8') };
  } finally {
    rmSync(directory, { recursive: true, force: true });
  }
}

for (const [name, xml] of empty) {
  test(`in CI, the integration report fails on a report with ${name}`, () => {
    const result = run(xml, ['--suite', 'integration'], '1');
    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stdout, /Nothing was measured\./);
    assert.match(result.stderr, /Profiler was not initialized/);
    assert.match(result.summary, /Nothing was measured\. The reports contain no measured lines\./);
    assert.doesNotMatch(result.summary, /\| Assembly/);
    assert.doesNotMatch(result.summary, /Every measured line ran/);
  });

  for (const [label, ci] of [['unset', undefined], ['empty', '']]) {
    test(`with CI ${label}, the integration report warns and passes on a report with ${name}`, () => {
      const result = run(xml, ['--suite', 'integration'], ci);
      assert.equal(result.status, 0, result.stderr);
      assert.match(result.stderr, /Warning: nothing was measured by the integration tests\..*CI fails in this case\./);
      assert.match(result.stdout, /Nothing was measured\./);
    });
  }
}

test('the fast tests\' report fails on a report with no lines, in CI and elsewhere, because its floors cannot be checked', () => {
  const floors = (directory) => {
    const file = join(directory, 'floors.json');
    writeFileSync(file, JSON.stringify({ floors: { P: { line: 50 } } }));
    return file;
  };
  for (const ci of [undefined, '1']) {
    const result = run(noLines, [floors], ci);
    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stderr, /Nothing was measured, so the coverage floors cannot be checked\./);
  }
});

test('in CI, the integration report on measured lines passes and prints its table', () => {
  const result = run(report('P', [[1, 1]]), ['--suite', 'integration'], '1');
  assert.equal(result.status, 0, result.stderr);
  assert.match(result.stdout, /\| \*\*P\*\* \| 100\.0% \(1\/1\)/);
  assert.doesNotMatch(result.stdout, /Nothing was measured/);
  assert.equal(result.stderr, '');
});
