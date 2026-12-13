# Quickstart: manual checks for page owner and review cycle

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md)

Automated tests cover the acceptance scenarios (see the test map in [tasks.md](tasks.md)).
These checks are the ones a test cannot make, because they need a person looking at the back office or a deployed environment.
Run them on a local stack (`make run`, or `make run ISOLATED=1` beside another checkout) after each pull request that changes what an editor sees.

## 1. The fields in the editor (after the schema pull request)

1. Sign in to the back office, open any page, and open the Governance group.
2. Expected: Content owner, Review cycle (a choice of 3, 6, 12 or 24 months) and Last reviewed (a date with no time), each with help text that says what happens when it is left empty; and "Review date (no longer used)", whose help text says Last reviewed replaces it.
3. Open the People folder: it offers Content owner and Review cycle, and nothing else from governance.

## 2. The warning on publish (FR-020)

1. On a page whose section has no owner, and with no owner on the home page, publish the page.
2. Expected: the page publishes, and a warning notification says the page has no content owner.
3. Save a draft of the same page: no warning.
4. Set an owner on the home page and publish the page again: no warning.
5. Remove that owner again and use Publish with descendants on the page's section: the publish succeeds, and no warning appears, because Umbraco runs that publish in the background (research R10); the page shows in the summary's no-owner count.
   Record what the back office shows, for the owner's decision on FR-020.

## 3. The summary (administrator)

1. As an administrator, open Settings, Health Check, Content, and run the check.
2. Expected for each site: counts of pages with no owner, overdue and due soon; the ten sections and ten owners with the most findings; a way to the list.
   It fits on one screen, tells findings apart by words, and names no email address.
3. Expected: the way to the list opens `/umbraco/governance/pages.csv` (research R13 says what happens if the back office does not show the link as a link).

## 4. The list from an editor's browser (FR-023)

1. As an editor without the Settings section, sign in to the back office, then open the address the editor guide gives, `/umbraco/governance/pages.csv`, in the same browser.
2. Expected: the browser downloads the file.
3. Open it in a spreadsheet program: each value is in its own column, accents show correctly, and a page named `=1+1` shows as text.
4. Filter the Owner column to one name: the rows match the pages that person owns, directly or through a section.
5. Sign out, or open the address in a private window: 401, and no data.
6. Close the back office's tab, wait longer than half the back-office time-out (more than ten minutes by default), and open the address again: 401 (ADR 0033).

## 5. The scheduled signal (after deploying to dev)

1. Dev scales to zero, so keep the site awake for at least five minutes (open a few pages) to let the first run happen three minutes after start; then open the Application Insights resource for the dev stack, Metrics, custom namespace, `governance.pages`, split by `finding` and `site`.
2. Expected: one series per site and finding, matching the summary's counts.
3. In the dev stack's Log Analytics workspace, search the container's console logs for `Governance check for site`: lines carry counts and site keys only.
4. Dev has no governance alert (research R11).
   In the first stack with the availability test on, the owner checks once that the alert fires within the hour when the start date is removed from a throwaway revision's configuration; agents do not change deployed configuration.
