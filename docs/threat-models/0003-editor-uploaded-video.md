# Threat model 0003: editor-uploaded video served from the site's own origin

- Status: **Accepted by the owner on 2026-12-22 ([PR #213](https://github.com/JDetmar/umbraco-sample/pull/213)) (ES-023, ES-040).** Decisions D1 (this model, ADR 0039 and the residuals in section 4), D2 (`Cross-Origin-Resource-Policy: same-site` on video responses) and D3 (refuse MP4s carrying location metadata) were all accepted. The two residuals in section 8 were accepted on 2026-12-23 ([PR #290](https://github.com/JDetmar/umbraco-sample/pull/290)).
- Date: 2026-12-18
- Scope: the page header background video (spec `specs/20261214-215738-page-header-background-video`, ADR 0039): uploading an MP4 to the media library, checking it, storing it, serving it to visitors, and playing it in the page header, on both hosts.
- Clauses: ES-007, ES-021, ES-023, ES-025, ES-026, ES-034, ES-043, ES-047; framework TST-09, TST-10

## 1. What is being built

A back-office user uploads an MP4 to the media library and picks it on a page header.
The site reads the file's structure and accepts it only if it is H.264 video with no other track, at most 4 MB, 20 seconds and 1920 × 1080 pixels, with no location metadata (ADR 0039).
The file is stored in the media store, the same as images: local disk on a developer's machine, and a private Blob container in Azure (threat model 0002, T9).
Visitors fetch it from the site's own origin, under `/media`, after the page has loaded, unless they ask for reduced motion or to save data.
The site's script plays it muted three times and then shows the header image again.

## 2. Data flow and trust boundaries

| # | Boundary | Who is on the other side | Trust |
|---|---|---|---|
| 1 | Back office to the upload endpoint | A signed-in back-office user with access to the Media section, or anyone holding their session | Authenticated, but the file's bytes are untrusted: the user may be careless, or the account compromised |
| 2 | Upload endpoint to the MP4 reader | The uploaded bytes | Untrusted input to owned parser code (ES-007, ES-021) |
| 3 | Site to the media store | Local disk, or Blob through the site's managed identity (threat model 0002, boundary 3) | Trusted |
| 4 | Visitor's browser to `/media` | Anyone on the internet | Untrusted; the response is public |
| 5 | The video's bytes to the visitor's browser | The browser's media decoder | The site trusts the browser to treat `video/mp4` with `nosniff` as media only |

## 3. Assets

| Asset | Classification | Where it lives |
|---|---|---|
| The site's origin, which the content security policy trusts for script and style | Integrity-critical: anything that runs from it runs as the site | Every page |
| The site's availability: CPU, memory and request threads | Availability | The container |
| Egress and storage spending | Cost | Azure bill (threat model 0002, T7) |
| Uploaded video files | Public once used on a published page; may carry metadata the editor did not mean to publish | Media store |

## 4. Threats and mitigations

| # | Threat | Mitigation | Residual |
|---|---|---|---|
| V1 | Elevation of privilege: a file uploaded as `.mp4` runs as script or style, or renders as a page, from the trusted origin, by stored script in rich text (DEV-007) or by a visitor opening its URL | The file is served as `video/mp4` with `X-Content-Type-Options: nosniff`, which every response already carries (ADR 0008). Browsers never run a `video/*` response as script, and with `nosniff` never use it as a stylesheet; opening it shows a media player, not a page. The reader requires `ftyp` at offset 0 and refuses anything that is not a well-formed MP4 of one H.264 track, so a renamed HTML file or a file with leading HTML bytes before `ftyp` is refused at upload. Integration tests request a seeded video (and a valid MP4 carrying HTML bytes inside `mdat`/`free`) and assert `video/mp4` and `nosniff`, and upload tests refuse a renamed HTML file and a file with leading HTML bytes | Rests on browsers keeping the MIME-type blocking that the Fetch standard requires; a valid MP4 carrying HTML bytes inside `mdat`/`free` is accepted by the structural reader, and `video/mp4` with `nosniff` is what keeps it from running as script, style or HTML |
| V2 | Denial of service: a crafted file makes the reader loop, recurse, allocate or read without end (huge or zero box sizes, 64-bit sizes, deep nesting, boxes that point outside the file) | The reader works on at most the 4 MB the limit allows plus one byte, read once; it never allocates by a size the file declares; it caps the boxes it visits and their depth; every size is checked against what remains before it is used; it refuses anything it cannot parse (fail closed). A file over 4 MB is refused one byte past the limit. Property tests with CsCheck feed generated hostile structures on every run of the fast tests, which is the generator-based fuzzing the ledger records for ES-007, and a retained corpus replays every input that ever broke it | A bug in the bounds themselves; the weekly mutation testing of the domain (`make mutation-domain`) checks that the tests would catch one. The reader believes the length and frame size the file's headers state, so a file altered on purpose to understate them is accepted (section 8) |
| V3 | Denial of wallet: visitors, bots or another site's pages download the video many times, running up egress (threat model 0002, T7) | 4 MB per file; the video is fetched only after the page's load event, and never under reduced motion or save-data; it plays three times and then stops; at most one video per page; video responses send `Cross-Origin-Resource-Policy: same-site` (D2), stopping browsers on other sites from embedding or hotlinking the file. Before the edge exists, the container serves every request (DEV-010) | Each visit that plays the video costs up to 4 MB of egress until the edge caches it, which is looked at again before any production environment (DEV-010); direct non-browser fetches are not stopped by `Cross-Origin-Resource-Policy` |
| V4 | Denial of service: many or overlapping byte ranges make the site read or send far more than the file | Byte ranges are needed for Safari. ASP.NET Core serves one range, or the whole file once when a request names several, so ranges never multiply what is sent (research R2). `VideoServingTests` pins this on local disk, and the deploy smoke test checks on dev, which uses Blob, that one range is served alone and overlapping ranges send no more than the file | One visitor can still ask for the file many times (V3) |
| V5 | Information disclosure: the uploaded video carries metadata the editor did not mean to publish, such as the place it was filmed, the device, or the author's name | The help text tells editors to export a clean file, and the reader refuses an MP4 that carries location metadata (`©xyz`, `loci`, or QuickTime `com.apple.quicktime.location.ISO6709`) (D3) | Non-location metadata such as author or device name is still published with the file unless stripped before export; images have the same exposure today. A position written some other way, such as in an XMP packet, is not looked for (section 8) |
| V6 | Spoofing or elevation of privilege: someone without the right uploads or replaces a video | Only signed-in back-office users with Media access can upload, as for images; in the multi-site host each site's editors are limited to their own media folder (threat model 0002, T14) | Unchanged from images |
| V7 | Repudiation: nobody can tell who uploaded or replaced a video | Umbraco's audit trail records media saves with the user | The audit trail is not tamper-evident (DEV-020) |
| V8 | Tampering: a deployed environment widens the upload extensions through configuration | `UploadPolicyTests` checks both hosts' `appsettings.json`; ADR 0008 already notes that environment variables can widen the list | Unchanged from ADR 0008 |
| V9 | Information disclosure: a video that is unpublished, unused or in the recycle bin is still reachable at its URL | Same behaviour as images: media URLs are public | Unchanged from images |
| V10 | Tampering or elevation of privilege: a hostile file attacks the visitor's video decoder | The site never decodes video itself; the browser's decoder is sandboxed and patched by its vendor; the reader admits only H.264 in MP4, the most exercised path | A decoder bug in an unpatched browser; the same exposure exists on any site with video |

The site stores nothing in the visitor's browser for the video (spec FR-012), and no third party takes part, so no visitor personal data is collected.
No LLM reads the uploaded file, so prompt injection does not apply (ES-042).

## 5. Bounds (ES-043, ES-047)

| Work | Bound |
|---|---|
| Upload size | 4 MB; reading stops one byte past it. The request itself is received first, within the server's request limit, from a signed-in user only |
| Reading the file | At most 4 MB plus one byte, once; a fixed number of boxes and a fixed depth, so no box size can extend its work; the check also stops, and refuses the file, after 10 seconds (spec FR-016) |
| Visitor download | At most 4 MB per page view that plays the video; nothing under reduced motion or save-data |
| Playback | Three plays of at most 20 seconds each, then the image |

## 6. Decisions for the owner

Agents do not accept risks (CLAUDE.md).
The owner decided all three on 2026-12-22 ([PR #213](https://github.com/JDetmar/umbraco-sample/pull/213)):

- **D1. Accept this model and ADR 0039, with the residuals in section 4.**
  Outcome: **Accepted (2026-12-22).**
- **D2. Send `Cross-Origin-Resource-Policy: same-site` on video responses (V3).**
  Browsers then refuse to load the site's videos on other sites' pages, limiting hotlinking while leaving images unchanged so other sites can still show share images.
  It does not stop a server or a person downloading the file, and the site's own pages are unaffected.
  Outcome: **Accepted (2026-12-22)**, for video only; recorded as spec amendment A2.
- **D3. Refuse an MP4 that carries location metadata (V5).**
  The reader already walks the boxes, so it refuses a file carrying a location box (`©xyz` or `loci`) or a QuickTime location key (any `com.apple.quicktime.location.` key, such as `com.apple.quicktime.location.ISO6709`) and says so to the editor.
  Outcome: **Accepted (2026-12-22)**; recorded as spec amendment A3.

## 7. What acceptance unlocks

Implementation of ADR 0039: `mp4` in both hosts' upload lists, the reader and its tests, the upload check, `media-src 'self'`, and the page header video.
Since the upload is allowed, threat model 0002 points here from T7 and T9, and the ledger's DEV-007 entry names the new compensating control.

## 8. Changes since the owner's acceptance

The owner accepted sections 1 to 7 as they stood on 2026-12-22.
Building the upload check (2026-12-23) settled what was open and found two residuals that were not written down.

**Residuals the owner accepted on 2026-12-23 ([PR #290](https://github.com/JDetmar/umbraco-sample/pull/290)).**

- **Stated length and frame size (V2, V3).**
  The reader takes the duration and the dimensions from the file's headers, as planned, and does not decode the video to check them.
  A signed-in editor who alters a file's headers on purpose can store a video that runs longer than 20 seconds or is larger than 1920 × 1080.
  An ordinary export always states its real values.
  The 4 MB limit, `video/mp4` and `nosniff` do not depend on the headers, so neither the cost of a play nor what the browser may run changes.
- **Location in other metadata (V5).**
  The reader looks for location where D3 names it.
  A position written elsewhere, such as in an XMP packet, is not found, and is published with the file.

**Facts that changed, with no new risk.**

- V4 is settled: ranges never multiply what is sent (research R2).
- A file over 4 MB is refused after one byte past the limit is read, not before reading, because the size a request states is not relied on (V2, section 5).
- The reader refuses every key that starts with `com.apple.quicktime.location.`, not only the `ISO6709` one (D3).
- V3 says when its cost is looked at again: before any production environment.
