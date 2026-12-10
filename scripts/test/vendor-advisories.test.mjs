// The vendor advisory check reads hand-written version fields the way the vendor meant them, and fails closed (ES-016).
// The ranges below are copied from published umbraco/Umbraco-CMS repository advisories.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { compareVersions, parseVersion } from '../nuget-version.mjs';
import {
  evaluateAdvisories,
  isAffected,
  normalisePackage,
  parsePatched,
  parseRange,
  resolvedPackages,
} from '../vendor-advisories-policy.mjs';

const order = (a, b) => Math.sign(compareVersions(parseVersion(a), parseVersion(b)));

test('versions compare numerically, part by part, with missing parts as zero', () => {
  assert.equal(order('17.8.10', '17.8.9'), 1);
  assert.equal(order('17.8', '17.8.0.0'), 0);
  assert.equal(order('9.1.0', '13.16.5'), -1);
  assert.equal(order('17.8.2.1', '17.8.2'), 1);
});

test('a prerelease sorts before its release, numbers before labels', () => {
  assert.equal(order('17.9.0-rc.1', '17.9.0'), -1);
  assert.equal(order('17.9.0-rc.2', '17.9.0-rc.10'), -1);
  assert.equal(order('17.9.0-1', '17.9.0-rc'), -1);
  assert.equal(order('17.9.0-rc', '17.9.0-rc.1'), -1);
  assert.equal(order('17.9.0-RC.1', '17.9.0-rc.1'), 0);
  assert.equal(order('17.8.2+build.5', '17.8.2'), 0);
});

test('text that is not a version is rejected', () => {
  assert.throws(() => parseVersion('latest'), /Not a version/);
  assert.throws(() => parseVersion('17.x'), /Not a version/);
});

test('each range syntax vendors write is read', () => {
  const read = (text) => {
    const { lowers, uppers, exacts } = parseRange(text);
    const show = (bound, below) => `${below ? '<' : '>'}${bound.inclusive ? '=' : ''}${bound.version.text}`;
    return [...lowers.map((bound) => show(bound, false)), ...uppers.map((bound) => show(bound, true)), ...exacts.map((version) => `=${version.text}`)];
  };
  assert.deepEqual(read('>= 14.0.0, <= 17.8.2'), ['>=14.0.0', '<=17.8.2']);
  assert.deepEqual(read('<=17.7.1, <=18.2.1'), ['<=17.7.1', '<=18.2.1']);
  assert.deepEqual(read('<=14.3.3,<=15.3.0'), ['<=14.3.3', '<=15.3.0']);
  assert.deepEqual(read('>= 15.2.0 && <= 17.6.1'), ['>=15.2.0', '<=17.6.1']);
  assert.deepEqual(read('>=14.0.0 <=17.3.5'), ['>=14.0.0', '<=17.3.5']);
  assert.deepEqual(read('< 17.4.0 AND < 13.14.0'), ['<17.4.0', '<13.14.0']);
  assert.deepEqual(read('>= 10.0.0  AND  <= 13.12.0'), ['>=10.0.0', '<=13.12.0']);
  assert.deepEqual(read('14.0.0 - 14.2.0'), ['>=14.0.0', '<=14.2.0']);
  assert.deepEqual(read('> 14.0.0'), ['>14.0.0']);
  assert.deepEqual(read('>= 13.0.0 '), ['>=13.0.0']);
  assert.deepEqual(read('= 17.8.2'), ['=17.8.2']);
  assert.deepEqual(read('17.8.2'), ['=17.8.2']);
  assert.deepEqual(read(''), []);
  assert.deepEqual(read(null), []);
});

test('a range it cannot read is an error, never a pass', () => {
  assert.throws(() => parseRange('all versions'), /Cannot read the range/);
  assert.throws(() => parseRange('< 17.4.0 OR < 13.14.0'), /Cannot read the range/);
  assert.throws(() => parseRange('<17.4.0 || >=18.0.0'), /Cannot read the range/);
  assert.throws(() => parseRange('>= 14.0.0, <= 17.x'), /Cannot read the range/);
  assert.throws(() => parseRange('17.8.2, < 18.0.0'), /mixes exact versions/);
});

