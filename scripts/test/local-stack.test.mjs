// The e2e, Lighthouse and smoke targets test the stack this checkout runs and no other (scripts/local-stack.mjs).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { mkdtempSync, rmSync, symlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { appHostPath, describeCommand, stackTarget, waitForStack } from '../local-stack.mjs';

// The shape `aspire describe --format Json` prints (Aspire CLI 17.0.1), cut down to what is read. The ports are an
// isolated run's random ones.
const resource = (displayName, urls, state = 'Running') => ({ name: `${displayName}-abcdefgh`, displayName, state, urls });
const described = (...resources) => JSON.stringify({ resources });
// The back-office link comes first here, so the target must be the endpoint's origin, not whichever localhost URL is first.
const web = resource('web', [
  { name: 'http', displayName: 'Back office (admin@example.com)', url: 'http://localhost:50943/umbraco' },
  { name: 'http', url: 'http://localhost:50943' },
  { name: 'http', displayName: 'plain theme', url: 'http://plain.localhost:50943' },
]);
const multiSite = resource('multisite', [
  { name: 'http', displayName: 'site-a', url: 'http://site-a.localhost:50940' },
  { name: 'http', url: 'http://localhost:50940' },
]);
const appHost = '/checkout/src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj';

test('it asks the Aspire CLI about the AppHost in this checkout only', () => {
  const [file, args] = describeCommand('/checkout');
  assert.equal(file, 'dotnet');
  assert.deepEqual(args.slice(0, 4), ['aspire', 'describe', '--apphost', appHost]);
  assert.equal(appHostPath('/checkout'), appHost);
  assert.ok(args.includes('--non-interactive'), 'A prompt to choose among running AppHosts would let it pick another checkout.');
});

test('the target is each site endpoint on localhost, not a site hostname', () => {
  assert.deepEqual(stackTarget(described(web, multiSite, resource('sql', [{ name: 'tcp', url: 'tcp://localhost:50941' }])), appHost), {
    flagshipUrl: 'http://localhost:50943',
    multiSitePort: '50940',
  });
});

test('with no stack running from this checkout it fails and names the checkout, with no default to fall back to', () => {
  assert.throws(() => stackTarget('', appHost), (error) => error.message.includes(appHost) && error.message.includes('make run ISOLATED=1'));
  assert.throws(() => stackTarget('  \n', appHost), /No stack is running from this checkout/);
});

test('a site that has no URL yet is reported with its state', () => {
  assert.throws(() => stackTarget(described(resource('web', [], 'Starting'), multiSite), appHost), /'web' has no http URL on localhost yet \(state: Starting\)/);
});

test('a stack without one of the sites is refused', () => {
  assert.throws(() => stackTarget(described(web), appHost), /no 'multisite' resource/);
});

test('output that is not the expected JSON is refused with what was printed', () => {
  assert.throws(() => stackTarget('Welcome to Aspire!', appHost), /is not JSON .*it began: Welcome to Aspire!/);
  assert.throws(() => stackTarget(`{"resources": [${'x'.repeat(500)}`, appHost), (error) => error.message.length < 400);
  assert.throws(() => stackTarget('{}', appHost), /lists no resources/);
});

// The wait, with a clock that only the wait itself moves. Each answer is what the CLI prints at one look, and the last
// one is repeated.
const waitWith = async (...answers) => {
  const seen = { looks: 0, elapsed: 0, lines: [] };
  const describe = () => answers[Math.min(seen.looks++, answers.length - 1)];
  const clock = { now: () => seen.elapsed, sleep: async (ms) => { seen.elapsed += ms; }, log: (line) => seen.lines.push(line) };
  try {
    seen.target = await waitForStack(describe, appHost, clock);
  } catch (error) {
    seen.error = error.message;
  }
  return seen;
};
const target = { flagshipUrl: 'http://localhost:50943', multiSitePort: '50940' };

test('a running stack is found at the first look, with nothing said', async () => {
  assert.deepEqual(await waitWith(described(web, multiSite)), { looks: 1, elapsed: 0, lines: [], target });
});

test('a stack that is starting is asked again every five seconds until both sites have a URL, and says so once', async () => {
  const seen = await waitWith(
    described(resource('web', [], 'Waiting')),
    described(resource('web', [], 'Starting'), resource('multisite', [], 'Waiting')),
    described(web),
    described(web, resource('multisite', [], 'SomeStateAddedLater')),
    described(web, resource('multisite', [], null)),
    described(web, multiSite),
  );
  assert.deepEqual(seen.target, target);
  assert.equal(seen.looks, 6);
  assert.equal(seen.elapsed, 25_000);
  assert.deepEqual(seen.lines, ["Waiting up to 300 seconds for this checkout's stack to start: 'web' is Waiting."]);
});

