# 0039. Editors upload short MP4 video, checked at upload and served from the site's own origin (amends 0008)

- Status: Accepted by the owner on 2026-12-22 ([PR #213](https://github.com/JDetmar/umbraco-sample/pull/213)), together with threat model 0003 (decisions D1 to D3)
- Date: 2026-12-18
- Decider: owner
- Clauses: ES-007, ES-019, ES-021, ES-023, ES-026, ES-040, ES-047; framework TST-09, TST-10, CMP-02, GOV-04

## Context

A real site built on this repository needs its page header over a short background video.
The approved spec for it is `specs/20261214-215738-page-header-background-video/spec.md`.

ADR 0008 limits media uploads to jpg, jpeg, png, gif, webp, avif and pdf.
Its reason is that media is served from the site's own origin, which the content security policy trusts (`script-src 'self'`), so an uploaded script or markup file served from `/media` could run.
It names video as one of the kinds that "needs its own decision".
This record is that decision.

The same limit is one of the compensating controls of ledger gap DEV-007: rich text is not sanitized, and the policy is what stops stored script.
So any widening must keep a file on this origin from ever running as script, style or a page.

The spec settles what the site accepts (FR-014 to FR-020): MP4 with H.264 video only, at most 4 MB, 20 seconds and 1920 × 1080 pixels, with no audio track.
The site checks each file's contents at upload and refuses a file that breaks a limit, with a message naming it.
The limits are fixed in shared code and are the same for both hosts.

A browser never runs a response as script when its media type is `video/*`, and with `X-Content-Type-Options: nosniff`, which the site already sends on every response (ADR 0008), it never treats it as a stylesheet or renders it as a page.
That holds whatever bytes the file contains, so the media type the site sends is the control that protects the origin.
The content check makes sure the file the site labels `video/mp4` really is the small, silent video the spec allows.

## Alternatives considered

- **A separate media origin**, a hostname the policy does not trust, for every upload.
  This is the strongest isolation, and it would also allow SVG and other types later.
  But it needs a second hostname per site, its certificate and DNS records, and changes to the multi-site host's bindings, all before the edge exists (DEV-010).
  The owner rejected it for this feature on 2026-12-15, and it stays open for a later decision.
- **Video committed by developers only**, served from `wwwroot` with no editor upload.
  This changes no trust boundary.
  But editors could not change the video without a developer (ARC-01), and every video would sit in the repository's history for ever.
- **A third-party video host or embedded player.**
  It would add a third party to the allowlist, a frame or script, and a consent and privacy review, for a decorative video.
  The owner rejected it on 2026-12-15.
- **Allowing the `.mp4` extension with no content check**, relying only on the media type and `nosniff`.
  This keeps the origin safe, but nothing would enforce the limits, so a 24.6 MB file with sound, like the one the real site uses today, would be accepted.
- **Transcoding every upload on the server**, for example with ffmpeg.
  This guarantees the output format, but it runs a large native media library on hostile input in the site's process or container, costs CPU on every upload, and adds a runtime dependency.
- **Checking uploads with an external tool such as ffprobe.**
  It is accurate, but it is a native dependency in the site image, run on hostile input, to read a handful of numbers.
- **An owned, bounded reader of the few MP4 structures the check needs** (chosen).
  It is a small amount of owned parser code on hostile input, so it needs bounds and fuzzing (ES-007, ES-047), but it adds no dependency and no process.

## Decision

- **Extensions.**
  Both hosts add `mp4` to the allowed upload extensions.
  Every extension refused today stays refused, and `UploadPolicyTests` checks both.
  The built-in Upload Video data type accepts only `mp4`, so the back office never offers WebM or Ogg.
- **The check.**
  An owned reader in `UmbracoSample.Domain`, with no framework reference (ADR 0009), reads the uploaded file's ISO base media file format boxes.
  It accepts a file only if it holds exactly one track, that track is video, its sample entry is H.264 (`avc1` or `avc3`), its duration is at most 20 seconds, its frame is at most 1920 × 1080 pixels, the file is at most 4 MB, and it carries no location metadata (`©xyz`, `loci`, or QuickTime `com.apple.quicktime.location.ISO6709`; threat model 0003, D3).
  It returns either the facts it read or the one limit the file breaks, as a precise type (ES-021).
  It never allocates by a size the file declares, bounds the bytes it reads, the boxes it visits and their nesting, and refuses anything it cannot parse (ES-026, ES-047).
  Its tests include property tests, a retained corpus of every input that ever broke it, and fuzzing (ES-007).
- **Where it runs.**
  The check runs when the file is uploaded, before a visitor can reach it, and the editor sees which limit the file breaks.
  The Umbraco extension points that give both are settled by a spike in the plan, and the check fails closed if it cannot run.
  The page header also sets aside, with a warning, a stored video over 4 MB or not MP4, such as one stored before the limits existed.
- **Limits.**
  The limits are constants in shared code, the same for both hosts, and not configuration.
  A per-host setting under a ceiling in code is added only when a real site needs other numbers.
- **Serving.**
  Video is served from the site's own origin, through the same media path as images, with `video/mp4`, `nosniff`, `Cross-Origin-Resource-Policy: same-site` (video only; images stay unchanged; threat model 0003, D2), and support for byte-range requests, which Safari needs to play video.
- **Content security policy.**
  The policy gains an explicit `media-src 'self'`, with no `data:`, `blob:` or third-party origin, and a unit test pins it.
  The allowlist (ADR 0008) cannot add a media source for video, because no entry kind maps to `media-src`.
- **Threat model.**
  Threat model 0003 covers editor uploads and media served from the site; the owner accepted it with this record on 2026-12-22 (PR #213) before implementation (ES-023, ES-040).

## Consequences

- Editors can upload a short, silent MP4 to the media library and pick it on a page header.
- The upload consequence of ADR 0008 is amended for `mp4` only.
  SVG, other video formats, audio, Office documents and text files stay refused, and each still needs its own decision.
- DEV-007's compensating control changes from "image and PDF only" to "image, PDF, and MP4 served as `video/mp4` with `nosniff`, which a browser never runs as script or style", and the ledger says so.
- The repository owns a parser of hostile input.
  It must stay small, bounded and fuzzed, and an input that ever breaks it joins its corpus, as with the redirect map (ADR 0009).
- Each visit that plays a video downloads up to 4 MB from the site.
  Until the edge and its cache exist (DEV-010), that egress comes from the container, so threat model 0003 covers its cost (denial of wallet).
- Configuration, including environment variables, can still widen the extension list, as ADR 0008 notes, so a deployed environment is not proven by the unit test alone.
- Revisit if a separate media origin is built, if a real site needs another format or larger limits, if a browser stops blocking `video/*` as script, or if the reader is found to accept a file it should refuse.