test('each patched list vendors write is read', () => {
  const read = (text) => parsePatched(text).map((version) => version.text);
  assert.deepEqual(read('17.8.3'), ['17.8.3']);
  assert.deepEqual(read('17.7.2, 18.2.2'), ['17.7.2', '18.2.2']);
  assert.deepEqual(read('14.3.1,15.0.0'), ['14.3.1', '15.0.0']);
  assert.deepEqual(read('13.14.0 AND 17.4.0'), ['13.14.0', '17.4.0']);
  assert.deepEqual(read('10.8.8, 13.5.3, 14.3.2 and 15.1.2'), ['10.8.8', '13.5.3', '14.3.2', '15.1.2']);
  assert.deepEqual(read('8.18.10, 10.8.1, 12.3.4+'), ['8.18.10', '10.8.1', '12.3.4']);
  assert.deepEqual(read(''), []);
  assert.deepEqual(read(null), []);
  assert.deepEqual(read('None'), []);
  assert.throws(() => parsePatched('next release'), /Cannot read the patched versions/);
});

// [vulnerable, patched, version, affected]
const cases = [
  // The three advisories of 2026-12-08: 17.8.2 is affected, 17.8.3 is not.
  ['>= 14.0.0, <= 17.8.2', '17.8.3', '17.8.2', true],
  ['>= 14.0.0, <= 17.8.2', '17.8.3', '17.8.3', false],
  ['>= 14.0.0, <= 17.8.2', '17.8.3', '17.9.0-rc.1', false],
  ['>= 14.0.0, <= 17.8.2', '17.8.3', '13.99.0', false],
  // A line between its bounds with no fix of its own is affected.
  ['>= 14.0.0, <= 17.8.2', '17.8.3', '16.1.0', true],
  // One bound per release line: each line is held to its own.
  ['<=17.7.1, <=18.2.1', '17.7.2, 18.2.2', '17.7.1', true],
  ['<=17.7.1, <=18.2.1', '17.7.2, 18.2.2', '17.8.2', false],
  ['<=17.7.1, <=18.2.1', '17.7.2, 18.2.2', '18.2.1', true],
  ['<=17.7.1, <=18.2.1', '17.7.2, 18.2.2', '18.2.2', false],
  ['<= 13.16.2, <=17.7.1, <=18.2.1', '13.16.3, 17.7.2, 18.2.2', '17.7.0', true],
  ['< 17.4.0 AND < 13.14.0', '13.14.0 AND 17.4.0', '17.3.9', true],
  ['< 17.4.0 AND < 13.14.0', '13.14.0 AND 17.4.0', '17.4.0', false],
  ['< 17.4.0 AND < 13.14.0', '13.14.0 AND 17.4.0', '13.14.0', false],
  ['>= 17.4.0, <= 17.8.1, <= 18.3.1', '17.8.2, 18.3.2', '17.8.1', true],
  ['>= 17.4.0, <= 17.8.1, <= 18.3.1', '17.8.2, 18.3.2', '17.8.2', false],
  ['>= 17.4.0, <= 17.8.1, <= 18.3.1', '17.8.2, 18.3.2', '17.3.0', false],
  // Inclusive and exclusive bounds.
  ['>= 14.0.0, < 17.2.0', '', '17.2.0', false],
  ['>= 14.0.0, < 17.2.0', '', '17.1.9', true],
  ['> 14.0.0', '14.1.2', '14.0.0', false],
  ['>= 14.0.0', '14.3.2, 15.1.2', '14.0.0', true],
  // Open-ended ranges: the patched versions end each line; a later line carries the fix.
  ['> 14.0.0', '14.1.2', '14.1.1', true],
  ['> 14.0.0', '14.1.2', '14.1.2', false],
  ['> 14.0.0', '14.1.2', '17.8.2', false],
  ['>= 12.0.0', '13.15.1, 17.5.3, 18.0.2', '17.5.2', true],
  ['>= 12.0.0', '13.15.1, 17.5.3, 18.0.2', '17.8.2', false],
  ['>= 12.0.0', '13.15.1, 17.5.3, 18.0.2', '15.0.0', true],
  ['> 8.0.0', '8.18.10, 10.8.1, 12.3.4+', '12.3.4', false],
  ['> 8.0.0', '8.18.10, 10.8.1, 12.3.4+', '11.0.0', true],
  // A range and a fix that disagree count against the version.
  ['>= 15.3.1, < 17.2.1', '16.5.1, 17.2.2', '17.2.1', true],
  // With no upper bound and no fix, every version from the lower bound is affected.
  ['>= 14.0.0', '', '17.8.2', true],
  ['>= 14.0.0', '', '13.0.0', false],
  [null, null, '17.8.2', true],
  // Hyphen ranges and exact versions.
  ['14.0.0 - 14.2.0', '', '14.2.0', true],
  ['14.0.0 - 14.2.0', '', '14.2.1', false],
  ['14.0.0 - 14.2.0', '14.3.0', '14.2.1', true],
  ['14.0.0 - 14.2.0', '14.3.0', '14.3.0', false],
  ['17.8.2', '', '17.8.2', true],
  ['17.8.2', '', '17.8.1', false],
];

