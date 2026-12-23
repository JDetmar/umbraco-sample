# Form

A lead form that sends a visitor's details to the marketing platform (threat model 0001). Element type `formBlock`, view `src/UmbracoSample.Flagship/Views/Partials/Components/Form.cshtml` (it stays in the host, because it posts to the host's `LeadFormController`), model `FormModel`, post-back `LeadFormController` (`src/UmbracoSample.Flagship/Leads`).

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Up to 120 characters; rendered as `h2` and names the form's region |
| Intro | `intro` | Textarea | No | Up to 500 characters |
| List | `list` | Dropdown (Lead list) | Yes | A key from `Leads:Lists`; only configuration knows the platform's list ID. A marketing list gets the lead only with consent |
| Consent version | `consentVersion` | Dropdown (Consent version) | Yes | A key from `Leads:Consent`, which holds the fixed wording for that version |
| Thank-you message | `thankYou` | Textstring | Yes | Up to 200 characters; shown only after the platform confirms the lead |

The visitor's fields are fixed in code: name and email (required), company and message (optional), and an unticked marketing consent box. A hidden honeypot field catches bots.

The field labels take the theme's `font.size.label` and `font.weight.label`, and the fields and message box take `size.field` as their least height (docs/themes.md, "Shape and type"). The consent box's label keeps body size and weight, and the submit is the primary button, at `size.target`.

**Not rendered when** a required property is empty, the form is switched off (`Leads:Enabled`, off by default; on in dev, where it posts to the MAP stub (ADR 0022), and off in production until the edge exists; outside development it also refuses to start without the shared key ring, ADR 0021), or the consent version has no configured wording.

**Configuration** (`appsettings.json`, synthetic values):

```json
"Leads": {
  "Enabled": false,
  "Lists": { "general-enquiry": { "ListId": "...", "Purpose": "Sales" }, "newsletter": { "ListId": "...", "Purpose": "Marketing" } },
  "Consent": { "2026-11": "The wording the visitor sees" }
}
```

A test keeps the back-office dropdowns and these keys identical. Changing consent wording means adding a new version, never editing an old one.

**How a post is handled**, in order: the 32 KB front-end body limit (413), the `lead-form` rate limit of 3 posts per 10 minutes per client (429), antiforgery (400), then `LeadSubmissionHandler` (render token, bot screen, block lookup on the posted page, field rules, list routing, platform call). The page re-renders in place with the result and the visitor's input. Every form page and response carries `no-store`.

**Render token.** Each page view issues a new token, with its own idempotency key. A re-render after an invalid post, an outage or an unknown outcome keeps the posted token, so a resubmission cannot create a second lead. A refused post gets a fresh token.

**Results shown:** thank-you message; field errors with a summary linking to each field; "please try again"; "contact us another way"; "please wait before you send again"; "please reload the page".

**Fixtures:** `/fixture-form/` has one form (general enquiry, consent version `2026-11`). Locally and in the integration tests the form is on and posts to the in-memory MAP stub (`tests/UmbracoSample.MapStub`).

**Tests:** `FormBlockSchemaTests`, `FormBlockTests` and `LeadFormOffTests` (fast); `LeadFormTests` (integration: 400, 413 including the direct surface route and chunked bodies, 429, no-store, token per render and reuse, a token only on its own page, posted `listId` ignored, double submit, outage, no visitor values in logs or spans); `e2e/tests/form.spec.mjs` (keyboard journey, error journey with axe), `e2e/tests/visual-states.spec.mjs` (the form with a mistake), plus the axe and visual suites on `/fixture-form/`.

**After a post** the page returns to the form's result by its fragment (`#f-…`): after a post the fragment id sits on the thank-you, error summary or notice (which carries `tabindex="-1"` and `autofocus`), so the browser scrolls to it and focuses it and a screen reader announces it, with no script. A browser skips `autofocus` when the fragment targets another element, which is why the id moves. The query string is kept.

## When this form is not enough

**What the lead form is for.** One form with fixed fields.
Nothing is stored on the site, and each lead goes to one destination, the marketing platform.
[Threat model 0001](../threat-models/0001-lead-form.md) ("lead form forwarded to the marketing automation platform") covers all of it.

**What it is not for.** Fields that editors define, conditional or multi-page forms, file uploads, entries kept and exported in the back office, notification emails to staff, and forms that are not leads.
A form builder stores and moves personal data in ways that threat model 0001 does not cover.

**What a site needs first.** Before a site adds a form builder, it needs all of these:

- an approved dependency: an entry in [`docs/dependencies.md`](../dependencies.md) with the owner's approval (ES-015);
- an ADR in [`docs/adr/`](../adr/README.md) (ES-019);
- a threat model in `docs/threat-models/` (ES-023), with rules for retention and deletion that cover entries wherever they are kept, including exports and backups (ES-058, ES-059);
- a check that its markup works with the content security policy, which allows no inline script, `<style>`, `style` attribute or `on*` handler ([ADR 0008](../adr/ADR-0008-security-headers-and-third-party-allowlist.md), "Security headers, content security policy and the third-party allowlist").
