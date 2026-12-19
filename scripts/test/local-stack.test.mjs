// The e2e, Lighthouse and smoke targets test the stack this checkout runs and no other (scripts/local-stack.mjs).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { mkdtempSync, rmSync, symlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { appHostPath, describeCommand, stackTarget } from '../local-stack.mjs';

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

// Run for real, through a symlinked checkout path: it either prints a target or fails and says why, never prints
// nothing and succeeds. It asks the real Aspire CLI (make restore), so the answer depends on whether this checkout runs
// a stack; both answers are fine.
test('run through a symlinked path, it prints a target or fails, and never succeeds silently', async () => {
  const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
  const folder = mkdtempSync(join(tmpdir(), 'local-stack-'));
  try {
    const link = join(folder, 'checkout');
    symlinkSync(root, link);
    const result = await new Promise((resolve) => {
      // ES-043: a bounded wait; the CLI answers in a few seconds.
      execFile(process.execPath, [join(link, 'scripts', 'local-stack.mjs')], { cwd: root, timeout: 90_000 }, (error, stdout, stderr) =>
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
