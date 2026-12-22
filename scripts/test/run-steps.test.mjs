// The step runner behind make validate and make test (scripts/run-steps.sh), run on made-up steps. Each step appends its
// name to an order file, so the cases check the order the steps really ran in, not only the summary (ES-001). The
// validate cases use the Makefile's own VALIDATE_STEPS, so they test the real skip rules, not a copy of them.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile, spawn } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const runner = join(root, 'scripts', 'run-steps.sh');

const validateSteps = (() => {
  const line = readFileSync(join(root, 'Makefile'), 'utf8')
    .split('\n')
    .find((l) => l.startsWith('VALIDATE_STEPS :='));
  assert.ok(line, 'The Makefile has no "VALIDATE_STEPS :=" line: restore it, with the steps on one line.');
  return line.slice('VALIDATE_STEPS :='.length).trim().split(/\s+/);
})();
const validateNames = validateSteps.map((s) => s.split(':')[0]);

// A made-up step: it records its arguments (the step, after -n in a dry run), fails when named in FAIL, and for the step
// named in WAIT writes "ready", then waits for "go" and exits by itself after 10 s, so a failed test leaves nothing
// running for long (ES-043).
const stepScript = `#!/usr/bin/env bash
echo "$*" >> "$DIR/order"
set -- "\${@: -1}"
if [ "$1" = "\${WAIT:-}" ]; then
  : > "$DIR/ready"
  for _ in $(seq 1 100); do [ -e "$DIR/go" ] && break; sleep 0.1; done
fi
case " \${FAIL:-} " in *" $1 "*) exit 1 ;; esac
exit 0
`;

function workspace() {
  const dir = mkdtempSync(join(tmpdir(), 'run-steps-'));
  writeFileSync(join(dir, 'step.sh'), stepScript, { mode: 0o755 });
  return dir;
}

function order(dir) {
  const file = join(dir, 'order');
  return existsSync(file) ? readFileSync(file, 'utf8').split('\n').filter(Boolean) : [];
}

/** The status field of each "<name>: <step>: <status>" summary line, by step. */
function statuses(stdout, name) {
  const found = new Map();
  for (const line of stdout.split('\n')) {
    const match = line.match(new RegExp(`^${name}: ([^:]+): (.+)$`));
    if (match) found.set(match[1], match[2]);
  }
  return found;
}

function lastLine(stdout) {
  return stdout.trimEnd().split('\n').at(-1);
}

function run(args, env = {}) {
  const dir = workspace();
  return new Promise((resolve) => {
    execFile(runner, args.map((a) => (a === '<step>' ? join(dir, 'step.sh') : a)), {
      env: { ...process.env, DIR: dir, FAIL: '', WAIT: '', ...env },
      timeout: 15_000,
    }, (error, stdout, stderr) => {
      const result = { code: error ? error.code : 0, stdout, stderr, order: order(dir) };
      rmSync(dir, { recursive: true, force: true });
      resolve(result);
    });
  });
}

const validate = (env, options = []) => run([...options, 'validate', '<step>', ...validateSteps], env);

test('the validate steps the issue keeps, in order', () => {
  assert.deepEqual(validateNames, ['lockfiles-check', 'format-check', 'frontend', 'frontend-test', 'build', 'test', 'infra-test', 'secrets']);
});

test('with no failure every step runs, passes and the run exits 0', async () => {
  const result = await validate({});
  assert.equal(result.code, 0, result.stdout + result.stderr);
  assert.deepEqual(result.order, validateNames);
  const found = statuses(result.stdout, 'validate');
  for (const step of validateNames) assert.equal(found.get(step), 'passed', step);
  assert.equal(lastLine(result.stdout), 'validate: every step passed');
});

test('a format error and a failing test do not stop the later steps, and both are named', async () => {
  const result = await validate({ FAIL: 'format-check test' });
  assert.equal(result.code, 1);
  assert.deepEqual(result.order, validateNames);
  assert.ok(result.order.indexOf('infra-test') > result.order.indexOf('test'));
  assert.ok(result.order.indexOf('secrets') > result.order.indexOf('test'));
  const found = statuses(result.stdout, 'validate');
  assert.equal(found.get('format-check'), 'failed');
  assert.equal(found.get('test'), 'failed');
  assert.equal(found.get('infra-test'), 'passed');
  assert.equal(found.get('secrets'), 'passed');
  assert.equal(lastLine(result.stdout), 'validate: did not pass: format-check test');
});

