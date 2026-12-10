// A transitive pin stays only while it is needed (ES-015, ES-016): the committed lock files hold none that the packages
// bringing it in have caught up with.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { lowestAllowed } from '../nuget-version.mjs';
import { removablePins } from '../transitive-pins.mjs';

const lock = (path, packages) => ({ path, json: { version: 2, dependencies: { 'net10.0': packages } } });
const pin = (version) => ({ type: 'CentralTransitive', requested: `[${version}, )`, resolved: version });
const parent = (version, dependencies, type = 'Transitive') => ({ type, resolved: version, dependencies });

test('dependency ranges give their lowest version', () => {
  assert.equal(lowestAllowed('1.21.0').text, '1.21.0');
  assert.equal(lowestAllowed('[10.0.12, )').text, '10.0.12');
  assert.equal(lowestAllowed('[17.0.0, 18.0.0)').text, '17.0.0');
  assert.equal(lowestAllowed('(1.0.0, )').text, '1.0.0');
  assert.throws(() => lowestAllowed(''), /Not a dependency range/);
});

test('a pin above what every parent requests is needed', () => {
  const files = [lock('a', { 'Microsoft.Bcl.Cryptography': pin('10.0.16'), 'Microsoft.IdentityModel.Tokens': parent('8.0.0', { 'Microsoft.Bcl.Cryptography': '10.0.2' }) })];
  assert.deepEqual(removablePins(files), []);
});

test('a pin a parent already requests is removable, with what requests it', () => {
  const files = [lock('a', {
    'OpenTelemetry.Api': pin('1.21.0'),
    'OpenTelemetry.Api.ProviderBuilderExtensions': parent('1.21.0', { 'OpenTelemetry.Api': '1.21.0' }),
    Pulumi: parent('3.118.0', { 'OpenTelemetry.Api': '1.9.0' }),
  })];
  assert.deepEqual(removablePins(files), [{ name: 'OpenTelemetry.Api', version: '1.21.0', files: ['a'], requestedBy: ['OpenTelemetry.Api.ProviderBuilderExtensions 1.21.0', 'Pulumi 1.9.0'] }]);
});

test('a parent requesting a later version also makes the pin removable', () => {
  const files = [lock('a', { 'System.Security.Cryptography.Pkcs': pin('10.0.13'), 'Microsoft.Data.SqlClient': parent('7.0.0', { 'System.Security.Cryptography.Pkcs': '[10.0.15, )' }) })];
  assert.equal(removablePins(files).length, 1);
});

test('a pin still needed in any one lock file stays', () => {
  const files = [
    lock('a', { P: pin('2.0.0'), Q: parent('1.0.0', { P: '2.0.0' }) }),
    lock('b', { P: pin('2.0.0'), R: parent('1.0.0', { P: '1.0.0' }) }),
  ];
  assert.deepEqual(removablePins(files), []);
});

test('a package some project references directly is not a pin', () => {
  const files = [
    lock('lib', { 'Umbraco.Cms.Core': { type: 'Direct', requested: '[17.8.2, )', resolved: '17.8.2' } }),
    lock('site', { 'Umbraco.Cms.Core': pin('17.8.2'), 'Umbraco.Cms.Infrastructure': parent('17.8.2', { 'Umbraco.Cms.Core': '[17.8.2, 18.0.0)' }) }),
  ];
  assert.deepEqual(removablePins(files), []);
});

test('project references do not count as parents, and a pin with no package parent is kept', () => {
  const files = [lock('a', { P: pin('2.0.0'), 'umbracosample.lib': { type: 'Project', dependencies: { P: '[2.0.0, )' } } })];
  assert.deepEqual(removablePins(files), []);
});

test('a pin kept on purpose, with its ledger entry, is not reported', () => {
  const files = [lock('a', { P: pin('2.0.0'), Q: parent('1.0.0', { P: '2.0.0' }) })];
  assert.equal(removablePins(files).length, 1);
  assert.deepEqual(removablePins(files, { p: 'DEV-999' }), []);
});

// Pins that restore still needs although a parent requests their version (nearest-wins, NU1605), by package name, each
// with the ledger entry that says why. There are none.
const kept = {};

test('no committed transitive pin is already requested by the packages that bring it in', () => {
  const paths = execFileSync('git', ['ls-files', '--', '*packages.lock.json'], { encoding: 'utf8' }).split('\n').filter(Boolean);
  assert.ok(paths.length > 0);
  const removable = removablePins(paths.map((path) => ({ path, json: JSON.parse(readFileSync(path, 'utf8')) })), kept);
  assert.deepEqual(
    removable.map((entry) => `${entry.name} ${entry.version} is requested by ${entry.requestedBy.join(', ')} in ${entry.files.join(', ')}: remove its PackageVersion and restore; if the resolved version changes or restore fails, put it back and list it in kept with a ledger entry`),
    [],
  );
});
