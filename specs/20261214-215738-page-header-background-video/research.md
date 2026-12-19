# Research: Page header background video

The significant decisions are in ADR 0039 and threat model 0003.
This file records the smaller choices the plan rests on, and the spikes that settle what could not be read from documentation.
A spike's result is recorded here, in the pull request that runs it, before the code that depends on it.

## R1. Where the upload check runs (spike)

**Question**: Which Umbraco 17.9 extension point checks an uploaded MP4 before a visitor can reach it, and shows the editor which limit it breaks (spec FR-015, User Story 4)?

**What is known**:
- `IFileStreamSecurityAnalyzer` (Umbraco.Core 17.9.0) is run by `FileStreamSecurityValidator` on every upload stream, in memory, before the temporary file is written.
  It returns only true or false, and it does not see the file name, so the editor gets a generic refusal.
- A notification handler for `MediaSavingNotification` can cancel a save with an `EventMessage` the back office shows.
  It is not known whether, by then, the file has already been moved from temporary storage into the media store, where a visitor could fetch it.
- The upload field's value editor validates the temporary file before the media item is saved.
  It is not known whether a validator can be added there for one data type without replacing the property editor.

**Decision, pending the spike**:
- **The named-limit check** runs where the file name is known and before the file reaches the media store: a validator on the Upload Video field if the spike shows one can be added, otherwise a `MediaSavingNotification` handler, provided a cancelled save leaves no file in the media store.
- **A stream analyzer** runs as well, as defence in depth.
  It handles only streams whose `ftyp` box names an MP4 brand (`isom`, `iso2` to `iso6`, `mp41`, `mp42`, `avc1`).
  It must not handle AVIF or HEIF, which are also ISO base media files and are allowed images.
  It refuses such a stream unless the reader accepts it.
- If neither path can meet "before a visitor can reach it" and "names the limit", the work stops for the owner, rather than shipping one without the other.

**Spike exit**: an integration test that uploads, through the Management API, a file over each limit and a renamed HTML file, and shows the message named and no file under `/media` afterwards.

**Alternatives**: only the analyzer, which gives no named limit (fails FR-015); a client-side check in the back office, which a direct API call bypasses.

## R2. Byte ranges on both media stores (spike)

**Question**: Do the local-disk and Blob media paths answer `Range: bytes=0-1023` with 206 and the right `Content-Range`, and what do they do with a request for many ranges (threat model 0003, V4)?

**What is known**: nothing in the repository tests ranges today, and the AppHost runs no Blob emulator, so the Blob path can be exercised only on dev.

**Decision**: integration tests pin the local-disk answer.
The deploy smoke test (`scripts/smoke-sites.sh`) requests one range of the seeded video on dev, which uses Blob, and fails without a 206.
If either path ignores ranges, or answers many ranges with more than the file, the fix is planned and the threat model updated before the page header uses the video.

## R3. A test browser that plays H.264 (spike)

**Question**: Can the e2e image (`mcr.microsoft.com/playwright:v1.66.0-noble`) decode H.264?
Open-source Chromium builds may lack it.

**Decision, pending the spike**: run the video journeys in whichever of Playwright's Chromium, WebKit or Firefox in the pinned image plays the seed video, shown by `HTMLMediaElement.canPlayType('video/mp4; codecs="avc1.42E01E"')` and by `currentTime` advancing.
The rest of the suite stays on Chromium.
If none of them plays it, adding a browser that does, such as Playwright's `chrome` channel, changes the e2e image and is proposed to the owner as a dependency (ES-015) before the video journeys are written.
The journeys for reduced motion, save-data, no script and decode failure do not need playback and run in every case.

## R4. Seed and test videos without a new tool

**Decision**: a new script, `scripts/seed-video.mjs`, writes the MP4 files with Node's standard library only, as `scripts/seed-images.mjs` writes the PNG files.
It encodes H.264 Constrained Baseline with one intra frame of PCM macroblocks followed by frames whose macroblocks are all skipped, which is valid H.264 and needs no transform or entropy coder, and wraps it in a minimal MP4 (`ftyp`, `moov` with one video `trak`, `mdat`).
It writes:
- `fixtures/page-header-white.mp4`: all white, 2 seconds, for the contrast check over a white frame;
- `fixtures/page-header-video.mp4`: a two-tone frame, 2 seconds, for the journeys and visual baselines;
- the reader's test corpus: valid files at each limit, and invalid files over each limit, with an audio track, with two video tracks, in another codec, fragmented, truncated, and with box sizes that point outside the file.

A short video keeps the three-play journey within 10 seconds.
A test in `scripts/test/` checks that the script's output is byte-for-byte what is committed and that the seed files stay small, as the seed image test does.

**Alternatives**:
- ffmpeg in a digest-pinned container image: it encodes anything, but it is a new tool for the owner to approve (ES-015) and makes the seed files depend on its version.
  It stays the fallback if a browser in R3 refuses the hand-written stream.
- A video committed as a binary with no script to reproduce it: not reproducible, and it breaks the seed media rule that every file can be regenerated (`docs/seed-media.md`).

## R5. The MP4 reader

**Decision**: `UmbracoSample.Domain/Media/Mp4Inspection` (names settled in the tasks), working on `ReadOnlySpan<byte>`.
The architecture test forbids `System.IO` in the domain, so the host reads the upload, at most 4 MB plus one byte, and passes the bytes in.