for (const [range, patched, version, affected] of cases) {
  test(`${version} against "${range}" patched "${patched}" is ${affected ? '' : 'not '}affected`, () => {
    assert.equal(isAffected(version, range, patched), affected);
  });
}

test('package names match however the vendor spells them', () => {
  assert.equal(normalisePackage('Umbraco.CMS'), normalisePackage('Umbraco.Cms'));
  assert.equal(normalisePackage('Umbraco-CMS'), normalisePackage('Umbraco.Cms'));
  assert.notEqual(normalisePackage('Umbraco.Cms.Core'), normalisePackage('Umbraco.Cms'));
});

const lock = (packages) => ({ version: 2, dependencies: { 'net10.0': packages } });
const locks = [
  { path: 'src/Site/packages.lock.json', json: lock({ 'Umbraco.Cms': { type: 'Direct', resolved: '17.8.2' }, 'Umbraco.Cms.Api.Delivery': { type: 'Transitive', resolved: '17.8.2' }, 'UmbracoSample.Domain': { type: 'Project' } }) },
  { path: 'src/Other/packages.lock.json', json: lock({ 'umbraco.cms': { type: 'Direct', resolved: '17.8.2' } }) },
  { path: 'src/Old/packages.lock.json', json: lock({ 'Umbraco.Cms': { type: 'Direct', resolved: '17.7.0' } }) },
];

test('lock files give every resolved version and the files that resolve it, without project references', () => {
  const packages = resolvedPackages(locks);
  const cms = packages.get(normalisePackage('Umbraco.Cms'));
  assert.deepEqual([...cms.versions.keys()], ['17.8.2', '17.7.0']);
  assert.deepEqual(cms.versions.get('17.8.2'), ['src/Site/packages.lock.json', 'src/Other/packages.lock.json']);
  assert.equal(packages.has(normalisePackage('UmbracoSample.Domain')), false);
  assert.throws(() => resolvedPackages([{ path: 'x', json: {} }]), /not a NuGet lock file/);
});

const source = { repository: 'vendor/cms', defaultPackage: 'Umbraco.Cms', aliases: { Umbraco: 'Umbraco.Cms' } };
const advisory = (id, vulnerabilities, extra = {}) => ({ ghsa_id: id, severity: 'high', state: 'published', html_url: `https://example.test/${id}`, vulnerabilities, ...extra });
const entry = (name, range, patched, ecosystem = 'nuget') => ({ package: { ecosystem, name }, vulnerable_version_range: range, patched_versions: patched });
const evaluate = (advisories, assessed = {}) => evaluateAdvisories(source, advisories, resolvedPackages(locks), assessed, '2026-12-10');