test('a compile error fails build and leaves test not run, never started', async () => {
  const result = await validate({ FAIL: 'build' });
  assert.equal(result.code, 1);
  const found = statuses(result.stdout, 'validate');
  assert.equal(found.get('build'), 'failed');
  assert.equal(found.get('test'), 'not run (build failed)');
  assert.ok(!result.order.includes('test'), `test ran: ${result.order}`);
  assert.ok(result.order.includes('infra-test'));
  assert.ok(result.order.includes('secrets'));
  assert.equal(lastLine(result.stdout), 'validate: did not pass: build test');
});

test('a failed frontend leaves frontend-test and build not run, and test after them', async () => {
  const result = await validate({ FAIL: 'frontend' });
  assert.equal(result.code, 1);
  const found = statuses(result.stdout, 'validate');
  assert.equal(found.get('frontend'), 'failed');
  assert.equal(found.get('frontend-test'), 'not run (frontend failed)');
  assert.equal(found.get('build'), 'not run (frontend failed)');
  assert.equal(found.get('test'), 'not run (build not run)');
  for (const step of ['frontend-test', 'build', 'test']) assert.ok(!result.order.includes(step), `${step} ran`);
  assert.deepEqual(result.order, ['lockfiles-check', 'format-check', 'frontend', 'infra-test', 'secrets']);
});

test('make test: a failing project and failing Node tests are both named, and the coverage report still runs', async () => {
  const steps = ['p1', 'p2', 'test-scripts', 'coverage-report'];
  const result = await run(['test', '<step>', ...steps], { FAIL: 'p1 test-scripts' });
  assert.equal(result.code, 1);
  assert.deepEqual(result.order, steps);
  const found = statuses(result.stdout, 'test');
  assert.equal(found.get('p1'), 'failed');
  assert.equal(found.get('p2'), 'passed');
  assert.equal(found.get('test-scripts'), 'failed');
  assert.equal(found.get('coverage-report'), 'passed');
  assert.equal(lastLine(result.stdout), 'test: did not pass: p1 test-scripts');
});

test('make test: a coverage report below its floor alone fails the run', async () => {
  const steps = ['p1', 'p2', 'test-scripts', 'coverage-report'];
  const result = await run(['test', '<step>', ...steps], { FAIL: 'coverage-report' });
  assert.equal(result.code, 1);
  assert.equal(statuses(result.stdout, 'test').get('coverage-report'), 'failed');
  assert.equal(lastLine(result.stdout), 'test: did not pass: coverage-report');
});

test('a dry run passes -n to every step and reports each as listed, never as passed', async () => {
  const result = await validate({}, ['--dry-run']);
  assert.equal(result.code, 0, result.stdout + result.stderr);
  assert.deepEqual(result.order, validateNames.map((step) => `-n ${step}`));
  const found = statuses(result.stdout, 'validate');
  for (const step of validateNames) assert.equal(found.get(step), 'listed', step);
  assert.equal(lastLine(result.stdout), `validate: dry run, ${validateNames.length} steps listed, none run`);
});

