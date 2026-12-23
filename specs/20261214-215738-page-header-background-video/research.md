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
- **No pre-empting `IFileStreamSecurityAnalyzer`.**
  Because `FileStreamSecurityValidator` runs before the temporary file is written and returns only a boolean generic refusal, wiring it to reject MP4 limit violations would pre-empt the named-limit hook and break FR-015 / US4 scenario 2.
  If spike R1 confirms the named-limit hook already keeps refused files out of `/media` (and temporary uploads are never reachable by visitors), omit `IFileStreamSecurityAnalyzer`; only add a stream analyzer if spike R1 identifies an upload path that bypasses the named-limit hook without pre-empting it, scoped strictly to MP4 brands (`isom`, `iso2` to `iso6`, `mp41`, `mp42`, `avc1`, never AVIF or HEIF).
- If neither path can meet "before a visitor can reach it" and "names the limit", the work stops for the owner, rather than shipping one without the other.

**Spike exit**: an integration test that uploads, through the Management API, a file over each limit and a renamed HTML file, and shows the message named and no file under `/media` afterwards.

**Alternatives**: only the analyzer, which gives no named limit (fails FR-015); a client-side check in the back office, which a direct API call bypasses.

**Result (2026-12-23, Umbraco 17.9.0)**: neither hook above is early enough, and a third one meets both conditions.
- A validator on the Upload Video field is too late and too narrow.
  While it creates or updates a media item, Umbraco runs the property's value editor, which writes the file into the media store, even when validation has failed: a refused create leaves a file behind, and a refused update saves anyway.
  It would also miss an MP4 uploaded as a File or Image item, because those properties take any allowed extension.
- `MediaSavingNotification` is raised after the file is in the media store.
- Every back-office upload first goes through `ITemporaryFileService.CreateAsync`, which knows the file name and has written nothing yet.
  Temporary files are kept outside the web root, so no visitor can reach them.

**Decision**: the check stands in front of `ITemporaryFileService`.
A refused file is never written anywhere, whichever media type or property it was meant for.
Umbraco answers a blocked upload with one general title, and the back office shows the editor the title it gets, so a result filter on that one endpoint puts the named limit in the title.
No `IFileStreamSecurityAnalyzer` is added.
The refusal is logged with the upload's key, because no media item exists yet.
`VideoUploadTests` proves it on both hosts: each limit is named, no media type can use a refused upload, and no file is left in the media store.

One finding widened the check.
Umbraco compares extensions as text, ignoring characters with no width, so `clip.mp4` followed by a zero-width space is allowed, and the media store then drops the character and writes `clip.mp4`.
The check therefore judges the name the media store would write, not only the name as sent.

## R2. Byte ranges on both media stores (spike)

**Question**: Do the local-disk and Blob media paths answer `Range: bytes=0-1023` with 206 and the right `Content-Range`, and what do they do with a request for many ranges (threat model 0003, V4)?

**What is known**: nothing in the repository tests ranges today, and the AppHost runs no Blob emulator, so the Blob path can be exercised only on dev.

**Decision**: integration tests pin the local-disk answer (single range and multi-range).
The deploy smoke test (`scripts/smoke.sh`, guarded when Flagship seed media is present so `sites-dev` skips it) requests one range (`Range: bytes=0-1023`) and a multi-range (`Range: bytes=0-63, 64-127`) of the seeded video on dev, which uses Blob, asserting a 206 for the single range and confirming Blob does not amplify multi-range responses (V4).
If either path ignores ranges, or answers many ranges with more than the file, the fix is planned and the threat model updated before the page header uses the video.

**Result for local disk (2026-12-23)**: no configuration is needed.
A single range gets 206 with its `Content-Range` and only its bytes.
A request for several ranges, overlapping or not, gets the whole file once with 200, because ASP.NET Core serves one range or none, so ranges never multiply what is sent.
`VideoServingTests` pins both.

**Blob storage** goes through the same static file middleware, and the smoke test checks it on dev after the deploy.
It asks for `/media/sample/v2/background.mp4`, not the fixture: fixtures are not published, so a check of the fixture would always have been skipped on dev.
The sample video sits beside the sample images, and the check runs where the home page shows one, so the multi-site dev stack skips it.

## R3. A test browser that plays H.264 (spike)

**Question**: Can the e2e image (`mcr.microsoft.com/playwright:v1.66.1-noble`) decode H.264?
Open-source Chromium builds may lack it.

**Decision, pending the spike**: run the video journeys in whichever of Playwright's Chromium, WebKit or Firefox in the pinned image plays the seed video, shown by `HTMLMediaElement.canPlayType('video/mp4; codecs="avc1.42E01E"')` and by `currentTime` advancing.
The rest of the suite stays on Chromium.
If none of them plays it, adding a browser that does, such as Playwright's `chrome` channel, changes the e2e image and is proposed to the owner as a dependency (ES-015) before the video journeys are written.
The journeys for reduced motion, save-data, no script and decode failure do not need playback and run in every case.

