// Browser launch options shared by the Playwright config and any spec that adds its own (tests/layout-stability.spec.mjs).
// The multi-site host's pages are on *.localhost hostnames (tests/pages.mjs). Chromium resolves those to this machine;
// where the site runs on the Docker host instead (macOS, scripts/e2e.sh), map them to it. The Host header is unchanged.
const siteHost = new URL(process.env.E2E_BASE_URL ?? 'http://localhost:43835').hostname;

export const launchOptions = siteHost === 'localhost' ? {} : { args: [`--host-resolver-rules=MAP *.localhost ${siteHost}`] };
