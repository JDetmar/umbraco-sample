// Vendor advisory check (ES-016): fails when a NuGet package version resolved in a committed lock file is affected by
// a GitHub repository advisory that its vendor published. Some vendors publish only there, so NuGet audit, `make vuln`
// and Dependabot cannot see those advisories until (or unless) they reach the global advisory database. The policy,
// tested in scripts/test/vendor-advisories.test.mjs, is in vendor-advisories-policy.mjs.
//
// Run with `make vendor-advisories`. It reads published advisories, which needs no credentials; GITHUB_TOKEN, if set,
// only raises the rate limit. It fails closed: an API error or a range it cannot read fails the run.
import { execFileSync } from 'node:child_process';
import { appendFileSync, readFileSync } from 'node:fs';
import { evaluateAdvisories, resolvedPackages } from './vendor-advisories-policy.mjs';

// Vendors that publish GitHub repository advisories for packages we pin. Add one with any new vendor dependency whose
// vendor does (docs/dependencies.md). `defaultPackage` is assumed where an advisory names no package; `aliases` map
// package names a vendor writes by hand to the NuGet ID; `notPinned` lists the vendor's packages this repository does
// not use. Any other name fails the check, so a vendor's typo cannot pass silently.
const sources = [
  // Umbraco CMS. Its advisories are repository advisories; GitHub reviews some into the global database later.
  // Umbraco.Cms.Web.Backoffice is the back office of Umbraco 13 and earlier; 14 and later have no such package.
  { repository: 'umbraco/Umbraco-CMS', defaultPackage: 'Umbraco.Cms', aliases: { Umbraco: 'Umbraco.Cms' }, notPinned: ['Umbraco.Cms.Web.Backoffice'] },
  // uSync. Private vulnerability reporting is on and its SECURITY.md says fixes are announced as GitHub security
  // advisories; none were published on 2026-12-10.
  { repository: 'Jumoo/uSync', defaultPackage: 'uSync' },
  // Umbraco.StorageProviders. No advisory was published on 2026-12-10 and Umbraco announces CMS issues on Umbraco-CMS,
  // but this is the package's own repository, so a first advisory there is caught too.
  { repository: 'umbraco/Umbraco.StorageProviders', defaultPackage: 'Umbraco.StorageProviders' },
];

// Advisories assessed in the conformance ledger, by GHSA ID: { ledger: 'DEV-nnn', expires: 'yyyy-mm-dd' }.
// Each needs a ledger entry with its rationale, and lapses on its expiry date (ES-016). There are none today.
/** @type {Record<string, {ledger: string, expires: string}>} */
const assessed = {};

async function fetchAdvisories(repository) {
  const headers = { Accept: 'application/vnd.github+json', 'X-GitHub-Api-Version': '2022-11-28', 'User-Agent': 'vendor-advisories-check' };
  if (process.env.GITHUB_TOKEN) headers.Authorization = `Bearer ${process.env.GITHUB_TOKEN}`;
  const advisories = [];
  let url = `https://api.github.com/repos/${repository}/security-advisories?per_page=100`;
  while (url) {
    const response = await fetch(url, { headers, signal: AbortSignal.timeout(30_000) });
    if (!response.ok) throw new Error(`${repository}: GET ${url} answered ${response.status} ${response.statusText}`);
    const page = await response.json();
    if (!Array.isArray(page)) throw new Error(`${repository}: GET ${url} did not return a list`);
    advisories.push(...page);
    url = /<([^>]+)>;\s*rel="next"/.exec(response.headers.get('link') ?? '')?.[1];
  }
  return advisories;
}

const lockPaths = execFileSync('git', ['ls-files', '--', '*packages.lock.json'], { encoding: 'utf8' }).split('\n').filter(Boolean);
if (lockPaths.length === 0) throw new Error('No committed packages.lock.json found; run from the repository root.');
const packages = resolvedPackages(lockPaths.map((path) => ({ path, json: JSON.parse(readFileSync(path, 'utf8')) })));
const today = new Date().toISOString().slice(0, 10);

const report = [];
let failed = false;
for (const source of sources) {
  let result;
  try {
    result = evaluateAdvisories(source, await fetchAdvisories(source.repository), packages, assessed, today);
  } catch (error) {
    result = { failures: [error.message], allowed: [], unmatched: [], checked: 0 };
  }
  failed ||= result.failures.length > 0;
  console.log(`${source.repository}: ${result.checked} published advisories checked against ${lockPaths.length} lock files.`);
  for (const line of result.allowed) console.log(`  allowed ${line}`);
  for (const line of result.failures) console.error(`  FAIL ${line}`);
  if (result.unmatched.length > 0) console.log(`  not pinned here: ${result.unmatched.join(', ')}`);
  report.push({ source, result });
}

if (process.env.GITHUB_STEP_SUMMARY) {
  const lines = ['## Vendor repository advisories', ''];
  for (const { source, result } of report) {
    lines.push(`**${source.repository}**: ${result.checked} advisories checked, ${result.failures.length} failing, ${result.allowed.length} assessed.`, '');
    for (const line of result.failures) lines.push(`- ❌ ${line}`);
    for (const line of result.allowed) lines.push(`- ⚠️ ${line}`);
    if (result.failures.length + result.allowed.length > 0) lines.push('');
  }
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${lines.join('\n')}\n`);
}

if (failed) {
  console.error('A pinned package is affected by a vendor advisory, or an advisory could not be assessed (ES-016). Upgrade, or assess it in the ledger.');
  process.exit(1);
}
console.log('No pinned package is affected by a vendor repository advisory.');
