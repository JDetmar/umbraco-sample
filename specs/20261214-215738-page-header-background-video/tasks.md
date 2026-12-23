---

description: "Task list for page header background video"
---

# Tasks: Page header background video

**Input**: Design documents from `specs/20261214-215738-page-header-background-video/`

**Prerequisites**: spec.md approved by the owner (with amendments A1 to A3 approved on 2026-12-22), plan.md, research.md, data-model.md, contracts/page-header-video.md, quickstart.md

**Tests**: Required. Every user story has the test tasks ES-037 requires, and a story with none records the reason ES-037 accepts (constitution, principle IV).

**Organization**: Tasks are grouped by user story, ordered by delivery dependencies (PR 2 delivers upload and serving in US4 and US6 before PR 3 delivers the page header video in US1, US2, US3, US5 and US7, because PR 3's fixtures require uploaded video to be allowed and served).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (US1 to US7)
- Include exact file paths in descriptions

## Path Conventions

- Paths follow the layout table in `CLAUDE.md` and the placement table in `plan.md`.
- Shared code goes in `src/UmbracoSample.<Library>`, host code in `src/UmbracoSample.Flagship` or `src/UmbracoSample.MultiSite`.
- Schema changes are made in the back office under `make schema` and committed from `src/UmbracoSample.Schema/uSync/Root`; never by editing uSync files by hand.
- "Research Rn" refers to [research.md](research.md); "data-model.md *Entity.field*" refers to [data-model.md](data-model.md); "contract" refers to [contracts/page-header-video.md](contracts/page-header-video.md).
- Pull request mapping from `plan.md` ("Delivery"): PR 1 (PR #213) is Phase 1 (T001 to T005); PR 2 is Phase 2 plus US4 and US6 (T006 to T025) and PR 2's Polish tasks (T056, T058); PR 3 is US1, US2, US3, US5 and US7 (T026 to T052) and PR 3's Polish tasks (T053 to T059).

## Phase 1: Setup (Before Implementation — PR 1 / PR #213)

**Purpose**: Everything `plan.md` marks "comes first" or "needs the owner" (constitution, principle V)

**⚠️ CRITICAL**: No implementation task starts until this phase is complete

- [x] T001 Confirm `specs/20261214-215738-page-header-background-video/spec.md` is Approved, with the owner's approval linked (2026-12-18, PR #213)
- [x] T002 [P] Write ADR 0039 in `docs/adr/ADR-0039-editor-uploaded-video-checked-at-upload.md` and add it to `docs/adr/README.md` (FR-019; PR #213)
- [x] T003 [P] Write threat model 0003 in `docs/threat-models/0003-editor-uploaded-video.md` covering editor uploads, serving, denial of wallet and decisions D1 to D3 (FR-020; PR #213)
- [x] T004 Confirm no new dependency is planned in `specs/20261214-215738-page-header-background-video/plan.md` (ES-015; R3 or R4 fallback would be proposed in `docs/dependencies.md` for owner approval before use)
- [x] T005 Owner: accept ADR 0039 and threat model 0003 with their residuals (D1), decide `Cross-Origin-Resource-Policy: same-site` on video responses (D2 / A2), location-metadata refusal (D3 / A3) and the label-only pause/play control (A1); record all outcomes in `docs/adr/ADR-0039-editor-uploaded-video-checked-at-upload.md`, `docs/adr/README.md`, `docs/threat-models/0003-editor-uploaded-video.md` and `specs/20261214-215738-page-header-background-video/spec.md` (all accepted by the owner on 2026-12-22, PR #213)

---

## Phase 2: Foundational (Blocking Prerequisites — PR 2)

**Purpose**: The deterministic seed and corpus video generator and the framework-free MP4 reader in `UmbracoSample.Domain`, which upload validation (US4), serving tests (US6) and page header rendering (US1 to US3, US5, US7) all depend on.
Domain work is test-first: write the tests, see them fail, then implement (ES-008).

- [x] T006 Write `scripts/seed-video.mjs` (Node standard library only, research R4) to generate `src/UmbracoSample.Flagship/SeedMedia/fixtures/page-header-white.mp4`, `src/UmbracoSample.Flagship/SeedMedia/fixtures/page-header-video.mp4` (two-tone frame with `#000000` behind the control region for black-frame e2e contrast), and the reader's corpus in `tests/UmbracoSample.Domain.Tests/Media/corpus/` (`valid-*` at each boundary, plus a valid MP4 with HTML bytes inside `free`/`mdat` for V1 serving tests, and `invalid-*` over each limit, with audio, with location metadata `©xyz`, `loci` and `com.apple.quicktime.location.ISO6709` across ISO FullBox and QuickTime `meta`, with 90° rotated portrait dimensions, with `mdhd`/`tkhd` duration exceeding `mvhd`, with two video tracks, non-H.264, `stsd` with multiple entries, duplicate `moov`, fragmented, truncated, renamed HTML, leading HTML before `ftyp`, and hostile box sizes); run it and commit the generated files (ES-027)
- [x] T007 [P] Write `scripts/test/seed-video.test.mjs` verifying `scripts/seed-video.mjs` reproduces every committed seed video and corpus file byte for byte and keeps the seed files small (ES-005, research R4)
- [x] T008 [P] Write example, CsCheck property and corpus replay tests in `tests/UmbracoSample.Domain.Tests/Media/Mp4InspectionTests.cs` covering every boundary and refusal rule in data-model.md *Video limits*, *Inspection result* and *Refusal reason* (including location metadata `©xyz`, `loci` and `com.apple.quicktime.location.ISO6709` across `udta`/`meta` variants per A3, 90°/270° `tkhd` rotation, max of `mvhd`/`tkhd`/`mdhd` durations, `stsd.entry_count == 1`, single `moov`, `ftyp` at offset 0, `HasAudio` precedence over `MoreThanOneTrack`), hostile box-tree fuzzing (never throws, never allocates by declared size, bounds on bytes/boxes/depth), replaying `tests/UmbracoSample.Domain.Tests/Media/corpus/` (`valid-*` accepted, `invalid-*` refused), and asserting `Mp4Inspector` accepts both committed Flagship seed videos (`page-header-video.mp4` and `page-header-white.mp4`, proving US1 scenario 7 no-audio-track); wire corpus files as content copied to test output in `tests/UmbracoSample.Domain.Tests/UmbracoSample.Domain.Tests.csproj` (ES-001, ES-002, ES-007, ES-047)
- [x] T009 Implement `VideoLimits`, `VideoInspectionResult`, `VideoRefusalReason` and `Mp4Inspector` (`ReadOnlySpan<byte>`, no `System.IO`) in `src/UmbracoSample.Domain/Media/VideoLimits.cs`, `src/UmbracoSample.Domain/Media/VideoInspectionResult.cs` and `src/UmbracoSample.Domain/Media/Mp4Inspector.cs` per data-model.md *Video limits*, *Inspection result* and *Refusal reason* and research R5 (FR-015, FR-016, A3, ES-018, ES-021, ES-026, ES-047)
- [x] T010 Run `make mutation-domain` and strengthen `tests/UmbracoSample.Domain.Tests/Media/Mp4InspectionTests.cs` until `UmbracoSample.Domain` stays at or above the break threshold in `tests/UmbracoSample.Domain.Tests/stryker-config.json` (ES-002); confirm `tests/UmbracoSample.Domain.Tests/ArchitectureTests.cs` passes (ES-018)

**Checkpoint**: Seed videos, corpus and bounded domain MP4 reader are tested and passing. Upload and serving stories can start.

---

## Phase 3: User Story 4 - An editor adds a background video to a page header (Priority: P2 — PR 2)

**Goal**: Editors can upload a valid short, silent, landscape H.264 MP4 without location metadata to the media library; any file breaking a limit, carrying audio or location metadata, or failing parsing is refused before reaching `/media` with a message naming the limit; every extension ADR 0008 refuses today stays refused.

**Independent Test**: Upload a valid MP4 through the Management API and verify it creates a Video media item; upload a file violating each rule in contract "Upload" and a renamed HTML file, and verify each is refused with the limit named and leaves no file under `/media`. (US4 scenarios 4 and 5 — the `pageHeaderBlock.backgroundVideo` help text and back-office preview — land in PR 3 with T027, T028 and T057 once the field is added to the shared schema.)

### Spike and Tests for User Story 4

- [x] T011 [US4] Run spike R1 against Umbraco 17.9 (Upload Video value-editor validator, `MediaSavingNotification`, and checking whether temporary uploads are ever visitor-reachable) without committing spike code to `src/`; confirm which hook gives both a named-limit editor message and zero files reaching `/media` on refusal without pre-empting named limits with a generic `IFileStreamSecurityAnalyzer` refusal, and record the result in `specs/20261214-215738-page-header-background-video/research.md` (ES-008, research R1; stop for the owner if no hook satisfies both)
- [x] T012 [P] [US4] Extend `tests/UmbracoSample.Flagship.Tests/Security/UploadPolicyTests.cs` to cover both `src/UmbracoSample.Flagship/appsettings.json` and `src/UmbracoSample.MultiSite/appsettings.json` (data-model.md *Upload settings* `AllowedUploadedFileExtensions` and `DisallowedUploadedFileExtensions`): both allow `mp4`, both agree, and every extension refused by ADR 0008 stays refused (FR-014, SC-005)
- [x] T013 [P] [US4] Write unit tests in `tests/UmbracoSample.Flagship.Tests/Hosting/VideoUploadValidatorTests.cs` verifying each `VideoRefusalReason` maps to the named-limit message in `contracts/page-header-video.md` ("Upload"), refusal logs at Information with reason and media key only (never file name, ES-025, ES-030), reads stop past 4 MB plus one byte and on cancellation deadline (FR-016, ES-043), and (only if spike R1 adds a non-pre-empting stream analyzer) that it handles MP4 brands only and leaves AVIF/HEIF streams alone (research R1)
- [x] T014 [P] [US4] Write Management API upload integration tests in `tests/UmbracoSample.Integration.Tests/VideoUploadTests.cs` for US4 scenarios 1, 2, 3 and 6 plus A3 and FR-022: valid MP4 accepted; over 4 MB, over 20 s, over 1920 × 1080, audio track, location metadata, two tracks, non-H.264, WebM/MOV, renamed HTML, leading HTML before `ftyp`, and disallowed extensions refused with the expected named-limit message and zero files left under `/media`, plus confirming the upload check is active on MultiSite as well as Flagship (FR-014, FR-015, FR-016, FR-022, A3, SC-005)

### Implementation for User Story 4

- [x] T015 [US4] Implement the named-limit upload check (using the hook proven by spike R1, without a pre-empting `IFileStreamSecurityAnalyzer`), bounded stream read with time-limit cancellation (FR-016, ES-043), and shared composer registration in `src/UmbracoSample.Hosting/Media/VideoUploadMessages.cs`, `src/UmbracoSample.Hosting/Media/VideoUploadCheck.cs` and `src/UmbracoSample.Hosting/Media/VideoMediaComposer.cs`, ensuring both Flagship and MultiSite discover and run it (FR-015, FR-016, FR-022, A3, ES-025, ES-030, ES-034)
- [x] T016 [P] [US4] Add `mp4` to `Umbraco:CMS:Content.AllowedUploadedFileExtensions` (leaving `Umbraco:CMS:Content.DisallowedUploadedFileExtensions` unchanged) in `src/UmbracoSample.Flagship/appsettings.json` and `src/UmbracoSample.MultiSite/appsettings.json` per data-model.md *Upload settings* (`Umbraco:CMS:Content.AllowedUploadedFileExtensions`, `Umbraco:CMS:Content.DisallowedUploadedFileExtensions`) (FR-014, FR-022)
- [x] T017 [US4] Under `make schema`, narrow the built-in `Upload Video` data type (`70575fe7-9812-4396-bbe1-c81a76db71b5`) per data-model.md *Upload Video.fileExtensions* and commit the exported file in `src/UmbracoSample.Schema/uSync/Root/DataTypes/`; if `SchemaEvolutionPolicyTests` flags the narrowing, add a `Narrowing` declaration entry in `src/UmbracoSample.Schema/schema-declarations.json` and refresh `src/UmbracoSample.Schema/schema-surface.json` with `make schema-surface` (ADR 0025, ADR 0031, ES-014)

**Checkpoint**: User Story 4 works and is tested on its own; valid MP4s upload and invalid ones are refused with named limits before reaching `/media`.

---

## Phase 4: User Story 6 - Video uploads do not widen what the browser will run (Priority: P2 — PR 2)

**Goal**: Uploaded videos are served from the site's own origin as `video/mp4` with `X-Content-Type-Options: nosniff`, `Cross-Origin-Resource-Policy: same-site` (video only, A2), and byte-range support; CSP pins `media-src 'self'` with no allowlist escape hatch.

**Independent Test**: Unit tests pin `media-src 'self'` and `Cross-Origin-Resource-Policy: same-site` for video only; integration tests request a seeded video directly and with `Range: bytes=0-1023` and assert status, headers and bytes; `scripts/smoke.sh` checks single-range and multi-range responses on dev (Blob).

### Spike and Tests for User Story 6

- [x] T018 [US6] Run spike R2 on the local-disk media path (single range `bytes=0-1023` and multi-range request for threat model 0003 V4); record the local-disk findings in `specs/20261214-215738-page-header-background-video/research.md` (and update threat model 0003 V4 if multi-range needs a mitigation before PR 3; Blob range behaviour is checked on dev by the smoke test in T024)
- [x] T019 [P] [US6] Extend `tests/UmbracoSample.Flagship.Tests/Security/SecurityHeadersTests.cs` to pin `media-src 'self'` (no `data:`, `blob:`, or third-party origin; no `ResourceKind` maps to `media-src`) and to assert `Cross-Origin-Resource-Policy: same-site` is added inside `Response.OnStarting` when the response `Content-Type` is `video/*` (e.g., `video/mp4`) and omitted on image and HTML responses (FR-017, FR-018, A2)
- [x] T020 [P] [US6] Add seeded fixture video media items (`fixture-video` and `fixture-video-white` pointing at `/media/fixtures/page-header-video.mp4` and `/media/fixtures/page-header-white.mp4` per data-model.md *Fixtures*) in `src/UmbracoSample.Flagship/uSync/v17/Media/` so integration tests and the dev smoke test can request a seeded video in PR 2
- [x] T021 [P] [US6] Extend `tests/UmbracoSample.Integration.Tests/SecurityTests.cs` (or add `tests/UmbracoSample.Integration.Tests/VideoServingTests.cs`) and `tests/UmbracoSample.Integration.Tests/MultiSiteTests.cs` for US6 scenarios 1, 2 and 4 plus A2 and FR-022: `GET` on `/media/fixtures/page-header-video.mp4` (and on an uploaded valid MP4 carrying HTML bytes in `free`/`mdat`, threat model 0003 V1) returns 200 with `Content-Type: video/mp4`, `X-Content-Type-Options: nosniff`, `Cross-Origin-Resource-Policy: same-site` and `Accept-Ranges: bytes`; image responses do not send `Cross-Origin-Resource-Policy`; `Range: bytes=0-1023` returns 206 with `Content-Range` and 1,024 bytes; multi-range request matches spike R2's expectation; every site page on both Flagship and MultiSite sends `media-src 'self'` (FR-017, FR-018, FR-022, A2, SC-005)

### Implementation for User Story 6

- [x] T022 [US6] Add `media-src 'self'` to `SecurityHeaders.ContentSecurityPolicy` (with no `ResourceKind` mapping) and emit `Cross-Origin-Resource-Policy: same-site` from `SecurityHeaders.Apply` (invoked by `SecurityHeadersMiddleware` inside `Response.OnStarting`, after static-file/media middleware sets `Content-Type`) when the response `Content-Type` is `video/*` (leaving image and HTML responses unchanged) in `src/UmbracoSample.Security/SecurityHeaders.cs` and `src/UmbracoSample.Security/SecurityHeadersMiddleware.cs` (FR-017, FR-018, A2)
- [x] T023 [US6] Verify or configure byte-range serving on the media path in `src/UmbracoSample.Hosting/` if spike R2 shows either store needs configuration or multi-range bounding (FR-017, threat model 0003 V4)
- [x] T024 [P] [US6] Extend `scripts/smoke.sh` (and `scripts/test/smoke.test.mjs`) to request `Range: bytes=0-1023` and a multi-range `Range: bytes=0-63, 64-127` for `/media/fixtures/page-header-video.mp4` when Flagship seed media is present (guarded like `sample_image` so `sites-dev` skips it cleanly), asserting 206, `Content-Type: video/mp4`, `X-Content-Type-Options: nosniff`, `Cross-Origin-Resource-Policy: same-site`, and bounded multi-range response length, verifying the Azure Blob media path on dev (research R2, threat model 0003 V4, FR-017, A2)
- [x] T025 [P] [US6] Update `docs/engineering-conformance.yml` (DEV-007 compensating control updated per ADR 0039), `docs/threat-models/0002-azure-environment.md` (pointers from T7 and T9 to threat model 0003), `docs/seed-media.md` (document `scripts/seed-video.mjs` and the seed videos), and `docs/traceability.md` (extend TST-09, TST-10 and GOV-04 evidence) (FR-020, ES-037, ES-038)

**As built**, where it differs from the tasks above:

- T008's tests are in `Mp4InspectorTests.cs` and `Mp4CorpusTests.cs`, and T013's in `VideoUploadCheckTests.cs`, after the types they test.
- T011 and T015: the check stands in front of `ITemporaryFileService` (`VideoUploads.cs`), not on the data type (research R1).
- T017: ADR 0031's `SchemaEvolutionPolicyTests`, `schema-declarations.json` and `make schema-surface` are not built yet, so the narrowing needed no declaration.
- T023: local disk needed no configuration (research R2).
- T024: the smoke test asks for the sample video, because fixtures are not published to dev (research R2).
- T025: GOV-04 needed no change, because ADR 0039 was indexed with PR 1.
- For T053: an export of 600 frames at 29.97 frames a second lasts 20.02 seconds and is refused, so the editor's guide should say to stay under 20 seconds.

**Checkpoint**: PR 2 scope (US4 and US6) is complete and independently testable. After PR 2 merges and deploys to dev, confirm the dev smoke test passes R2 on Blob before starting PR 3.

---

## Phase 5: User Story 1 - A visitor sees the title over a quiet, looping video (Priority: P1 — PR 3) 🎯 MVP

**Goal**: On a page header with a title-on-image layout, usable image and usable video, the header image is the first paint, then after `load` the video plays muted and inline behind the tested overlay three times before returning to the image, with contrast proven over an all-white video frame in every theme.

**Independent Test**: Open `/fixture-page-header-video/`, `/fixture-page-header-video-white/` and `/fixture-page-header-video-title-only/` in each theme with no motion preference; verify image-first paint, muted inline playback with no audio track and no browser controls, 4.5:1 / 3:1 pixel contrast over the playing white video, zero layout shift, hidden from assistive technology, and automatic return to the header image after three plays.

### Spike, Schema and Tests for User Story 1

- [x] T026 [US1] Run spike R3 against the pinned e2e image (`e2e/Dockerfile`, `mcr.microsoft.com/playwright:v1.66.1-noble`) to determine which bundled browser (Chromium, WebKit or Firefox) reports `canPlayType('video/mp4; codecs="avc1.42E01E"')` and advances `currentTime` on `src/UmbracoSample.Flagship/SeedMedia/fixtures/page-header-video.mp4`; record the result in `specs/20261214-215738-page-header-background-video/research.md` (stop and propose a dependency in `docs/dependencies.md` under ES-015 if none plays it)
- [x] T027 [US1] Under `make schema`, add the `Video Media Picker` data type (`Umbraco.MediaPicker3`) per data-model.md *Video Media Picker* and add `pageHeaderBlock.backgroundVideo` (`bc98684b-8a7a-41d7-8d34-9028247c3c84`) per data-model.md *pageHeaderBlock.backgroundVideo* (including clean-file / no-location-metadata help text); commit the exported files under `src/UmbracoSample.Schema/uSync/Root/` and refresh `src/UmbracoSample.Schema/schema-surface.json` with `make schema-surface` (FR-014, FR-022, US4 scenario 4, ADR 0025, CMP-04)
- [x] T028 [P] [US1] Add contract tests in `tests/UmbracoSample.Flagship.Tests/Components/ContentComponentContractTests.cs` for usable video on `ImageStart` and `ImageCentred` layouts (`PageHeaderModel.Video` populated, `PageHeaderSetAside` none) and for the schema help text naming the constants in `VideoLimits` (data-model.md *Component model*, *Video limits*, FR-001, FR-015)
- [x] T029 [P] [US1] Extend `tests/Shared/ResourceReferences.cs` (and `tests/UmbracoSample.Flagship.Tests/Security/ResourceReferencesTests.cs`) so `<video src>` is checked against `media-src` specifically, and add fixture rendering and CSP resource-reference integration tests in `tests/UmbracoSample.Integration.Tests/ContentComponentFixtureTests.cs` and `tests/UmbracoSample.Integration.Tests/SecurityTests.cs` verifying the markup order and attributes of `contracts/page-header-video.md` ("Markup") (`muted`, `playsinline`, `preload="none"`, `aria-hidden="true"`, `hidden`, no `autoplay`/`loop`/`controls`/`poster`, no inline script/style, video source allowed by `media-src 'self'`) (FR-001, FR-002, FR-003, FR-006, US6 scenario 3)
- [x] T030 [P] [US1] Write Playwright journeys and pixel contrast checks in `e2e/tests/page-header-video.spec.mjs` (using the browser proven by spike R3) and register the video fixtures in `e2e/tests/pages.mjs` and `e2e/tests/fixtures.mjs` for US1 scenarios 1 to 8: assert via `PerformanceObserver` (`largest-contentful-paint`) that the LCP element is the header `<img>` (SC-004), video plays muted and inline with no controls and same bounding box as image, 4.5:1 text contrast over playing `page-header-white.mp4` (`fixture-page-header-video-white`) and 3:1 title-only contrast (`fixture-page-header-video-title-only`) in every theme (SC-001), `aria-hidden="true"` and single `h1`, zero CLS, and automatic stop + return to header image after three plays within 60 s (SC-007)

### Implementation for User Story 1

- [x] T031 [US1] Extend `PageHeaderModel`, `PageHeaderSetAside` and `PageHeaderModel.Create` in `src/UmbracoSample.Components/ComponentModels.cs` and `src/UmbracoSample.Components/ComponentMapper.cs` per data-model.md *PageHeaderModel.Video*, *PageHeaderSetAside.Video*, *PageHeaderModel.Create*, *umbracoMediaVideo.umbracoExtension* and *umbracoMediaVideo.umbracoBytes* (reading stored properties without opening the file, research R6; FR-001, FR-022)
- [x] T032 [US1] Render the `<video>` element and initial hidden pause/play `<button type="button">` in `src/UmbracoSample.Views/Views/Partials/Components/PageHeader.cshtml` in the exact order and attributes of `contracts/page-header-video.md` ("Markup"), with zero inline style, script or event handlers (FR-002, FR-003, FR-006, FR-010, A1)
- [x] T033 [P] [US1] Style the background video layer behind the `::before` overlay (filling the image box with `object-fit: cover` and moving nothing on show/hide, and hidden in print so print output shows the header image) in `frontend/src/components/page-header.css` and `frontend/src/print.css` (FR-003, FR-007, FR-008)
- [x] T034 [P] [US1] Implement `frontend/src/page-header-video.js` (imported by `frontend/src/site.js`, enhancing `[data-page-header-video]`, research R9) for after-`load` playback, revealing video on `playing`, counting three plays on `ended` then hiding the video and offering replay (FR-003, FR-004, FR-007, FR-013, FR-024); verify gzipped module size stays within the existing 3 KB budget (`make frontend`)
- [x] T035 [US1] Create the three Flagship fixture pages (`fixture-page-header-video`, `fixture-page-header-video-white`, `fixture-page-header-video-title-only`) per data-model.md *Fixtures* in `src/UmbracoSample.Flagship/uSync/v17/Content/` and register them in `tests/Shared/PageComponents.cs` (and `scripts/test/e2e-fixtures.test.mjs` / `ComponentFixtureCoverageTests.cs` as required)

**Checkpoint**: User Story 1 works and is tested on its own in every theme.

---

## Phase 6: User Story 2 - A visitor pauses the video and plays it again (Priority: P1 — PR 3)

**Goal**: A visible native button lets pointer, keyboard and screen-reader users pause and resume the video (and restart a fresh 3-play run after it stops), with label-only accessible name (amendment A1), contrast-tested solid pill in every theme and forced colours, no overlap at 320 px or 200% zoom, no browser storage, and graceful degradation without script.

**Independent Test**: Tab to the control on `/fixture-page-header-video/`, operate it with Enter, Space and click, assert accessible name (`"Pause background video"` / `"Play background video"`, no `aria-pressed`), focus ring, 24 × 24 CSS px size, contrast in every theme, no overlap at 320 px / 200% zoom, zero cookies/storage written, no-script hides control and requests no video, and axe passes both playing and paused.

### Tests for User Story 2

- [x] T036 [P] [US2] Extend `frontend/test/tokens.test.mjs` (`compositePairs`) to test the control's solid inverse pill (`color.inverse` / `color.on-inverse`), its `color.on-inverse` ring against `scrim.text`, `scrim.title` and an un-overlaid white frame, and `color.focus-inverse` at 3:1 in every theme (FR-011, research R8)
- [x] T037 [P] [US2] Write Node unit tests in `frontend/test/page-header-video.test.mjs` for the control's state transitions: pause stops on current frame and switches label to `"Play background video"` with no `aria-pressed` (A1), resume continues the remaining plays of the current run, replay after the third play starts a fresh run of three, rejected `play()` leaves image and offers play, and nothing is written to `document.cookie`, `localStorage` or `sessionStorage` (FR-010, FR-012, FR-013, A1)
- [x] T038 [P] [US2] Add Playwright tests in `e2e/tests/page-header-video.spec.mjs` (and cover the fixture in `e2e/tests/accessibility.spec.mjs` and `e2e/tests/reflow.spec.mjs`) for US2 scenarios 1 to 8 plus A1: tab order after banner text/link, visible focus ring, Enter/Space/click pause and resume (SC-002), accessible name switches without `aria-pressed`, control contrast over the white video (`fixture-page-header-video-white`) and the `#000000` control region of `fixture-page-header-video` (complementing all-frame token proof in T036), >= 24 × 24 CSS px and zero overlap with text at 320 px, phone and 200% zoom, forced-colours visibility, pause not persisted across navigation, no-script leaves control hidden and makes zero video requests, replay after 3 plays runs 3 more times, and axe scans pass both playing and paused (FR-010, FR-011, FR-012, FR-013, A1, SC-002)

### Implementation for User Story 2

- [x] T039 [P] [US2] Style the control pill (`color.inverse`, `color.on-inverse`, ring, `color.focus-inverse`, >= 24 × 24 CSS px, positioned clear of banner text at 320 px and 200% zoom, and preserving system colours in forced-colours mode without `forced-color-adjust: none`) and its `aria-hidden="true"` icon in `frontend/src/components/page-header.css` and `src/UmbracoSample.Views/Views/Partials/Components/PageHeader.cshtml` (FR-010, FR-011, research R8)
- [x] T040 [US2] Complete pause/play toggle, label-only accessible name switching (`"Pause background video"` / `"Play background video"`, no `aria-pressed`, A1), play-count preservation across pause/resume, fresh 3-play run after automatic stop, autoplay-rejection handling, and showing the control before calling `play()` in `frontend/src/page-header-video.js` (FR-004, FR-010, FR-012, FR-013, A1, research R9)

**Checkpoint**: User Stories 1 and 2 work and are tested on their own.

---

## Phase 7: User Story 3 - A visitor who asks for reduced motion sees a still header (Priority: P1 — PR 3)

**Goal**: Under `prefers-reduced-motion: reduce`, the header image shows, zero video bytes are requested unless the visitor activates play, and enabling reduced motion while playing pauses the video immediately.

**Independent Test**: Load `/fixture-page-header-video/` with `reducedMotion: 'reduce'`; assert zero requests to `.mp4`, header image visible, control visible with `"Play background video"`, activating it plays the video, and toggling reduced motion on while playing pauses it.

### Tests for User Story 3

- [x] T041 [P] [US3] Add reduced-motion unit tests in `frontend/test/page-header-video.test.mjs` covering initial `prefers-reduced-motion: reduce` (no `play()`, control offers play) and live `MediaQueryList` `change` event pausing an active video (FR-005, research R9)
- [x] T042 [P] [US3] Add Playwright reduced-motion tests in `e2e/tests/page-header-video.spec.mjs` for US3 scenarios 1 to 3: emulated `reducedMotion: 'reduce'` makes zero requests for `.mp4` (SC-003), shows the image and `"Play background video"`, operating the control plays the video, and toggling reduced motion on mid-playback pauses it and switches the label to `"Play background video"` (FR-005, SC-003)

### Implementation for User Story 3

- [x] T043 [US3] Implement the `matchMedia('(prefers-reduced-motion: reduce)')` check on `load` (showing the `"Play background video"` control without requesting or playing the video) and the live `change` listener that pauses an active video in `frontend/src/page-header-video.js` (FR-005, research R9)

**Checkpoint**: User Stories 1, 2 and 3 all work and are tested on their own.

---

## Phase 8: User Story 5 - A page header with a video that cannot be used still renders sensibly (Priority: P2 — PR 3)

**Goal**: Every invalid or unusable combination of layout, image, video item, stored file metadata, hidden title, or browser playback error degrades cleanly to the stated page header and logs one key-only warning with never any content or file name.

**Independent Test**: Contract tests assert every row of data-model.md *States the page header can be in*; integration tests create each fallback case through the back office and verify rendered HTML and key-only warning logs; Playwright verifies decode/download error hides video and control with no visible error.

### Tests for User Story 5

- [x] T044 [P] [US5] Extend `tests/UmbracoSample.Flagship.Tests/Components/ContentComponentContractTests.cs` and `tests/UmbracoSample.Flagship.Tests/Components/PublishedBlockSourceTests.cs` for every row of data-model.md *States the page header can be in* (panel + video, title-on-image + missing/no-alt image + video, deleted/trashed/missing-URL video, non-`mp4` video, over-4 MB video, hidden title + video with no overlay), asserting exact `PageHeaderSetAside` flags and key-only warning logs naming block key, page key and `backgroundVideo` alias, never file name or title (FR-001, FR-021, SC-006, ES-025)
- [x] T045 [P] [US5] Extend `tests/UmbracoSample.Integration.Tests/PageHeaderFallbackTests.cs` to create pages through the Management API for US5 scenarios 1, 2, 3, 4, 6 and 7, asserting rendered header markup and that exactly one Warning per set-aside video is logged with block key, page key and `backgroundVideo` only (FR-021, SC-006, ES-025, ES-030)
- [x] T046 [P] [US5] Add Playwright failure and hidden-title tests in `e2e/tests/page-header-video.spec.mjs` for US5 scenarios 5 and 6: aborting or corrupting the video request keeps the header image, hides the video and control and shows no error; hidden-title + video keeps one visually hidden `h1`, draws no overlay, and shows the control on its own solid pill (FR-002, FR-021, ES-034)

### Implementation for User Story 5

- [x] T047 [US5] Implement render-time checks on data-model.md *umbracoMediaVideo.umbracoExtension* and *umbracoMediaVideo.umbracoBytes* against data-model.md *Video limits* and handle data-model.md *PageHeaderSetAside.Video* in `src/UmbracoSample.Components/ComponentMapper.cs` and `src/UmbracoSample.Components/PublishedBlockSource.cs`, logging one Warning with block key, page key and `backgroundVideo` alias only (data-model.md *States the page header can be in*, research R6; FR-001, FR-021, ES-025, ES-030, ES-034)
- [x] T048 [US5] Handle video `error` events in `frontend/src/page-header-video.js` by hiding both the `<video>` and the control so the header image remains with no visible error, and confirm hidden-title-without-overlay styling keeps the control pill visible in `frontend/src/components/page-header.css` (FR-002, FR-021, research R8, R9)

**Checkpoint**: All fallback and warning cases work and are tested on their own.

---

## Phase 9: User Story 7 - The video does not slow the first view of the page (Priority: P3 — PR 3)

**Goal**: The header image remains LCP within the existing 2.5 s warning, zero video bytes are requested before `load` or under save-data, and Lighthouse enforces a dedicated 4 MB media budget on the video fixture while keeping every other resource budget unchanged.

**Independent Test**: Playwright confirms no `.mp4` request before `load` and zero `.mp4` requests when `navigator.connection.saveData` is true (control offers play); `make lighthouse` passes on `/fixture-page-header-video/` with LCP on the image and `resource-summary:media:size` <= 4,194,304 bytes.

### Tests for User Story 7

- [x] T049 [P] [US7] Add unit tests in `frontend/test/page-header-video.test.mjs` for `navigator.connection.saveData === true` (no `play()`, control offers play) and deferring playback until the `load` event (FR-004, FR-025, research R9)
- [x] T050 [P] [US7] Add Playwright tests in `e2e/tests/page-header-video.spec.mjs` for US7 scenarios 1, 2 and 4: assert via `PerformanceObserver` (`largest-contentful-paint`) that the LCP element is the header `<img>`, intercept network requests to verify zero `.mp4` requests fire before `load` (SC-004), and use an init script setting `navigator.connection.saveData = true` (research R11) to verify zero `.mp4` requests, header image shown, and control offering play (SC-003); include `/fixture-page-header-video/` in `e2e/tests/layout-stability.spec.mjs`
- [x] T051 [US7] Add `/fixture-page-header-video/` to `e2e/lighthouserc.cjs` with `resource-summary:media:size` <= 4,194,304 bytes, `total-byte-weight` <= 400 KB + 4 MB for that URL only, and all other per-type budgets, LCP warning and CLS budget unchanged (FR-023, FR-025, SC-004, research R10)

### Implementation for User Story 7

- [x] T052 [US7] Implement the `navigator.connection?.saveData === true` check (behaving like reduced motion: no request on load, control offers play) and verify `load`-event deferral in `frontend/src/page-header-video.js` (FR-004, FR-025, research R9)

**Checkpoint**: All seven user stories (US1 to US7) work and are tested independently.

---

**As built** (PR 3), where it differs from the tasks above:

- T027: there is still no `make schema-surface` or `schema-surface.json` (see T017).
- T029: `ResourceReferences.cs` already checked `<video src>` against `media-src`; only tests were added.
- T030 and T038: the helpers that read painted colours moved out of `page-header.spec.mjs` into `e2e/tests/banner.mjs`, which three specs share. `e2e/tests/fixtures.mjs` needed no change.
- T035: `scripts/test/e2e-fixtures.test.mjs` and `ComponentFixtureCoverageTests.cs` needed no change. The sample site's `/sustainability/` got a video too, because fixtures are not published to dev and T057 needs a page a phone can open.
- T045: the size that a media item records always comes from its file, so the oversize case grows the stored file and saves the item again. A stored file that is not an MP4 is a contract test only (T044).
- T046: no fixture has a hidden title with a video, so the browser test hides the title-only fixture's title; `PageHeaderFallbackTests` makes the real page.
- T057: a phone can open the feature only on dev, which PR 3's merge deploys, so the owner's checks on a real iPhone and with a screen reader come after the merge, on the sample site's `/sustainability/`. Until they are recorded, DEV-008 stands and names them; a problem they find is a fix of its own. The upload part of the quickstart's check 4 is `VideoUploadTests`, and its preview part is in `PageHeaderFallbackTests`.

---

## Phase 10: Polish (Evidence and Handoff — PR 2 and PR 3)

**Purpose**: Lasting documentation, visual baselines, full verification and definition of done (ES-037). Run T056 and T058 at the end of PR 2 for its scope, and T053 to T059 at the end of PR 3.

- [x] T053 [P] Update `docs/components/page-header.md` (background video field, markup/classes/data attributes, control pill, fallbacks, fixtures and tests) and `docs/editors.md` (uploading video, limits, decorative/silent/non-flashing guidance, matching the image, clean export without location metadata) (PR 3; ARC-02, CMP-04)
- [x] T054 [P] Update `docs/accessibility-manual-check.md` to add `/fixture-page-header-video/` and the pause/play control screen-reader check, and update `docs/traceability.md` for all touched framework IDs (`ARC-01`, `ARC-02`, `ARC-03`, `ARC-05`, `TST-03`, `TST-05`, `TST-09` to `TST-14`, `CMP-01`, `CMP-02`, `CMP-04`, `GOV-04`) (PR 3; ES-036, ES-037)
- [x] T055 Add visual baseline checks for `/fixture-page-header-video/` (paused on first frame and under reduced motion, across all four themes, research R11) in `e2e/tests/visual.spec.mjs` and generate/inspect the baselines with `make e2e-update-snapshots`, explaining each new baseline in PR 3 (TST-11)
- [x] T056 Run `make validate`, `make test-integration`, and (in PR 3) `make e2e` and `make lighthouse` against this checkout's stack (`make run ISOLATED=1`), verifying every check passes (ES-037)
- [ ] T057 Complete the manual checks in `specs/20261214-215738-page-header-background-video/quickstart.md` (iPhone Safari inline playback and Low Power Mode, screen reader on the control, back-office upload acceptance/refusal and preview) before closing PR 3 (ES-036)
- [ ] T058 Open each pull request (PR 2 and PR 3) linking `specs/20261214-215738-page-header-background-video/spec.md`, listing all touched ES clauses and framework IDs with evidence, and obtain an independent review in a separate agent context resolving every finding (ES-028, ES-037)
- [x] T059 Set `Status` to `Implemented` with the pull request numbers in `specs/20261214-215738-page-header-background-video/spec.md` in PR 3 only (the pull request that completes the feature)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (Setup — PR 1 / PR #213)**: Complete (owner approved spec on 2026-12-18 and accepted D1 to D3 and A1 to A3 on 2026-12-22).
- **Phase 2 (Foundational — PR 2)**: Depends on Phase 1. Blocks US4, US6 and all PR 3 stories.
- **Phase 3 (US4 — PR 2)** and **Phase 4 (US6 — PR 2)**: Depend on Phase 2. US4's `mp4` upload allowlist and US6's serving headers/ranges ship together in PR 2; both must land before PR 3 because PR 3's fixtures need uploaded video allowed and served.
- **Phase 5 (US1 — PR 3 🎯 MVP)**: Depends on PR 2 (US4 and US6) and spike R3; establishes the shared schema (`backgroundVideo`, `Video Media Picker`), model, view, CSS and video module that US2, US3, US5 and US7 extend.
- **Phase 6 (US2 — PR 3)**, **Phase 7 (US3 — PR 3)**, **Phase 8 (US5 — PR 3)** and **Phase 9 (US7 — PR 3)**: Depend on Phase 5 (US1); once US1's model, view and module scaffold exist, their test tasks can run in parallel.
- **Phase 10 (Polish)**: Applies to PR 2 (T056, T058) and PR 3 (T053 to T059).

### Within Each User Story

- Spikes (R1, R2, R3) run first in the pull request that needs them, stay out of `src/`, and record their result in `research.md` before implementation starts (ES-008).
- Tests are written with the story; domain and policy work is test-first (ES-008).
- Schema changes run sequentially under `make schema` before models, views and fixtures.
- A story is complete with its tests green before handoff.

### Parallel Opportunities

- **Phase 2**: T007 (`seed-video.test.mjs`) and T008 (`Mp4InspectionTests.cs`) can run in parallel after T006 generates the corpus.
- **Phase 3 (US4)**: T012 (`UploadPolicyTests.cs`), T013 (`VideoUploadValidatorTests.cs`) and T014 (`VideoUploadTests.cs`) touch different test files and can run in parallel after spike R1 (T011); T016 (`appsettings.json`) can run in parallel with T015.
- **Phase 4 (US6)**: T019 (`SecurityHeadersTests.cs`), T020 (seed media uSync items) and T021 (`VideoServingTests.cs`) can run in parallel after spike R2 (T018); T024 (`smoke.sh`) and T025 (docs) can run in parallel with T022.
- **Phase 5 (US1)**: T028, T029 and T030 can run in parallel after schema T027; T033 (CSS) and T034 (JS) can run in parallel after T032 (view).
- **Phases 6 to 9 (US2, US3, US5, US7)**: All `[P]` test tasks touch separate files or sections; T036 (`tokens.test.mjs`), T037 (`page-header-video.test.mjs`), T044 (`ContentComponentContractTests.cs`), T045 (`PageHeaderFallbackTests.cs`) can run in parallel.
- **Phase 10 (Polish)**: T053 and T054 edit separate documentation files and can run in parallel.

---

## Implementation Strategy

1. **PR 1 (PR #213, complete once merged)**: Decisions recorded, `tasks.md` written and checked with `/speckit-analyze`.
2. **PR 2 (Upload and serving — Phase 2, US4, US6)**: Run spikes R1 and R2 first; ship the seed video script, bounded domain reader with mutation/property/corpus tests, upload check (without pre-empting named limits), both hosts' `mp4` allowlist, Upload Video narrowing, `media-src 'self'`, `Cross-Origin-Resource-Policy: same-site` on video, range tests, dev smoke test and DEV-007 / threat model 0002 / seed-media docs. After merge, verify the dev smoke test confirms R2 on Azure Blob.
3. **PR 3 (Page header video — US1 🎯 MVP, US2, US3, US5, US7, Polish)**: Run spike R3 first; ship US1 (schema, model, view, CSS, module, fixtures, contrast), then US2 (label-only control, keyboard/reflow/axe), US3 (reduced motion), US5 (fallbacks and key-only warnings) and US7 (save-data and Lighthouse budgets), plus docs, visual baselines, manual quickstart checks and setting `spec.md` to `Implemented`.

---

## Notes

- `[P]` tasks touch different files and have no dependency on incomplete tasks.
- `[Story]` labels map every user-story task to US1 to US7 for traceability.
- A task that cannot meet a standard or framework rule stops immediately: record the ledger entry and ask the owner (constitution, principle III).
- Never edit `src/UmbracoSample.Schema/uSync/Root/` by hand: make schema changes under `make schema` and commit the exported files (ADR 0025).