test('with no stack running from this checkout it fails at the first look, and at once when the stack stops during the wait', async () => {
  const none = await waitWith('');
  assert.match(none.error, /^No stack is running from this checkout/);
  assert.deepEqual([none.looks, none.lines], [1, []]);

  const stopped = await waitWith(described(resource('web', [], 'Starting')), '');
  assert.match(stopped.error, /^No stack is running from this checkout/);
  assert.equal(stopped.looks, 2);
});

for (const state of ['FailedToStart', 'Exited', 'Finished', 'RuntimeUnhealthy', 'Stopping']) {
  test(`a site that is ${state} fails at the first look and is named, even while the other is starting or it still lists a URL`, async () => {
    for (const answer of [
      described(resource('web', [], state), multiSite),
      described(resource('web', [], 'Waiting'), resource('multisite', [], state)),
      described(web, { ...multiSite, state }),
    ]) {
      const seen = await waitWith(answer);
      assert.match(seen.error, new RegExp(`^'(web|multisite)' is not running \\(state: ${state}\\)`));
      assert.deepEqual([seen.looks, seen.lines], [1, []]);
    }
  });
}

// Seen on a real stack: with SQL Server stopped, both sites stay Waiting for as long as the stack runs.
for (const name of ['sql', 'map-stub']) {
  test(`${name} having stopped ends the wait at once, because the sites that wait for it never start`, async () => {
    const seen = await waitWith(described(resource('web', [], 'Waiting'), resource('multisite', [], 'Waiting'), resource(name, [], 'Exited')));
    assert.equal(seen.error, `'${name}' is not running (state: Exited); the Aspire dashboard shows its log.`);
    assert.equal(seen.looks, 1);
  });
}

test('a finished build step does not end the wait, and a stopped dependency does not refuse sites that already run', async () => {
  const built = resource('__dotnet-project-build', [], 'Finished');
  assert.deepEqual((await waitWith(described(resource('web', [], 'Waiting'), built), described(web, multiSite, built))).target, target);
  assert.deepEqual((await waitWith(described(web, multiSite, resource('map-stub', [], 'Exited')))).target, target);
});

test('the wait ends after five minutes and names the last state seen', async () => {
  const seen = await waitWith(described(resource('web', [], 'Waiting')), described(resource('web', [], 'Starting')));
  assert.equal(seen.error, "The stack did not start within 300 seconds; at the last look 'web' is Starting.");
  assert.equal(seen.elapsed, 300_000);
  assert.equal(seen.lines.length, 1);
});

test('the wait is reported on standard error, because the callers read the target from standard output', async (context) => {
  const out = context.mock.method(console, 'log', () => {});
  const err = context.mock.method(console, 'error', () => {});
  const answers = [described(resource('web', [], 'Waiting')), described(web, multiSite)];
  await waitForStack(() => answers.shift(), appHost, { now: () => 0, sleep: async () => {} });
  assert.deepEqual([out.mock.callCount(), err.mock.callCount()], [0, 1]);
});

// Run for real, through a symlinked checkout path: it either prints a target or fails and says why, never prints
// nothing and succeeds. It asks the real Aspire CLI (make restore), so the answer depends on whether this checkout runs
// a stack; both answers are fine, and --no-wait keeps a stack that is just starting from holding the test.
test('run through a symlinked path, it prints a target or fails, and never succeeds silently', async () => {
  const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
  const folder = mkdtempSync(join(tmpdir(), 'local-stack-'));
  try {
    const link = join(folder, 'checkout');
    symlinkSync(root, link);
    const result = await new Promise((resolve) => {
      // ES-043: a bounded wait; the CLI answers in a few seconds.
      execFile(process.execPath, [join(link, 'scripts', 'local-stack.mjs'), '--no-wait'], { cwd: root, timeout: 90_000 }, (error, stdout, stderr) =>
        resolve({ code: error ? (error.code ?? 'killed') : 0, stdout, stderr }));
    });
    if (result.code === 0) {
      assert.match(result.stdout, /^http:\/\/localhost:\d+ \d+\n$/);
    } else {
      assert.equal(result.code, 1, `It stopped without exiting: ${result.stderr}`);
      assert.notEqual(result.stderr.trim(), '', 'A failure says why.');
    }
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
});
