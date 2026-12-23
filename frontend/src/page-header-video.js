// The page header's background video (docs/components/page-header.md). The page arrives with the header's image, and the
// video and its control hidden, so without script nothing is requested. The video starts once the page has loaded,
// plays three times and gives way to the image again. The browser's own events drive the control, so it also says the
// right thing when the browser is the one that stops the video.

const playsPerRun = 3;

/** Plays a page header's video and runs the button beside it that pauses and plays it. */
export function enhancePageHeaderVideo(video) {
  const control = video.parentElement.querySelector('.c-page-header__control');
  const name = control?.querySelector('.visually-hidden');
  // A video nobody could pause must not play (WCAG 2.2.2).
  if (!name) return;

  const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
  let plays = 0;

  const offer = (playing) => {
    control.classList.toggle('is-playing', playing);
    name.textContent = playing ? 'Pause background video' : 'Play background video';
  };
  // The browser may refuse to play a video nobody asked for: the image stays, and the control still offers it.
  const play = () => video.play().catch(() => offer(!video.paused));

  video.addEventListener('play', () => offer(true));
  // Only now is there a frame to show.
  video.addEventListener('playing', () => {
    video.hidden = false;
  });
  // Reaching the end pauses too; what happens then is decided below.
  video.addEventListener('pause', () => {
    if (!video.ended) offer(false);
  });
  video.addEventListener('ended', () => {
    plays += 1;
    if (plays < playsPerRun) {
      play();
      return;
    }
    plays = 0;
    video.hidden = true;
    offer(false);
  });
  // A video that cannot be fetched or decoded leaves the header as if it had none.
  video.addEventListener('error', () => {
    video.hidden = true;
    control.hidden = true;
  });

  control.addEventListener('click', () => {
    if (video.paused) play();
    else video.pause();
  });
  reducedMotion.addEventListener('change', () => {
    if (reducedMotion.matches) video.pause();
  });

  const start = () => {
    control.hidden = false;
    if (!reducedMotion.matches && navigator.connection?.saveData !== true) play();
  };
  if (document.readyState === 'complete') start();
  else window.addEventListener('load', start, { once: true });
}
