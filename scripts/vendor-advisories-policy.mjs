// Pure policy for the vendor advisory check (ES-016), kept apart from the network and file reads so it can be tested.
//
// Some vendors publish advisories only as GitHub repository advisories, which the global advisory database, NuGet
// audit and Dependabot may never see. Their version fields are free text, written by hand, not GitHub's range syntax:
// "<=17.7.1, <=18.2.1" means one bound per release line, "> 14.0.0" leaves the fix to the patched field, and some
// entries name no package. So a range is read per release line (major version), and the check fails closed: text it
// cannot read is a failure to assess by hand, never a pass.

import { compareVersions, parseVersion } from './nuget-version.mjs';

const versionToken = String.raw`\d+(?:\.\d+){0,3}(?:-[0-9A-Za-z.-]+)?`;
// Separators vendors use between constraints that all hold: commas, "&&", "AND", or only spaces.
const separator = /^(?:\s*,\s*|\s*&&\s*|\s+and\s+|\s+)$/i;

/**
 * Reads a vendor's vulnerable version range into lower bounds, upper bounds and exact versions.
 * @param {string | null | undefined} text
 * @returns {{lowers: Bound[], uppers: Bound[], exacts: object[]}}
 * @typedef {{version: ReturnType<typeof parseVersion>, inclusive: boolean}} Bound
 */
export function parseRange(text) {
  const lowers = [];
  const uppers = [];
  const exacts = [];
  // "14.0.0 - 14.2.0" is an inclusive range.
  const source = String(text ?? '').replace(new RegExp(`(${versionToken})\\s+-\\s+(${versionToken})`, 'g'), '>= $1, <= $2');
  const constraint = new RegExp(`(>=|<=|>|<|==|=)?\\s*(${versionToken})`, 'g');
  let position = 0;
  for (const match of source.matchAll(constraint)) {
    const between = source.slice(position, match.index);
    if (between.length > 0 && !(position === 0 ? /^\s*$/.test(between) : separator.test(between))) {
      throw new Error(`Cannot read the range "${text}" near "${between.trim()}"`);
    }
    position = match.index + match[0].length;
    const version = parseVersion(match[2]);
    const operator = match[1] ?? '=';
    if (operator.startsWith('>')) lowers.push({ version, inclusive: operator === '>=' });
    else if (operator.startsWith('<')) uppers.push({ version, inclusive: operator === '<=' });
    else exacts.push(version);
  }
  if (!/^\s*$/.test(source.slice(position))) {
    throw new Error(`Cannot read the range "${text}" near "${source.slice(position).trim()}"`);
  }
  if (exacts.length > 0 && (lowers.length > 0 || uppers.length > 0)) {
    throw new Error(`Cannot read the range "${text}": it mixes exact versions with bounds`);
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
      return parseVersion(trimmed);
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

/**
 * Decides whether a resolved version is affected by one vulnerable entry of an advisory.
 *
 * Read per release line: every upper bound, and every patched version as an exclusive bound, is a threshold for its
 * major version. Where the version's own major has a threshold, it is affected while it is below the highest one, so
 * a range and a fix that disagree count against the version. Where it has none, it is affected while it is below the
 * highest threshold overall (an older line the vendor names no fix for), and not affected above them all (a later line,
 * released after the fix). A version below every lower bound is not affected. An entry with no threshold at all
 * affects every version from its lower bound up.
 * @param {string} version
 * @param {string | null | undefined} range
 * @param {string | null | undefined} patched
 */
export function isAffected(version, range, patched) {
  const resolved = parseVersion(version);
  const { lowers, uppers, exacts } = parseRange(range);
  const fixes = parsePatched(patched);

  if (exacts.length > 0) return exacts.some((exact) => compareVersions(resolved, exact) === 0);

  // Several lower bounds are read loosely: the version needs to be at or above only one of them.
  if (lowers.length > 0 && !lowers.some((bound) => above(resolved, bound))) return false;

  const thresholds = [...uppers, ...fixes.map((fix) => ({ version: fix, inclusive: false }))];
  if (thresholds.length === 0) return true;

  const sameLine = thresholds.filter((bound) => bound.version.parts[0] === resolved.parts[0]);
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

/**
 * Checks one vendor's repository advisories against the resolved packages.
 * @param {{repository: string, defaultPackage: string, aliases?: Record<string, string>}} source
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
  const failures = [];
  const allowed = [];
  const unmatched = new Set();
  let checked = 0;

  for (const advisory of advisories) {
    if (advisory.withdrawn_at || (advisory.state && advisory.state !== 'published')) continue;
    checked++;
    const id = advisory.ghsa_id;
    for (const entry of advisory.vulnerabilities ?? []) {
      const ecosystem = entry.package?.ecosystem;
      if (ecosystem && ecosystem.toLowerCase() !== 'nuget') continue;
      const named = normalisePackage(entry.package?.name) || normalisePackage(source.defaultPackage);
      const key = aliases.get(named) ?? named;
      const pinned = packages.get(key);
      if (!pinned) {
        unmatched.add(entry.package?.name || '(no package named)');
        continue;
      }
      for (const [version, files] of pinned.versions) {
        let affected;
        try {
          affected = isAffected(version, entry.vulnerable_version_range, entry.patched_versions);
        } catch (error) {
          failures.push(`${id} (${source.repository}): ${error.message}; assess ${pinned.name} ${version} by hand`);
          continue;
        }
        if (!affected) continue;
        const line = `${id} (${advisory.severity ?? 'unknown'}) affects ${pinned.name} ${version}: vulnerable "${entry.vulnerable_version_range ?? ''}", patched "${entry.patched_versions ?? ''}", in ${files.length} lock file(s), ${advisory.html_url ?? source.repository}`;
        const exception = assessed[id];
        if (!exception) failures.push(line);
        else if (exception.expires < today) failures.push(`${line}; its assessment (${exception.ledger}) expired on ${exception.expires}`);
        else allowed.push(`${line}; assessed in ${exception.ledger} until ${exception.expires}`);
      }
    }
  }
  return { failures, allowed, unmatched: [...unmatched].sort(), checked };
}
