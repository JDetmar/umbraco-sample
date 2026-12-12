// Pure policy for the vendor advisory check (ES-016), kept apart from the network and file reads so it can be tested.
//
// Some vendors publish advisories only as GitHub repository advisories, which the global advisory database, NuGet
// audit and Dependabot may never see. Their version fields are free text, written by hand, not GitHub's range syntax:
// "<=17.7.1, <=18.2.1" means one bound per release line, "> 14.0.0" leaves the fix to the patched field, and some
// entries name no package. So a range is read per release line (major version), and the check fails closed: text it
// cannot read is a failure to assess by hand, never a pass.

import { compareVersions, parseVersion } from './nuget-version.mjs';

const versionToken = String.raw`\d+(?:\.\d+){0,3}(?:-[0-9A-Za-z.-]+)?`;
const releaseToken = String.raw`\d+(?:\.\d+){1,3}`;
// Separators vendors use between constraints that all hold: commas, "&&", "AND", or only spaces.
const separator = /^(?:\s*,\s*|\s*&&\s*|\s+and\s+|\s+)$/i;

// A prerelease label that starts with a number ("14.0.0-14.2.0", "17.0.0-18") may be a range written without spaces,
// not a prerelease; reading it as one version would let every other version pass, so it is assessed by hand.
const readVersion = (text, context) => {
  const version = parseVersion(text);
  if (/^\d/.test(version.prerelease[0] ?? '')) throw new Error(`Cannot read ${context}: "${text}" may be a range`);
  return version;
};

// The release after every version a partial version names: "17.8" names every 17.8.x, so its end is 17.9.
const endOf = (version) => {
  const parts = version.parts.slice(0, version.given);
  parts[parts.length - 1] += 1;
  return parseVersion(parts.join('.'));
};

/**
 * Reads a vendor's vulnerable version range into lower bounds, upper bounds and exact versions. A version written with
 * fewer than three parts in an inclusive upper bound or an exact version is a wildcard: "<= 17.8" and "17.8" cover
 * every 17.8.x.
 * @param {string | null | undefined} text
 * @returns {{lowers: Bound[], uppers: Bound[], exacts: Array<{from: object, to: object}>}}
 * @typedef {{version: ReturnType<typeof parseVersion>, inclusive: boolean}} Bound
 */
export function parseRange(text) {
  const lowers = [];
  const uppers = [];
  const exacts = [];
  const context = `the range "${text}"`;
  // "14.0.0 - 14.2.0" and "14.0.0-14.2.0" are inclusive ranges.
  const source = String(text ?? '').replace(new RegExp(`(${releaseToken})\\s*-\\s*(${releaseToken})(?![0-9A-Za-z.-])`, 'g'), '>= $1, <= $2');
  const constraint = new RegExp(`(>=|<=|>|<|==|=)?\\s*(${versionToken})`, 'g');
  let position = 0;
  for (const match of source.matchAll(constraint)) {
    const between = source.slice(position, match.index);
    if (between.length > 0 && !(position === 0 ? /^\s*$/.test(between) : separator.test(between))) {
      throw new Error(`Cannot read ${context} near "${between.trim()}"`);
    }
    position = match.index + match[0].length;
    const version = readVersion(match[2], context);
    const partial = version.given < 3 && version.prerelease.length === 0;
    const operator = match[1] ?? '=';
    if (operator.startsWith('>')) lowers.push({ version, inclusive: operator === '>=' });
    else if (operator === '<=' && partial) uppers.push({ version: endOf(version), inclusive: false });
    else if (operator.startsWith('<')) uppers.push({ version, inclusive: operator === '<=' });
    else exacts.push(partial ? { from: version, to: endOf(version) } : { from: version, to: undefined });
  }
  if (!/^\s*$/.test(source.slice(position))) {
    throw new Error(`Cannot read ${context} near "${source.slice(position).trim()}"`);
  }
  if (exacts.length > 0 && (lowers.length > 0 || uppers.length > 0)) {
    throw new Error(`Cannot read ${context}: it mixes exact versions with bounds`);
  }
  return { lowers, uppers, exacts };
}

const noFix = /^(?:none|n\/a|-|)$/i;