// The real Makefile and runner, copied to a temporary folder with every tool the validate steps call replaced by a stub
// that records its name; runs make there with the given arguments and environment and returns the tools that ran.
async function makeWithStubTools(args, env = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'run-steps-make-'));
  try {
    copyFileSync(join(root, 'Makefile'), join(dir, 'Makefile'));
    mkdirSync(join(dir, 'scripts'));
    copyFileSync(runner, join(dir, 'scripts', 'run-steps.sh'));
    mkdirSync(join(dir, 'frontend'));
    mkdirSync(join(dir, 'include'));
    mkdirSync(join(dir, 'tests', 'Fake.Tests'), { recursive: true });
    writeFileSync(join(dir, 'tests', 'Fake.Tests', 'Fake.Tests.csproj'), '<Project />');
    const bin = join(dir, 'bin');
    mkdirSync(bin);
    for (const tool of ['dotnet', 'git', 'gitleaks', 'node', 'npm']) {
      writeFileSync(join(bin, tool), `#!/usr/bin/env bash\necho ${tool} >> "${join(dir, 'ran')}"\n`, { mode: 0o755 });
    }
    const allowlistCheck = join(dir, 'scripts', 'secrets-allowlist-check.sh');
    writeFileSync(allowlistCheck, `#!/usr/bin/env bash\necho secrets-allowlist-check >> "${join(dir, 'ran')}"\n`, { mode: 0o755 });

    // Removed, not emptied: Make 3.81 (macOS) keeps an empty MAKEFLAGS from the environment and drops its own flags.
    const { MAKEFLAGS, MFLAGS, MAKELEVEL, ...outside } = process.env;
    const result = await new Promise((resolve) => {
      execFile('make', args, {
        cwd: dir,
        env: { ...outside, PATH: `${bin}:${process.env.PATH}`, GITLEAKS: join(bin, 'gitleaks'), ...env },
        timeout: 50_000,
      }, (error, stdout, stderr) => resolve({ code: error ? error.code : 0, stdout, stderr }));
    });
    const ran = existsSync(join(dir, 'ran')) ? readFileSync(join(dir, 'ran'), 'utf8').split('\n').filter(Boolean) : [];
    return { ...result, ran };
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

const fakeTestSteps = ['test-project-Fake.Tests', 'test-scripts', 'coverage-report'];

function assertEveryStep(result, status) {
  assert.equal(result.code, 0, result.stdout + result.stderr);
  const validate = statuses(result.stdout, 'validate');
  for (const step of validateNames) assert.equal(validate.get(step), status, `validate: ${step}`);
  const fastTests = statuses(result.stdout, 'test');
  for (const step of fakeTestSteps) assert.equal(fastTests.get(step), status, `test: ${step}`);
}

// Under -n in any form, no tool runs and no step is reported as passed (ES-037, ES-052).
for (const args of [['-n', 'validate'], ['-kn', 'validate', 'GITLEAKS=/opt/scanner'], ['-I', 'include', '-n', 'validate']]) {
  test(`make ${args.join(' ')} runs no tool and reports every step as listed`, { timeout: 60_000 }, async () => {
    const result = await makeWithStubTools(args);
    assert.deepEqual(result.ran, [], `the dry run ran tools: ${result.ran.join(' ')}`);
    assertEveryStep(result, 'listed');
    assert.equal(lastLine(result.stdout), `validate: dry run, ${validateNames.length} steps listed, none run`);
  });
}

// An option with an operand, such as -I include, or a variable has an n in its text but is not -n: validate must run the
// checks and report them as passed, not as a dry run (ES-037, ES-052).
for (const [label, args, env] of [
  ['make -I include validate', ['-I', 'include', 'validate'], {}],
  ['MAKEFLAGS=-Iinclude make validate', ['validate'], { MAKEFLAGS: '-Iinclude' }],
  // Make 3.81 leaves a command-line variable as the first word of its flags; set by hand here, so any Make tests it.
  ['a variable first in the flags: make validate', ['validate', 'MAKEFLAGS=SCANNER=/opt/n'], {}],
]) {
  test(`${label} runs the checks and reports every step as passed`, { timeout: 60_000 }, async () => {
    const result = await makeWithStubTools(args, env);
    for (const tool of ['dotnet', 'git', 'gitleaks', 'npm']) assert.ok(result.ran.includes(tool), `${tool} did not run`);
    assertEveryStep(result, 'passed');
    assert.equal(lastLine(result.stdout), 'validate: every step passed');
  });
}

test('a usage error exits 2', async () => {
  assert.equal((await run(['validate', '<step>'])).code, 2);
  assert.equal((await run([])).code, 2);
});

test('Ctrl-C stops the run when the running step returns: exit 130, and no later step starts', { timeout: 20_000 }, async () => {
  const dir = workspace();
  try {
    const child = spawn(runner, ['validate', join(dir, 'step.sh'), 'slow', 'later'], {
      env: { ...process.env, DIR: dir, FAIL: '', WAIT: 'slow' },
      stdio: 'ignore',
    });
    const exited = new Promise((resolve) => child.on('exit', (code, signal) => resolve({ code, signal })));

    const deadline = Date.now() + 10_000;
    while (!existsSync(join(dir, 'ready'))) {
      assert.ok(Date.now() < deadline, 'the slow step never wrote ready');
      await new Promise((resolve) => setTimeout(resolve, 50));
    }
    process.kill(child.pid, 'SIGINT');
    writeFileSync(join(dir, 'go'), '');

    const { code, signal } = await exited;
    assert.equal(signal, null);
    assert.equal(code, 130);
    assert.deepEqual(order(dir), ['slow']);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
