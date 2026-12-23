// Usage: node scripts/coverage-report.mjs <report directory> <floors json>       the fast tests (make test)
//        node scripts/coverage-report.mjs <report directory> --suite integration  the integration tests (make test-integration)
// Prints the coverage summary as Markdown (and appends it to the GitHub step summary in CI), then fails only if
// an assembly with a floor is below it (ES-002: coverage is diagnostic; floors only on critical modules). The
// integration suite has no floors: it measures what the slow tests reach, to show where a fast or integration test is
// missing, and lists each file's lines that no test ran. A report that measured nothing (no assembly, or no line)
// says so in place of the table: it fails the fast tests everywhere, because their floors cannot be checked, and
// fails the integration suite in CI (CI set to any non-empty value), but only warns elsewhere.
import { appendFileSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { checkFloors, fastTests, measuredNothing, mergeReports, parseCobertura, summarise, toMarkdown } from './coverage-policy.mjs';

const [directory, second, third] = process.argv.slice(2);
const integration = second === '--suite' && third === 'integration';
if (!directory || !second || (second === '--suite' && !integration)) {
  console.error('Usage: node scripts/coverage-report.mjs <report directory> <floors json> | --suite integration');
  process.exit(2);
}

const files = readdirSync(directory).filter((name) => name.includes('.cobertura.') && name.endsWith('.xml'));
if (files.length === 0) {
  console.error(`No Cobertura reports in ${directory}.`);
  process.exit(1);
}

const floors = integration ? {} : JSON.parse(readFileSync(second, 'utf8')).floors;
const summary = summarise(mergeReports(files.map((name) => parseCobertura(readFileSync(join(directory, name), 'utf8')))));
const markdown = toMarkdown(summary, floors, integration
  ? {
    title: 'Coverage of the integration tests (diagnostic, ES-002)',
    note: 'Measured in the sites that Aspire starts, Razor views included, while the integration tests drive them. No floors: it shows which code only the end-to-end tests, or no test, reaches.',
    files: true,
  }
  : fastTests);
console.log(markdown);
if (process.env.GITHUB_STEP_SUMMARY) {
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, markdown);
}

const failures = checkFloors(summary, floors);
if (measuredNothing(summary)) {
  const cause = 'On a platform where the profiler does not attach to the sites, dotnet-coverage prints "Profiler was not initialized" and measures nothing.';
  if (!integration) {
    failures.push('Nothing was measured, so the coverage floors cannot be checked.');
  } else if (process.env.CI) {
    failures.push(`Nothing was measured by the integration tests. ${cause}`);
  } else {
    console.error(`Warning: nothing was measured by the integration tests. ${cause} CI fails in this case.`);
  }
}

for (const failure of failures) {
  console.error(failure);
}

process.exit(failures.length === 0 ? 0 : 1);