**Result** (2026-12-23): all three browsers in the pinned image play the seed video, so the video journeys run in Chromium with the rest of the suite, and no dependency is needed.
Chromium 161, Firefox 162 and WebKit 27.2 each answered `probably`, reported 160 × 90 and 2 seconds, fired `playing` and then `ended` with `currentTime` at 2, and drew a frame to a canvas.

## R4. Seed and test videos without a new tool

**Decision**: a new script, `scripts/seed-video.mjs`, writes the MP4 files with Node's standard library only, as `scripts/seed-images.mjs` writes the PNG files.
It encodes H.264 Constrained Baseline with one intra frame of PCM macroblocks followed by frames whose macroblocks are all skipped, which is valid H.264 and needs no transform or entropy coder, and wraps it in a minimal MP4 (`ftyp`, `moov` with one video `trak`, `mdat`).
It writes:
- `sample/v2/background.mp4`: a small clip in the sample site's colours, which ships in the image so the smoke test can ask dev for it (R2);
- `fixtures/page-header-white.mp4`: all white, 2 seconds, for the contrast check over a white frame;
- `fixtures/page-header-video.mp4`: a two-tone frame (with `#000000` in the bottom-right control region so black-frame contrast can be checked in e2e), 2 seconds, for the journeys and visual baselines;
- the reader's test corpus: valid files at each limit, and invalid files over each limit, with an audio track, with location metadata (`©xyz`, `loci` and `com.apple.quicktime.location.ISO6709`; A3), with 90° rotated portrait dimensions, with `mdhd`/`tkhd` duration exceeding `mvhd`, with two video tracks, in another codec, fragmented, truncated, with leading HTML bytes before `ftyp`, and with box sizes that point outside the file.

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
- `ftyp`: must be the first box at offset 0 and name an MP4 brand (`isom`, `iso2` to `iso6`, `mp41`, `mp42`, `avc1`), so a file with leading HTML/script bytes before `ftyp` is refused as not MP4.
- `moov`: at most one `moov` box; any `moof` box is refused.
- `moov/mvhd`: `timescale > 0` and `duration > 0` (a zero duration or fragmented file is refused).
- `moov/udta`, `moov/udta/meta`, `moov/meta`, `trak/udta`, `trak/meta`, and top-level `meta`: any location box (`©xyz`, `loci`) or `keys`/`ilst` entry for `com.apple.quicktime.location.ISO6709` is refused (amendment A3), handling both ISO FullBox `meta` (4-byte version/flags header) and QuickTime `meta` (children immediately after box header).
- each `moov/trak`: `tkhd` width, height (16.16 fixed point), duration, and 3×3 transformation matrix (swapping effective displayed width and height on 90°/270° rotation so smartphone-rotated portrait clips are caught); `mdia/mdhd` `timescale > 0` and duration; `mdia/hdlr` handler type; `mdia/minf/stbl/stsd` with `entry_count == 1`, first sample entry type, and its width and height.

What it accepts: exactly one `trak`, with handler `vide` and sample entry `avc1` or `avc3`; effective duration (maximum of `mvhd`, `tkhd` and `mdhd` durations) greater than zero and at most 20 seconds; effective displayed width `> 0` and at most 1920 and height `> 0` and at most 1080 (taking the larger of `tkhd` and sample entry values, rotated if `tkhd` rotates 90°/270°); file length at most 4 MB; no location metadata.
A portrait video, 1080 × 1920 (encoded directly or via a 90°/270° rotation matrix), is refused on its height; the help text says the video must be landscape.
When a file has both a video track and an audio track (`soun`), `HasAudio` takes precedence over `MoreThanOneTrack` so the editor receives the sound-track message.
HTML bytes embedded inside a valid MP4's payload (`mdat`/`free`) are not rejected by the structural reader; `Content-Type: video/mp4` with `nosniff` is the serve-time control (threat model 0003, V1).

Bounds: at most 512 boxes visited, nesting at most 8 deep, every size checked against the bytes left before use, 64-bit sizes accepted only when they fit in what is left, and no allocation sized by the file.
The result is a closed type: accepted, with the facts, or refused, with one reason from a fixed set (too large, too long, too wide or tall, has audio, has location metadata, more than one track, not H.264, not MP4, unreadable).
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

**Decision** (amendment A1, accepted by the owner on 2026-12-22, PR #213): the control is a native button whose accessible name alone changes, `"Pause background video"` and `"Play background video"`, with no `aria-pressed`.

## R8. The control's colours

**Decision**: a solid pill in the inverse pair (`color.inverse` with `color.on-inverse` icon), ringed in `color.on-inverse`, with `color.focus-inverse` for focus.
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
