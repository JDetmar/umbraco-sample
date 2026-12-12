// NuGet version parsing and ordering, shared by the vendor advisory check and the transitive pin check.

const versionPattern = /^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$/;

/**
 * Parses a NuGet version (1 to 4 numeric parts, optional prerelease and build metadata).
 * @param {string} text
 * @returns {{parts: number[], given: number, prerelease: string[], text: string}}
 */
export function parseVersion(text) {
  const match = versionPattern.exec(String(text).trim());
  if (!match) throw new Error(`Not a version: "${text}"`);
  return {
    parts: [1, 2, 3, 4].map((group) => Number(match[group] ?? 0)),
    // How many numeric parts were written: "17.8" names every 17.8.x where a range treats it as a wildcard.
    given: [1, 2, 3, 4].filter((group) => match[group] !== undefined).length,
    prerelease: match[5] ? match[5].split('.') : [],
    text: String(text).trim(),
  };
}

/** @returns {number} negative, zero or positive, as a sorts before, with or after b. */
export function compareVersions(a, b) {
  for (let index = 0; index < 4; index++) {
    if (a.parts[index] !== b.parts[index]) return a.parts[index] - b.parts[index];
  }
  // A release sorts after its prereleases; prerelease labels compare part by part, numbers before text.
  if (a.prerelease.length === 0 || b.prerelease.length === 0) return b.prerelease.length - a.prerelease.length;
  for (let index = 0; index < Math.max(a.prerelease.length, b.prerelease.length); index++) {
    const left = a.prerelease[index];
    const right = b.prerelease[index];
    if (left === undefined) return -1;
    if (right === undefined) return 1;
    const leftNumber = /^\d+$/.test(left);
    const rightNumber = /^\d+$/.test(right);
    if (leftNumber && rightNumber && Number(left) !== Number(right)) return Number(left) - Number(right);
    if (leftNumber !== rightNumber) return leftNumber ? -1 : 1;
    const order = left.localeCompare(right, 'en', { sensitivity: 'base' });
    if (order !== 0) return order;
  }
  return 0;
}

/**
 * The lowest version a NuGet dependency range allows, as lock files record it: "1.21.0" (at least), "[10.0.12, )",
 * "[17.0.0, 18.0.0)" or "(1.0.0, )". An exclusive lower bound is returned as the bound itself, which is only ever
 * compared with a release that satisfies it.
 * @param {string} range
 */
export function lowestAllowed(range) {
  const match = /^\s*[[(]?\s*([^,\s)\]]+)/.exec(String(range));
  if (!match) throw new Error(`Not a dependency range: "${range}"`);
  return parseVersion(match[1]);
}