What it reads:
- `ftyp`: an MP4 brand, as in R1.
- `moov/mvhd`: timescale and duration; a duration of zero (a fragmented file) is refused, and any `moof` box is refused.
- each `moov/trak`: `tkhd` width and height (16.16 fixed point), `mdia/hdlr` handler type, `mdia/minf/stbl/stsd` first sample entry type and its width and height.

What it accepts: exactly one `trak`, with handler `vide` and sample entry `avc1` or `avc3`; duration at most 20 seconds; displayed width at most 1920 and height at most 1080, taking the larger of the `tkhd` and sample entry values; file length at most 4 MB.
A portrait video, 1080 × 1920, is refused on its height; the help text says the video must be landscape.

Bounds: at most 512 boxes visited, nesting at most 8 deep, every size checked against the bytes left before use, 64-bit sizes accepted only when they fit in what is left, and no allocation sized by the file.
The result is a closed type: accepted, with the facts, or refused, with one reason from a fixed set (too large, too long, too wide or tall, has audio, more than one track, not H.264, not MP4, unreadable).
The host turns the reason into the editor's message, so the domain holds no wording.

Its tests follow the redirect map's pattern (ADR 0009): example tests per rule, CsCheck property tests that generate box trees with hostile sizes and depths, and a corpus folder replayed by name (`valid-*` accepted, `invalid-*` refused), copied to the test output.

The time bound of FR-016 is a cancellation the host applies around reading the request stream; the parse itself is bounded by its box count, so it needs no clock.

## R6. Rendering the stored video

**Decision**: the mapper reads the picked video's `umbracoExtension` and `umbracoBytes` properties, which Umbraco stores when the file is uploaded, and never opens the file at render.
A video that is not `mp4` or is over 4 MB is set aside with a warning (User Story 5, scenario 4).
A missing file is found by the media item having no URL, as for images.

`PageHeaderSetAside` gains `Video`, and `PublishedBlockSource` logs it with the same message shape as #182: block key, page key and the alias `backgroundVideo`, never content.

## R7. The control's accessible name and state

The spec asks for both a changing accessible name and a pressed state (User Story 2, scenarios 2 and 3; FR-010).
The WAI-ARIA Authoring Practices advise against changing a toggle button's label when its pressed state changes, because a screen reader would then announce, for example, "Play background video, pressed", which contradicts itself.
The Practices' own carousel example uses a button whose label alone changes ("Stop" and "Start"), with no pressed state.

**Proposal for the owner** (amendment A1 in the plan): the control is a native button whose accessible name alone changes, "Pause background video" and "Play background video", with no `aria-pressed`.
The spec cannot be changed without the owner, so until A1 is decided, tasks that write the control wait.

## R8. The control's colours

**Decision**: a solid pill in the inverse pair (`color.inverse` with `color.on-inverse` text and icon), ringed in `color.on-inverse`, with `color.focus-inverse` for focus.
The pair is already tested at 4.5:1 and the focus colour at 3:1 (`frontend/test/tokens.test.mjs`).
Against the overlay the pill sits on, the light ring reaches 3:1 over any frame under the 54% overlay (the darkest the backdrop can be is black and the lightest about `#757575`) and under the 42% title overlay (about `#949494`), and the dark pill does over a white frame with no overlay (the hidden title).
`compositePairs` gains the ring and the pill against the overlay, so the tokens test proves it in every theme.

## R9. The script

**Decision**: a module in `frontend/src` imported by `site.js`, enhancing `[data-page-header-video]`.
- The markup has `muted`, `playsinline`, `preload="none"`, no `autoplay`, no `loop`, `aria-hidden="true"`, and `hidden`; the control is rendered `hidden`.
  Without script nothing is requested or shown (User Story 2, scenario 7).
- On `load`, unless `prefers-reduced-motion: reduce` matches or `navigator.connection.saveData` is true, the script shows the control, then calls `play()`.
  The video is revealed on `playing`, so the image stays until a frame is ready.
- `ended` counts plays: under three it plays again from the start; at three it hides the video and the control offers to play, and playing starts a new run.
  Pausing keeps the count, so resuming continues the run (FR-013).
- A rejected `play()` (autoplay blocked) leaves the image and offers to play; an `error` event hides the video and the control.
- A change to the reduced-motion preference while playing pauses the video (User Story 3, scenario 3).
- Nothing is written to cookies or storage (FR-012).

The module today is 1,314 bytes gzipped against its 3 KB budget, and this adds an estimated 600 to 800.

Off-screen pausing is not built (spec, Edge Cases).

## R10. Lighthouse on the video fixture

Lighthouse runs without reduced motion, so it downloads the video after load, and `total-byte-weight` (400 KB) counts it.
**Decision**: the video fixture gets its own assertions in `e2e/lighthouserc.cjs`: `resource-summary:media:size` at most 4,194,304 bytes; the existing per-type budgets (script, stylesheet, image, font, third party) unchanged; `total-byte-weight` at 400 KB plus 4 MB for that page only (FR-025).
The video fills the same box as the image, so it is never a larger largest-contentful-paint candidate, and the existing LCP warning holds (FR-023).
If R3 shows Lighthouse's browser cannot decode H.264, the media assertion still checks the bytes fetched, and the plan records that playback is checked by the e2e journeys instead.

## R11. Tests that need a seam

- **Save-data**: browsers expose it only as `navigator.connection.saveData`, which Playwright cannot set, so the journey defines it with an init script before the page loads.
- **Visual baselines**: taken with the video paused on its first frame, which the seed video makes deterministic, and with reduced motion (the image).
- **Contrast over video**: the existing check samples a pixel of the banner over `page-header-white.png`; the video version samples the same point while `page-header-white.mp4` is playing, after `playing` has fired.
