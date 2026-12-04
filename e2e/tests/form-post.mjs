// Posting the lead form from an end-to-end test. Deployed sites allow 3 posts per client per 10 minutes; the AppHost
// raises that for local runs and CI, and only the desktop project posts (10 posts per run: two in form.spec.mjs, and
// one per theme in each of visual-states.spec.mjs and type-styles.spec.mjs).
import { expect } from './fixtures.mjs';

// The site refuses a post sooner than SubmissionScreen.MinimumAge (3 s) after the page was rendered; keep this above it.
export const humanPause = 3_200;

/** Submits the form and fails with the reason if the rate limit refused the post. */
export async function submit(page, action) {
  await page.waitForTimeout(humanPause);
  const [response] = await Promise.all([
    page.waitForResponse((r) => r.request().method() === 'POST'),
    action(),
  ]);
  expect(response.status(), 'rate-limited: check Leads__Form__PermitLimit in the AppHost').not.toBe(429);
}