/**
 * Reads a vendor's patched versions: a list such as "17.7.2, 18.2.2", "13.14.0 AND 17.4.0", "14.3.2 and 15.1.2" or
 * "12.3.4+" (that version and later).
 * @param {string | null | undefined} text
 */
export function parsePatched(text) {
  const tokens = String(text ?? '').split(/\s*(?:,|;|&&|\s(?:and|AND)\s)\s*|\s+/).filter((token) => token.length > 0);
  if (tokens.length === 1 && noFix.test(tokens[0])) return [];
  return tokens.map((token) => {
    const trimmed = token.replace(/\+$/, '').replace(/^>=\s*/, '');
    try {
      return readVersion(trimmed, `the patched versions "${text}"`);
    } catch {
      throw new Error(`Cannot read the patched versions "${text}" near "${token}"`);
    }
  });
}

const below = (version, bound) => {
  const order = compareVersions(version, bound.version);
  return order < 0 || (order === 0 && bound.inclusive);
};
const above = (version, bound) => {
  const order = compareVersions(version, bound.version);
  return order > 0 || (order === 0 && bound.inclusive);
};
const major = (version) => version.parts[0];

/**
 * Decides whether a resolved version is affected by one vulnerable entry of an advisory, reading it per release line
 * (major version), because vendors write one bound or fix per line in a single field.
 *
 * Lower bounds: a lower bound constrains its own line and later ones, never an earlier line, so ">= 18.1.0" written
 * for line 18 does not clear 17.8.0. The version must be at or above one of the lower bounds that reach its line. If
 * none reaches it, it lies below them all and is clear, unless the vendor names its own line with a threshold.
 *
 * Thresholds: every upper bound, and every patched version as an exclusive bound, is a threshold for its major. Where
 * the version's own major has a threshold, it is affected while it is below the highest one, so a range and a fix that
 * disagree count against the version. Where it has none, it is affected while it is below the highest threshold
 * overall (an older line the vendor names no fix for), and not affected above them all (a later line, released after
 * the fix). An entry with no threshold at all affects every version its lower bounds reach.
 * @param {string} version
 * @param {string | null | undefined} range
 * @param {string | null | undefined} patched
 */
export function isAffected(version, range, patched) {
  const resolved = parseVersion(version);
  const { lowers, uppers, exacts } = parseRange(range);
  const fixes = parsePatched(patched);

  if (exacts.length > 0) {
    return exacts.some(({ from, to }) => (to ? !below(resolved, { version: from, inclusive: false }) && below(resolved, { version: to, inclusive: false }) : compareVersions(resolved, from) === 0));
  }

  const thresholds = [...uppers, ...fixes.map((fix) => ({ version: fix, inclusive: false }))];
  const sameLine = thresholds.filter((bound) => major(bound.version) === major(resolved));

  if (lowers.length > 0) {
    const reaching = lowers.filter((bound) => major(bound.version) <= major(resolved));
    if (reaching.length > 0 ? !reaching.some((bound) => above(resolved, bound)) : sameLine.length === 0) return false;
  }

  if (thresholds.length === 0) return true;
  return (sameLine.length > 0 ? sameLine : thresholds).some((bound) => below(resolved, bound));
}

/** NuGet IDs are case-insensitive; vendors also spell them with or without dots and hyphens ("Umbraco-CMS"). */
export const normalisePackage = (name) => String(name ?? '').toLowerCase().replace(/[^a-z0-9]/g, '');

/**
 * Collects the packages every committed lock file resolves, direct and transitive.
 * @param {Array<{path: string, json: any}>} lockFiles
 * @returns {Map<string, {name: string, versions: Map<string, string[]>}>} by normalised name
 */
export function resolvedPackages(lockFiles) {
  const packages = new Map();
  for (const { path, json } of lockFiles) {
    if (!json || typeof json.dependencies !== 'object') throw new Error(`${path} is not a NuGet lock file`);
    for (const framework of Object.values(json.dependencies)) {
      for (const [name, entry] of Object.entries(framework)) {
        if (!entry.resolved) continue; // project references
        const key = normalisePackage(name);
        const known = packages.get(key) ?? { name, versions: new Map() };
        packages.set(key, known);
        const files = known.versions.get(entry.resolved) ?? [];
        if (!files.includes(path)) files.push(path);
        known.versions.set(entry.resolved, files);
      }
    }
  }
  return packages;
}

