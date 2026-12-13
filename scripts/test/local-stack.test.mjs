// The e2e, Lighthouse and smoke targets test the stack this checkout runs and no other (scripts/local-stack.mjs).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { appHostPath, describeCommand, stackTarget } from '../local-stack.mjs';

// The shape `aspire describe --format Json` prints (Aspire CLI 17.0.1), cut down to what is read. The ports are an
// isolated run's random ones.
const resource = (displayName, urls, state = 'Running') => ({ name: `${displayName}-abcdefgh`, displayName, state, urls });
const described = (...resources) => JSON.stringify({ resources });
const web = resource('web', [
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
  assert.throws(() => stackTarget('Welcome to Aspire!', appHost), /is not JSON[\s\S]*Welcome to Aspire!/);
  assert.throws(() => stackTarget('{}', appHost), /lists no resources/);
});
