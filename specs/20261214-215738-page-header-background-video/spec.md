# Feature Specification: Page header background video

**Feature Directory**: `specs/20261214-215738-page-header-background-video`

**Created**: 2026-12-14

**Status**: Implemented

**Implemented in**: [PR #290](https://github.com/JDetmar/umbraco-sample/pull/290), [PR #293](https://github.com/JDetmar/umbraco-sample/pull/293)

<!--
  Status is one of: Draft, Approved, Implemented.
  The owner approves a spec before implementation starts (CLAUDE.md, "Spec-driven features").
  On approval, record it under "Owner approval" at the end and set the status to Approved.
-->

**Input**: User description: "A page header background video, built on the title-on-image page header of PR #182. A real site needs a page header over a looping background video. Its current implementation is a bare autoplaying, muted, looping video of 24.6 MB with no poster, no inline playback on phones, no pause control, no reduced-motion handling and a 20% black overlay that fails contrast on bright frames, where this repository needs at least 54%. The spec must settle uploads and security (ADR 0008 blocks video uploads; a new ADR, the threat model and the content security policy's media-src), WCAG 2.2.2 Pause, Stop, Hide (a visible pause control a keyboard and a screen reader can operate), reduced motion (no autoplay under prefers-reduced-motion), poster and fallback (the header image is the poster, so the title-on-image layout loads first and shows when the video cannot play; the effect on LCP and the Lighthouse budgets), video properties (muted, no audio track, plays inline, limits on size, length and format), the overlay (it covers the video, and the existing contrast tests carry over), and fallbacks and warnings that follow #182."

**Tests**: Requested for every user story (constitution, principle IV).

## Background

PR #182 (not merged when this spec was written) gives the page header two title-on-image layouts, start and centred.
The text sits on a photograph under an overlay whose strength comes from theme tokens, and a test proves the text's contrast in every theme over any photograph from black to white: 4.5:1 for the eyebrow, intro and link under the stronger overlay (54% black in the four themes), and 3:1 for a title alone under the lighter one (42%).
It adds an optional intro, a hidden-title option, and fallbacks that render something sensible and log a warning naming the block, the page and the field, never content.
Its component page already sets three conditions for a video: the overlay covers the video as well as the image, and the play button keeps its own solid pill in the tested inverse colour pair, sits clear of the text, and comes after the text in reading and focus order.

A real site built on this repository needs its page header over a looping background video.
Its current implementation shows what this feature must do better:

| Today on that site | This feature |
|---|---|
| 24.6 MB, downloaded by every visitor | A size limit, and no download before the page has loaded or for a visitor who asks for reduced motion |
| No poster | The header image is shown first and stays as the fallback |
| No inline playback | Plays inline on phones, never full screen |
| No pause control | A visible pause and play control (WCAG 2.2.2) |
| Loops for as long as the page is open | Plays three times, then shows the header image again |
| Plays under reduced motion | Never starts by itself under reduced motion |
| 20% black overlay | The theme's tested overlay, at least 54% black with text beside the title |

Allowing editors to upload video reverses part of ADR 0008, which limits uploads to images and PDF because media is served from the site's own origin, which the content security policy trusts.
That limit is also a compensating control of ledger gap DEV-007 (rich text is not sanitized).
So this feature changes a trust boundary and the external input the site accepts, and needs a new ADR (ES-019) and a threat model before implementation (ES-023).

## Clarifications

### Session 2026-12-15

- Q: How should video files reach the site, given that ADR 0008 blocks video uploads because uploaded media is served from the site's own origin? → A: Editors upload video to the media library; the site checks each file's contents at upload and serves it from its own origin.
  A new ADR supersedes ADR 0008's upload consequence, a new threat model 0003 covers editor uploads and media served from the site, the policy gains an explicit media rule naming only the site, and the ledger's DEV-007 entry is updated.
- Q: Which video formats and limits should the site accept, and is a file that breaks a limit refused at upload? → A: MP4 (H.264) only, at most 4 MB, 20 seconds and 1920 × 1080, with no audio track; the site checks each at upload and refuses a file that breaks one with a message naming the limit, and at render sets aside a stored file that fails size or format, with a warning.
- Q: Are the limits configurable? → A: No.
  They are fixed in shared code, the same for both hosts, and changed only by pull request; a per-host setting under a ceiling the code enforces is added only when a real site needs other numbers.
- Q: How do the video's bytes count against the Lighthouse budgets, and do phones or visitors who ask to save data get the video? → A: The video gets its own budget, equal to the 4 MB limit, on pages with a video; every other resource keeps the existing budgets.
  Phones get the video; a visitor whose browser asks to save data gets the image, and the control offers to play.
- Q: When a visitor pauses the background video, how long is the choice remembered? → A: It is not remembered.
  The site stores nothing in the visitor's browser, so there is no cookie or storage entry to declare in a consent tool; each page with a video starts as if the visitor had never paused, and WCAG 2.2.2 is met by the control on each page.
- Q: Should the background video loop until the visitor pauses it, or stop by itself after a while? → A: It plays through three times, at most 60 seconds given the 20-second limit, then stops and shows the header image again; the control then offers to play, and playing starts a new run of three.

### Amendments after approval, 2026-12-22

The owner approved these amendments on 2026-12-22 ([PR #213](https://github.com/JDetmar/umbraco-sample/pull/213)), together with ADR 0039 and threat model 0003 (decisions D1 to D3):

- **A1** (User Story 2, scenarios 2 and 3; FR-010): the pause and play control changes its accessible name alone (`"Pause background video"` / `"Play background video"`), with no `aria-pressed` state, following the WAI-ARIA Authoring Practices so a screen reader never announces a contradiction (research R7).
- **A2** (User Story 6; FR-017; threat model 0003, D2): responses for uploaded videos send `Cross-Origin-Resource-Policy: same-site`, stopping other sites' pages from embedding or hotlinking the video; image responses stay unchanged.
- **A3** (User Story 4, scenario 2; FR-015; threat model 0003, D3): an MP4 carrying location metadata (`©xyz`, `loci`, or QuickTime `com.apple.quicktime.location.ISO6709`) is refused at upload, with a message naming the reason.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A visitor sees the title over a quiet, looping video (Priority: P1)

A visitor opens an interior page whose header has a title-on-image layout, an image and a video.
They see the header image at once, then the video takes its place and plays silently three times behind the overlay and the text, inline in the page on every device, before the image returns.

**Why this priority**: It is the feature a real site needs, and every other story protects it.

**Independent Test**: Open the video fixture page in each theme with no motion preference and check the image is the first paint, the video then plays muted and inline three times before the image returns, and the text keeps the tested contrast over an all-white video frame.

**Acceptance Scenarios**:

1. **Given** a page header with a title-on-image layout, a usable image and a usable video, **When** a visitor with no reduced-motion preference opens the page, **Then** the header image is the largest contentful paint, and after the page has loaded the video plays muted and inline, filling the same box as the image.
2. **Given** the video is playing, **When** the banner holds the eyebrow, the intro or the link, **Then** in every theme the colour painted between the video and the text is the same overlay as over the image, and the text over an all-white video frame reaches at least 4.5:1.
3. **Given** the video is playing and the title is the only text, **When** the page is checked in every theme, **Then** the title over an all-white video frame reaches at least 3:1.
4. **Given** a phone-sized viewport in a mobile browser, **When** the video starts, **Then** it plays inside the banner and does not open full screen or show the browser's own video controls.
5. **Given** the video is playing, **When** a screen reader reads the page, **Then** it does not announce the video, the page still has exactly one top-level heading, and the header image's alt text is read as it is without a video.
6. **Given** the page is loading, **When** the video replaces the image, **Then** nothing on the page moves: the banner keeps its size and the layout-shift budget is unchanged.
7. **Given** any page with a background video, **When** the delivered video is inspected, **Then** it has no audio track.
8. **Given** the video is playing and nobody operates the control, **When** it reaches the end of its third play, **Then** it stops, the header image is shown again in the same box, and the control's accessible name offers to play the background video.

---

### User Story 2 - A visitor pauses the video and plays it again (Priority: P1)

A visitor who finds the motion distracting pauses it with a visible control, using a pointer, a keyboard or a screen reader, and can start it again the same way.

**Why this priority**: WCAG 2.2.2 (Level A) requires a way to pause moving content that starts by itself, lasts more than five seconds and sits beside other content; without it the feature fails ES-035.

**Independent Test**: On the video fixture page, tab to the control, operate it with Enter and with Space, and check the video's state, the control's accessible name and state, its focus ring and its contrast in every theme; run axe with the video playing and paused.

**Acceptance Scenarios**:

1. **Given** the video is playing, **When** a keyboard user tabs through the banner, **Then** the control is reached after the banner's text and link, has a visible focus indicator, and its accessible name says it pauses the background video.
2. **Given** focus is on the control, **When** the user presses Enter or Space, or clicks or taps it, **Then** the video stops on its current frame, and the control's accessible name and pressed state change so a screen reader announces that the video is paused.
3. **Given** the video is paused, **When** the user operates the control again, **Then** the video plays from where it stopped, and the control's name and state change back.
4. **Given** every theme, **When** the control is shown over an all-white and an all-black video frame, **Then** its label or icon reaches at least 4.5:1 against its own solid background, its edge or background reaches at least 3:1 against the overlay, and its focus indicator reaches at least 3:1.
5. **Given** a 320 px wide viewport, a phone and 200% zoom, **When** the banner holds the longest fixture text, **Then** the control does not overlap any text, stays inside the banner, and is at least 24 by 24 CSS pixels.
6. **Given** a visitor paused the video, **When** they open another page with a background video, **Then** that page's video plays as if they had never paused (FR-012), and they can pause it there with the same control.
7. **Given** the browser does not run the site's script, **When** the page loads, **Then** the video does not start, no control is shown, and the visitor sees the title on the image.
8. **Given** the video has stopped after its third play, **When** the visitor operates the control, **Then** the video plays from the start three more times and then stops again as in User Story 1; a visitor who paused and resumes during a run continues that run.

---

### User Story 3 - A visitor who asks for reduced motion sees a still header (Priority: P1)

A visitor whose system asks for reduced motion gets the header image, never an autoplaying video, and does not download the video unless they choose to play it.

**Why this priority**: The repository already keeps every animation behind the reduced-motion preference (`docs/themes.md`, "Motion"); a video that ignored it would be the one exception, and motion can make some visitors unwell (WCAG 2.3.3, advisory, and ES-035).

**Independent Test**: Open the video fixture page with reduced motion emulated and check that no video plays, no video bytes are requested, and the control offers to play it.

**Acceptance Scenarios**:

1. **Given** a visitor with reduced motion, **When** they open a page with a background video, **Then** the video does not start, the header image is shown, and no request for the video file is made.
2. **Given** a visitor with reduced motion, **When** the page has loaded, **Then** the control is shown with an accessible name that offers to play the background video, and operating it plays the video as in User Story 2.
3. **Given** the video is playing, **When** the visitor turns reduced motion on without reloading, **Then** the video pauses and the control shows the paused state.

---

### User Story 4 - An editor adds a background video to a page header (Priority: P2)

An editor uploads a short, silent video to the media library and picks it on a page header that already has a title-on-image layout and an image.
Help text tells them what the video is for, what limits it must meet, and that it is decorative.

**Why this priority**: Editors build pages, not developers (ARC-01); without a safe upload path the feature can only be shown with seed content.

**Independent Test**: In the back office, upload a video within the limits and pick it on a page header; then try each kind of file outside the limits and check each is refused with a message naming the limit.

**Acceptance Scenarios**:

1. **Given** a video within the limits, **When** an editor uploads it to the media library, **Then** it is accepted as a video media item.
2. **Given** an MP4 over 4 MB, over 20 seconds, over 1920 × 1080, with an audio track, or in another format such as WebM or MOV, **When** an editor uploads it, **Then** it is refused, and the message names the limit it breaks.
3. **Given** a file with a video's extension whose contents are not a video of the allowed format, **When** an editor uploads it, **Then** it is refused.
4. **Given** a page header block, **When** an editor opens it, **Then** the video field says that the video shows only with a title-on-image layout and an image, that the image is shown first and whenever the video cannot play, that the video must carry no information a visitor needs and no flashing, and states the limits.
5. **Given** an editor picks a video, **When** they open the preview, **Then** the page renders with the video as a visitor would see it.
6. **Given** a file with any extension ADR 0008 refuses today (script, markup, SVG, stylesheet, server code, executables, text), **When** an editor uploads it, **Then** it is still refused.

---

### User Story 5 - A page header with a video that cannot be used still renders sensibly (Priority: P2)

Whatever the editor chooses, the visitor sees a working page header, and an operator can find out from the logs what was set aside and why.

**Why this priority**: Follows the fallback pattern of #182 (ES-034: visible, diagnosable degradation).

**Independent Test**: Contract tests for each combination of layout, image and video, and integration tests that read the warnings from the fixture pages.

**Acceptance Scenarios**:

1. **Given** a video on the panel layout, **When** the page renders, **Then** the panel shows without the video, and a warning names the block, the page and the video field.
2. **Given** a video on a title-on-image layout with no image, or with an image that has no alt text, **When** the page renders, **Then** the panel shows without the video (the existing layout fallback), and a warning names the video field as well as the existing warnings.
3. **Given** a video that has been deleted, trashed, or whose file is missing, **When** the page renders, **Then** the title on the image shows without a video or a control, and a warning names the video field.
4. **Given** a video item over 4 MB or not an MP4 (for example one stored before the limits existed), **When** the page renders, **Then** the title on the image shows without a video, and a warning names the video field.
5. **Given** the browser cannot play the video or the download fails, **When** the page is open, **Then** the header image stays, the control is hidden, and the visitor sees no error.
6. **Given** a video and the hidden-title option with no other text, **When** the page renders, **Then** the title stays the page's only top-level heading for screen readers, no overlay is drawn (as over an image), and the control is shown on its own solid background.
7. **Given** any warning above, **When** it is logged, **Then** it names keys and the field only, never the file name, the title or other content (ES-025).

---

### User Story 6 - Video uploads do not widen what the browser will run (Priority: P2)

Allowing video uploads lets editors put a new kind of file on the site's own origin, which the content security policy trusts.
The site serves every uploaded video so that a browser can only ever play it, and the policy names where video may come from.

**Why this priority**: ES-023 and ES-026; the upload allowlist is today a compensating control for DEV-007.

**Independent Test**: Unit tests on the upload allowlist and the policy builder; integration tests that request a seeded video and check its headers, and that follow every reference on the video fixture page against the page's policy.

**Acceptance Scenarios**:

1. **Given** a seeded video, **When** it is requested directly, **Then** the response has the video's media type and `nosniff`, and a browser that navigates to it plays it or downloads it and never renders it as a page.
2. **Given** any site page, **When** its content security policy is read, **Then** it allows media only from the site itself: no third-party origin, no `data:` and no `blob:` for media.
3. **Given** the video fixture page, **When** the resource-reference check runs, **Then** every video source and poster on it is allowed by that page's policy, and no inline style or script was added.
4. **Given** a video request with a byte range, **When** the site answers, **Then** it returns that range, so browsers that need ranges to play video (Safari) can play it.
5. **Given** threat model 0003 and the ADR for video uploads, **When** implementation starts, **Then** both have been accepted by the owner.

---

### User Story 7 - The video does not slow the first view of the page (Priority: P3)

The header image remains what the visitor sees first, and the video's weight never delays it or the rest of the page.

**Why this priority**: TST-14 and ES-047; the real site's 24.6 MB file is the main thing to do better.

**Independent Test**: Lighthouse on the video fixture page, and an end-to-end check of when the video is requested.

**Acceptance Scenarios**:

1. **Given** the video fixture page, **When** Lighthouse audits it, **Then** the largest contentful paint is the header image and stays within the existing 2.5 s warning, and the layout-shift budget is met.
2. **Given** the video fixture page, **When** it loads, **Then** no video bytes are requested before the page's load event.
3. **Given** the video fixture page, **When** Lighthouse audits it, **Then** the video's bytes are at most 4 MB, and every other resource is within the existing budgets.
4. **Given** a visitor whose browser asks to save data, **When** they open the video fixture page, **Then** no video bytes are requested, the image is shown, and the control offers to play the video.

### Edge Cases

- The visitor scrolls the banner out of view: the video may keep playing; no requirement beyond the pause control (stopping off screen is a possible saving the plan may propose).
- The visitor switches to another tab: the browser's own behaviour applies.
- Two page headers on a page: only the first renders (#182), so at most one background video plays per page.
- Forced colours: the control keeps a visible boundary and label in the system colours, and the text keeps the browser's backplate.
- A visible jump where the loop restarts is the editor's concern; the help text says so.
- The editor picks a video whose frames differ from the image: the image's alt text still describes the image; the help text asks for a video that matches it.
- The site's script fails after the video started: the video would keep playing without a control.
  The script starts the video only after the control is in place, so this cannot happen.
- A browser that blocks autoplay even when muted: the image stays, and the control offers to play the video.

## Requirements *(mandatory)*

### Functional Requirements

#### Rendering

- **FR-001**: A page header MUST show a background video only with a title-on-image layout, a usable header image, and a usable video; in every other case the video is set aside as in User Story 5.
- **FR-002**: The header image MUST be rendered and shown first, as in #182, and MUST remain shown whenever the video is not playing for any reason: before it starts, under reduced motion, without script, when blocked, and on failure.
- **FR-003**: The video MUST play muted and inline, with no browser controls, and MUST fill the same box as the image, behind the overlay and the text.
- **FR-004**: The video MUST start only after the site's script has put the pause control in place, and only after the page's load event, so that no video bytes are requested before it.
- **FR-005**: Under a reduced-motion preference the video MUST NOT start by itself and its file MUST NOT be requested unless the visitor operates the control.
- **FR-006**: The video MUST be hidden from assistive technology; it is decorative and carries no information.
- **FR-007**: Starting or stopping the video MUST NOT change the banner's size or move any content.

#### Overlay and contrast

- **FR-008**: The overlay MUST lie between the video and the text, in the same colour and at the same strength as over the image, so the contrast tests of #182 hold over every video frame.
- **FR-009**: The end-to-end contrast check MUST run over an all-white video in every theme, with text (4.5:1) and with the title only (3:1).

#### Pause control

- **FR-010**: Whenever a video can play, the page header MUST show a control that pauses and plays it, built on a native button, reachable by keyboard after the banner's text and link, with an accessible name and a pressed state that say whether the video is playing.
- **FR-011**: The control MUST sit on its own solid background in a tested colour pair, clear of the text at every width the reflow tests cover, at least 24 by 24 CSS pixels, with a focus indicator of at least 3:1 in every theme and in forced colours.
- **FR-012**: The site MUST NOT store the visitor's choice to pause, or anything else about the video, in the visitor's browser (no cookie and no browser storage); each page starts as if the visitor had never paused.
- **FR-013**: The video MUST play through three times, at most 60 seconds given the limit of FR-015, then stop and show the header image again, with the control offering to play.
  Operating the control after that MUST start a new run of three; resuming after a pause MUST continue the current run.

#### Uploads, format and limits

- **FR-014**: Editors MUST be able to upload a video to the media library and pick it on a page header; every extension ADR 0008 refuses today MUST stay refused.
- **FR-015**: The site MUST accept video only as MP4 with H.264 video, at most 4 MB, at most 20 seconds long and at most 1920 × 1080 pixels, with no audio track.
  It MUST check each of these by reading the uploaded file itself and refuse a file that breaks any of them, or that it cannot read, with a message naming the limit.
  These limits MUST be fixed in shared code, the same for both hosts, and not configurable.
- **FR-016**: Reading an uploaded file to check it MUST stop, and refuse the file, past a fixed bound on the bytes it reads and the time it takes, and MUST refuse anything it cannot parse rather than accept it (ES-021, ES-026, ES-047).
- **FR-017**: The site MUST serve an uploaded video with its video media type, `nosniff`, and support for byte-range requests.
- **FR-018**: The content security policy MUST name the site itself as the only source of media, with no `data:`, `blob:` or third-party origin, and a test MUST pin it.
- **FR-019**: A new ADR MUST record that editors upload video to the media library, that the site checks each file's contents at upload, and that it serves video from its own origin; it MUST supersede the upload consequence of ADR 0008, record the alternatives considered (a separate media origin, developer-committed video only, a third-party video host), and be accepted by the owner before implementation (ES-019, ES-040).
- **FR-020**: A new threat model 0003 MUST cover editor uploads and media served from the site's own origin, including denial of wallet through video egress, and be accepted by the owner before implementation (ES-023); threat model 0002 MUST point to it where its media row (T9) and denial-of-wallet row (T7) are affected, and the ledger entry for DEV-007 MUST be updated where its compensating controls change (ES-038).

#### Fallbacks and warnings

- **FR-021**: Each fallback in User Story 5 MUST render as stated and log one warning naming the block key, the page key and the video field, never content, following #182 (ES-025, ES-034).

#### Sites and performance

- **FR-022**: Both hosts MUST render the video, because the page header and its schema are shared (ADR 0020, ADR 0025).
- **FR-023**: The header image MUST stay the largest contentful paint on the video fixture page, within the existing LCP warning and layout-shift budget.
- **FR-024**: The site's script MUST stay one first-party module within its existing size budgets; if the control cannot fit, the budget change goes to the owner.
- **FR-025**: On a page with a video, the video's bytes MUST count against a budget of their own, equal to the 4 MB limit, and every other resource MUST stay within the existing page budgets (total bytes, images, LCP and layout shift), checked by Lighthouse on the video fixture.
  Phones MUST get the video.
  A visitor whose browser asks to save data MUST get the image only and no video bytes, with the control offering to play, as under reduced motion.

### Content the Editor Manages *(include if the feature adds or changes content)*

- **Background video** (page header, optional): a video from the media library, used only with a title-on-image layout and an image.
  Help text states the limits, that the image is shown first and whenever the video cannot play, and that the video must be decorative, silent and free of flashing.
- **Video media item**: a video file in the media library, within the limits of FR-015.

## CMS Considerations *(mandatory)*

### Editor Experience (ARC-01, CMP-04)

The page header gains one optional field, a background video, with help text that states when it shows, the limits, and that it must be decorative, silent and free of flashing (WCAG 2.3.1 is the editor's responsibility, and the editor guide says so).
Editors can upload video to the media library for the first time; a file outside the limits (FR-015) is refused with a message that names the limit.
The image stays required for the video to show, so the editor still supplies alt text for the image.

### Rendering States (ARC-02, TST-05)

Empty: no video field set, the page header renders exactly as in #182.
Minimal: title on image with a video and only the title.
Maximal: title on image, centred, with the eyebrow, the longest intro, a link and a video.
Not rendered: the video, in every case of User Story 5, with a warning; the page header itself always renders.
Without script, under reduced motion, and on failure, the visitor sees the title on the image.

### Accessibility (CMP-01, TST-13)

WCAG 2.2.2 is met by the pause control (User Story 2); 2.3.3 by the reduced-motion rule (User Story 3); 1.4.3 and 1.4.11 by the overlay and the control's pair; 2.1.1, 2.4.7 and 2.5.8 by the native button, its focus indicator and its size.
1.2.1 does not apply because the video is decorative and hidden from assistive technology; 1.4.2 does not apply because the video has no audio track.
axe runs on the fixture with the video playing and paused; axe cannot judge text over moving pictures, so the pixel contrast check over an all-white video is the gate, as over an image in #182.
The manual check list (`docs/accessibility-manual-check.md`) gains the control with a screen reader.

### Sites and Themes (ARC-05)

Both hosts and every theme get the feature; nothing is set per site.
The overlay and the control use theme tokens that are already contrast-tested, or new tokens that join the same tests; a theme cannot weaken them.
The video limits are fixed in shared code and the same for both hosts; each host's upload allowlist gains MP4, because the field is in the shared schema.

### Scale (TST-14)

One video per page at most.
On a site of about 1,500 pages, the cost is bandwidth and storage, not rendering: each page view that plays a video downloads it once, so the size limit bounds a visit's bytes (ES-047), and the threat model's denial-of-wallet row covers egress.

### URLs and Search (TST-08, TST-15, ARC-08)

No new page URLs; videos get media URLs like images.
No change to metadata, structured data or the sitemap; the video is decorative, so it is not described in structured data.

### Third Parties and Personal Data (TST-10, CMP-03, ARC-06)

No third party: videos are uploaded and served from the site, never from a video host, and the policy says so (FR-018).
No personal data, and nothing stored in the visitor's browser: the pause choice is not remembered (FR-012), so a site's consent tool has nothing new to declare.

## Framework Requirements Touched *(mandatory)*

| ID | How this feature affects it |
|---|---|
| ARC-01 | The page header component gains a background video option. |
| ARC-02 | The page header's component page documents the video, its fallbacks and its tests. |
| ARC-03 | A schema change to the shared page header and media types, made under `make schema`. |
| ARC-05 | The control's colours and the overlay over video come from theme tokens. |
| TST-03 | The site's script grows by the control; its bundle budget still applies. |
| TST-05 | Contract tests for every combination of layout, image and video. |
| TST-09 | The content security policy gains an explicit media rule, and the video's headers are tested. |
| TST-10 | Confirms no third-party video host; the allowlist stays empty for media. |
| TST-11 | Visual baselines of the video fixture with the video paused on a known frame, in every theme. |
| TST-12 | An end-to-end journey: pause and play by keyboard and pointer; reduced motion; no script. |
| TST-13 | axe on the video fixture, playing and paused. |
| TST-14 | Lighthouse on the video fixture: LCP is the image; the video's bytes against their own 4 MB budget (FR-025). |
| CMP-01 | WCAG 2.2.2 and the contrast over moving pictures. |
| CMP-02 | The accessibility gate covers the new control on every pull request. |
| CMP-04 | Help text guides the editor on decorative, silent, non-flashing video. |
| GOV-04 | A new ADR for video uploads. |

## Success Criteria *(mandatory)*

- **SC-001**: In every theme, text over the playing video meets 4.5:1 (3:1 for a title alone) over an all-white frame: zero contrast failures on the video fixtures.
- **SC-002**: A keyboard-only visitor can pause and restart the video in at most two key presses after reaching the control, and a screen reader announces both states.
- **SC-003**: A visitor with reduced motion, or whose browser asks to save data, downloads zero video bytes unless they press play.
- **SC-004**: The largest contentful paint on the video fixture is the header image, and no video bytes are requested before the page's load event.
- **SC-005**: Every uploaded video is refused or served according to FR-015, FR-016 and FR-017, and every extension refused before this feature is still refused: 100% of the upload policy cases pass.
- **SC-006**: Every fallback in User Story 5 renders the stated page header and logs exactly one warning with no content in it.
- **SC-007**: Without any action from the visitor, the video stops by itself after at most 60 seconds of motion, and the header image is shown.

## Assumptions

- PR #182 merges before implementation starts, with the layouts, overlay tokens, fallbacks and fixtures this spec builds on; if it changes in review, this spec follows it.
- The video is decorative: it adds atmosphere to the header and carries no information, so it needs no captions or description (WCAG 1.2.1) as long as the editor follows the help text.
- The header image is the poster: the editor picks it separately, and nothing extracts a frame from the video.
- The visitor who asks for reduced motion is offered a play control, so they can still choose to see the video.
- Autoplay that a browser blocks is treated like reduced motion: the image stays and the control offers to play.
- The seed video for the fixtures is synthetic and deterministic, like the seed images (`docs/seed-media.md`); how it is produced is a plan decision, and any tool it needs is a dependency for the owner (ES-015).

## Out of Scope

- Video anywhere but the page header: the hero, media-and-text, and video as content with sound, captions and full controls.
- Third-party video hosts and embedded players.
- Adaptive streaming (several qualities chosen by bandwidth) and transcoding uploaded files on the site.
- Audio, captions and audio description, because the video is decorative and silent.
- A separate media origin, and a third-party video host (both rejected in the clarification session of 2026-12-15).

## Owner Approval

<!-- Filled in when the owner approves, as: 2026-01-31, [approval](link to the pull request review or message). -->

- **Approved**: 2026-12-18, [PR #213](https://github.com/JDetmar/umbraco-sample/pull/213)
- The owner approved this spec in the authoring session on 2026-12-18, after the spec was merged as a draft in PR #196 with the six clarification answers of 2026-12-15.
- Recorded by the planning agent at the owner's instruction; the agent did not approve it.
- **Amendments approved**: 2026-12-22, [PR #213](https://github.com/JDetmar/umbraco-sample/pull/213) (A1, A2 and A3; see "Amendments after approval, 2026-12-22"); recorded by the agent at the owner's instruction.