// Ecosystems that are certainly not NuGet. Any other value ("other", empty, or one GitHub adds later) is read as this
// source's NuGet package, so an entry is never skipped because a vendor filled the field oddly.
const otherEcosystems = new Set(['npm', 'pip', 'maven', 'composer', 'go', 'rust', 'rubygems', 'erlang', 'actions', 'pub', 'swift']);

/**
 * Checks one vendor's repository advisories against the resolved packages. It fails closed: a range it cannot read, a
 * published advisory that names no affected package, and a package name that matches nothing pinned here and is not
 * listed in `notPinned` (a package of the vendor's that this repository does not use) each fail, so a typo or a new
 * package name is looked at once rather than passing silently.
 * @param {{repository: string, defaultPackage: string, aliases?: Record<string, string>, notPinned?: string[]}} source
 * @param {any[]} advisories The repository advisories API response.
 * @param {ReturnType<typeof resolvedPackages>} packages
 * @param {Record<string, {ledger: string, expires: string}>} assessed Assessed advisories by GHSA ID.
 * @param {string} today ISO date (yyyy-mm-dd).
 */
export function evaluateAdvisories(source, advisories, packages, assessed, today) {
  if (!Array.isArray(advisories)) {
    return { failures: [`${source.repository}: the advisories response is not a list`], allowed: [], unmatched: [], checked: 0 };
  }
  const aliases = new Map(Object.entries(source.aliases ?? {}).map(([from, to]) => [normalisePackage(from), normalisePackage(to)]));
  const notPinned = new Set((source.notPinned ?? []).map(normalisePackage));
  const failures = [];
  const allowed = [];
  const unmatched = new Set();
  let checked = 0;

  // Every failure can be cleared only by an assessment in the ledger, which lapses on its expiry date.
  const fail = (id, line) => {
    const exception = assessed[id];
    if (!exception) failures.push(line);
    else if (exception.expires < today) failures.push(`${line}; its assessment (${exception.ledger}) expired on ${exception.expires}`);
    else allowed.push(`${line}; assessed in ${exception.ledger} until ${exception.expires}`);
  };

  for (const advisory of advisories) {
    if (advisory.withdrawn_at || (advisory.state && advisory.state !== 'published')) continue;
    checked++;
    const id = advisory.ghsa_id;
    const where = advisory.html_url ?? source.repository;
    if (!Array.isArray(advisory.vulnerabilities) || advisory.vulnerabilities.length === 0) {
      fail(id, `${id} (${source.repository}) names no affected package; assess it by hand, ${where}`);
      continue;
    }
    for (const entry of advisory.vulnerabilities) {
      if (otherEcosystems.has(String(entry.package?.ecosystem ?? '').toLowerCase())) continue;
      const named = normalisePackage(entry.package?.name) || normalisePackage(source.defaultPackage);
      const key = aliases.get(named) ?? named;
      const pinned = packages.get(key);
      if (!pinned) {
        if (notPinned.has(key)) {
          unmatched.add(entry.package?.name);
        } else {
          fail(id, `${id} (${source.repository}) names "${entry.package?.name ?? ''}", which matches no pinned package and is not in notPinned; check the name, then add an alias or list it as not pinned, ${where}`);
        }
        continue;
      }
      for (const [version, files] of pinned.versions) {
        let affected;
        try {
          affected = isAffected(version, entry.vulnerable_version_range, entry.patched_versions);
        } catch (error) {
          fail(id, `${id} (${source.repository}): ${error.message}; assess ${pinned.name} ${version} by hand, ${where}`);
          continue;
        }
        if (affected) {
          fail(id, `${id} (${advisory.severity ?? 'unknown'}) affects ${pinned.name} ${version}: vulnerable "${entry.vulnerable_version_range ?? ''}", patched "${entry.patched_versions ?? ''}", in ${files.length} lock file(s), ${where}`);
        }
      }
    }
  }
  return { failures, allowed, unmatched: [...unmatched].sort(), checked };
}