test('an advisory affecting a pinned version fails, once per version, naming the advisory', () => {
  const result = evaluate([advisory('GHSA-aaaa', [entry('Umbraco.CMS', '>= 14.0.0, <= 17.8.2', '17.8.3')])]);
  assert.equal(result.failures.length, 2);
  assert.match(result.failures[0], /^GHSA-aaaa \(high\) affects Umbraco\.Cms 17\.8\.2: .* in 2 lock file\(s\)/);
  assert.match(result.failures[1], /Umbraco\.Cms 17\.7\.0/);
  assert.equal(result.checked, 1);
});

test('transitive packages are checked too', () => {
  const result = evaluate([advisory('GHSA-bbbb', [entry('Umbraco.Cms.Api.Delivery', '<= 17.8.2', '17.8.3')])]);
  assert.equal(result.failures.length, 1);
});

test('an entry with no package, or an aliased name, means the source package', () => {
  assert.equal(evaluate([advisory('GHSA-cccc', [entry('', '<= 17.8.2', '17.8.3', '')])]).failures.length, 2);
  assert.equal(evaluate([advisory('GHSA-dddd', [{ vulnerable_version_range: '<= 17.8.2', patched_versions: '17.8.3' }])]).failures.length, 2);
  assert.equal(evaluate([advisory('GHSA-eeee', [entry('Umbraco', '<= 17.8.2', '17.8.3')])]).failures.length, 2);
});

test('other ecosystems, withdrawn advisories and unpinned packages do not fail; unpinned names are listed', () => {
  const result = evaluate([
    advisory('GHSA-ffff', [entry('@umbraco-cms/backoffice', '>= 14.0.0', '', 'npm')]),
    advisory('GHSA-gggg', [entry('Umbraco.Cms', '>= 14.0.0', '')], { withdrawn_at: '2026-12-01T00:00:00Z' }),
    advisory('GHSA-hhhh', [entry('Umbraco.Forms', '>= 14.0.0', '')]),
  ]);
  assert.deepEqual(result.failures, []);
  assert.deepEqual(result.unmatched, ['Umbraco.Forms']);
  assert.equal(result.checked, 2);
});

test('an unreadable range fails for a pinned package only', () => {
  const pinned = evaluate([advisory('GHSA-iiii', [entry('Umbraco.Cms', 'all versions', '')])]);
  assert.equal(pinned.failures.length, 2);
  assert.match(pinned.failures[0], /Cannot read the range "all versions".*assess Umbraco\.Cms/);
  assert.deepEqual(evaluate([advisory('GHSA-jjjj', [entry('Umbraco.Forms', 'all versions', '')])]).failures, []);
});

test('an assessed advisory is allowed until its assessment expires', () => {
  const advisories = [advisory('GHSA-kkkk', [entry('Umbraco.Cms', '<= 17.8.2', '17.8.3')])];
  const current = evaluate(advisories, { 'GHSA-kkkk': { ledger: 'DEV-999', expires: '2026-12-10' } });
  assert.deepEqual(current.failures, []);
  assert.match(current.allowed[0], /assessed in DEV-999 until 2026-12-10/);
  const expired = evaluate(advisories, { 'GHSA-kkkk': { ledger: 'DEV-999', expires: '2026-12-09' } });
  assert.match(expired.failures[0], /assessment \(DEV-999\) expired on 2026-12-09/);
});

test('a response that is not a list fails', () => {
  const result = evaluateAdvisories(source, { message: 'Not Found' }, resolvedPackages(locks), {}, '2026-12-10');
  assert.match(result.failures[0], /not a list/);
});
