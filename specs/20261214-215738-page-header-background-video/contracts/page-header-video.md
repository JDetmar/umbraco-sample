# Contract: page header background video

What the site promises to a visitor's browser and to an editor's upload.
Tests pin each line; class names and data attributes are settled in the tasks and then documented on the component page.

## Markup a page header with a usable video renders

Inside the title-on-image banner of #182, in this order:

1. The header image, unchanged: eager, the same `srcset` and `sizes`, the largest contentful paint.
2. The video, after the image and before the text:
   - `muted`, `playsinline`, `preload="none"`, `aria-hidden="true"` and `hidden`;
   - no `autoplay`, `loop`, `controls` or `poster` attribute;
   - its `src` is the media URL on the site's own origin;
   - it fills the image's box, so showing or hiding it moves nothing.
3. The banner's text, unchanged.
4. The control, after the text and link:
   - a native `<button type="button">`, rendered `hidden`;
   - its accessible name alone says whether it pauses or plays the background video (`"Pause background video"` / `"Play background video"`), with no `aria-pressed` (amendment A1);
   - an icon, hidden from assistive technology.

No inline style, script or event handler is added, and the content security policy is not loosened.

## Behaviour once the site's script runs

| Situation | Video | Control |
|---|---|---|
| No script | Never requested | Hidden |
| Before the page's load event | Not requested | Hidden |
| After load, no reduced motion, no save-data | Requested and played muted; shown once a frame is playing | Shown, offers to pause |
| Reduced motion, or save-data | Not requested | Shown, offers to play |
| Autoplay refused by the browser | Not shown | Shown, offers to play |
| Visitor pauses | Stops on the current frame, still shown | Offers to play |
| Visitor plays after a pause | Continues from that frame and the current run | Offers to pause |
| Third play ends | Hidden; the image shows | Offers to play; playing starts a new run of three |
| Reduced motion turned on while playing | Paused | Offers to play |
| Download or decode fails | Hidden; the image shows | Hidden |

Nothing is written to cookies, local storage or session storage.

## HTTP

| Request | Answer |
|---|---|
| `GET` a seeded video | 200, `Content-Type: video/mp4`, `X-Content-Type-Options: nosniff`, `Cross-Origin-Resource-Policy: same-site` (A2; images do not send it), `Accept-Ranges: bytes` |
| `GET` with `Range: bytes=0-1023` | 206, `Content-Range: bytes 0-1023/<length>`, 1,024 bytes |
| Any site page | `Content-Security-Policy` contains `media-src 'self'`, and no `data:`, `blob:` or other origin for media |

The answer to a request for many ranges is settled by research R2.

## Upload

| File | Result |
|---|---|
| MP4, one H.264 track, at most 4 MB, 20 s and 1920 × 1080, with no location metadata | Accepted as a Video media item |
| Over 4 MB | Refused: "The video is larger than 4 MB." |
| Longer than 20 seconds | Refused: "The video is longer than 20 seconds." |
| Wider than 1920 or taller than 1080 pixels | Refused: "The video is larger than 1920 × 1080 pixels." |
| Has an audio track | Refused: "The video has a sound track. Remove it and upload the file again." |
| Carries location metadata (A3) | Refused: "The video contains location metadata. Remove it and upload the file again." |
| More than one track, or not H.264 | Refused: "The video must be MP4 with H.264 video and nothing else." |
| WebM, MOV, Ogg or any other extension not allowed | Refused by the extension list, as today |
| `.mp4` that is not an MP4, or that the reader cannot parse | Refused: "The file is not a video the site can use." |
| Any extension ADR 0008 refuses | Refused, as today |

The wording is a draft for review in the pull request that builds it; each message names one limit.
A file over the server's own request limit, 50 MB on Umbraco's defaults, is cut off before any check can read it, as for every upload, so the 4 MB message is for files under that.
