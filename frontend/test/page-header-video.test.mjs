// The page header's background video (frontend/src/page-header-video.js, docs/components/page-header.md): when it plays,
// what its control says, and what is shown, against a stand-in for the few parts of the DOM it touches. The end-to-end
// tests run it in a browser with a real video (e2e/tests/page-header-video.spec.mjs).
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import { enhancePageHeaderVideo } from '../src/page-header-video.js';

const pause = 'Pause background video';
const play = 'Play background video';

class Events {
  listeners = [];

  addEventListener(type, listener) {
    this.listeners.push({ type, listener });
  }

  fire(type) {
    for (const { listener } of this.listeners.filter((entry) => entry.type === type)) listener();
  }
}

/** A media element that fires the browser's events in the browser's order; a test decides when frames and ends come. */
class Video extends Events {
  hidden = true;
  paused = true;
  ended = false;
  refuses = false;
  requests = 0;

  constructor(control) {
    super();
    this.parentElement = { querySelector: (selector) => (selector === '.c-page-header__control' ? control : null) };
  }

  play() {
    this.requests += 1;
    if (this.refuses) return Promise.reject(new DOMException('no gesture', 'NotAllowedError'));
    this.ended = false;
    this.paused = false;
    this.fire('play');
    return Promise.resolve();
  }

  pause() {
    if (this.paused) return;
    this.paused = true;
    this.fire('pause');
  }

  reachEnd() {
    this.fire('playing');
    this.ended = true;
    this.paused = true;
    this.fire('pause');
    this.fire('ended');
  }
}


/** A page whose header has a video, still loading, in a browser with these preferences. */
function open({ reducedMotion = false, connection, readyState = 'interactive', withControl = true } = {}) {
  const classes = new Set();
  const names = [];
  const name = {
    set textContent(value) {
      if (names.at(-1) !== value) names.push(value);
    },
    get textContent() {
      return names.at(-1);
    },
  };
  name.textContent = play;
  const control = Object.assign(new Events(), {
    hidden: true,
    classList: { toggle: (value, on) => (on ? classes.add(value) : classes.delete(value)) },
    querySelector: () => name,
  });
  const preference = Object.assign(new Events(), { matches: reducedMotion });
  const window = Object.assign(new Events(), { matchMedia: () => preference });
  const video = new Video(withControl ? control : null);
  globalThis.window = window;
  globalThis.document = { readyState };
  Object.defineProperty(globalThis, 'navigator', { value: { connection }, configurable: true });

  enhancePageHeaderVideo(video);
  return {
    video,
    control,
    /** Every name the control has had, in order. */
    names,
    load: () => window.fire('load'),
    click: () => control.fire('click'),
    preferReducedMotion(matches) {
      preference.matches = matches;
      preference.fire('change');
    },
    /** What a visitor sees and a screen reader hears, with the icon beside the name it must agree with. */
    get state() {
      return { video: !video.hidden, control: control.hidden ? null : name.textContent, pauseIcon: classes.has('is-playing') };
    },
  };
}

const settled = () => new Promise((resolve) => setImmediate(resolve));

const playing = { video: true, control: pause, pauseIcon: true };
const image = { video: false, control: play, pauseIcon: false };
const paused = { video: true, control: play, pauseIcon: false };


test('nothing is requested or shown before the page has loaded', () => {
  const page = open();
  assert.equal(page.video.requests, 0);
  assert.deepEqual(page.state, { video: false, control: null, pauseIcon: false });
});

test('after load the video plays, and shows only once it has a frame', () => {
  const page = open();
  page.load();
  assert.equal(page.video.requests, 1);
  assert.deepEqual(page.state, { video: false, control: pause, pauseIcon: true }, 'the image stays until a frame plays');
  page.video.fire('playing');
  assert.deepEqual(page.state, playing);
});

test('a module that runs after the load event starts at once', () => {
  const page = open({ readyState: 'complete' });
  assert.equal(page.video.requests, 1);
});

test('the video plays three times, gives way to the image, and plays three more when asked', () => {
  const page = open();
  page.load();
  for (const run of [1, 2]) {
    for (const time of [1, 2]) {
      page.video.reachEnd();
      assert.deepEqual(page.state, playing, `run ${run}, after play ${time}`);
    }
    page.video.reachEnd();
    assert.deepEqual(page.state, image, `run ${run} is over`);
    assert.equal(page.video.requests, run * 3);
    if (run === 1) page.click();
  }
});

test('the control never offers to play between one play and the next', () => {
  const page = open();
  page.load();
  page.video.reachEnd();
  page.video.reachEnd();
  assert.deepEqual(page.names, [play, pause]);
  page.video.reachEnd();
  assert.deepEqual(page.names, [play, pause, play]);
});

test('pausing keeps the frame and the count, and playing continues the run', () => {
  const page = open();
  page.load();
  page.video.reachEnd();
  page.video.reachEnd();
  page.video.fire('playing');
  page.click();
  assert.equal(page.video.paused, true);
  assert.deepEqual(page.state, paused);
  page.click();
  assert.deepEqual(page.state, playing);
  page.video.reachEnd();
  assert.deepEqual(page.state, image, 'the pause was in the third play, so its end is the end of the run');
});

test('a video paused before its first frame leaves the image', () => {
  const page = open();
  page.load();
  page.click();
  assert.deepEqual(page.state, image);
});

test('the control follows a pause that the browser makes', () => {
  const page = open();
  page.load();
  page.video.fire('playing');
  page.video.pause();
  assert.deepEqual(page.state, paused);
});

test('when the browser refuses to play, the image stays and the control offers to play', async () => {
  const page = open();
  page.video.refuses = true;
  page.load();
  await settled();
  assert.deepEqual(page.state, image);
  page.video.refuses = false;
  page.click();
  page.video.fire('playing');
  assert.deepEqual(page.state, playing);
});

for (const [why, browser] of [
  ['reduced motion', { reducedMotion: true }],
  ['save-data', { connection: { saveData: true } }],
]) {
  test(`with ${why}, nothing is requested until the visitor plays it`, () => {
    const page = open(browser);
    page.load();
    assert.equal(page.video.requests, 0);
    assert.deepEqual(page.state, image);
    page.click();
    page.video.fire('playing');
    assert.deepEqual(page.state, playing);
  });
}

test('a connection that does not ask to save data plays', () => {
  const page = open({ connection: { saveData: false } });
  page.load();
  assert.equal(page.video.requests, 1);
});

test('asking for reduced motion while the video plays pauses it, and taking it back does not start it', () => {
  const page = open();
  page.load();
  page.video.fire('playing');
  page.preferReducedMotion(true);
  assert.deepEqual(page.state, paused);
  page.preferReducedMotion(false);
  assert.deepEqual(page.state, paused);
});

test('no longer asking for reduced motion leaves a video the visitor started playing', () => {
  const page = open({ reducedMotion: true });
  page.load();
  page.click();
  page.video.fire('playing');
  page.preferReducedMotion(false);
  assert.deepEqual(page.state, playing);
});

test('a video that cannot be fetched or decoded leaves the image alone', () => {
  const page = open();
  page.load();
  page.video.fire('playing');
  page.video.fire('error');
  assert.equal(page.state.video, false);
  assert.equal(page.state.control, null);
});

test('a video without its control never plays', () => {
  const page = open({ withControl: false });
  page.load();
  assert.equal(page.video.requests, 0);
});

test('the module stores nothing, and finds what the view renders', async () => {
  const read = (path) => readFile(new URL(path, import.meta.url), 'utf8');
  const [source, site, view] = await Promise.all([
    read('../src/page-header-video.js'),
    read('../src/site.js'),
    read('../../src/UmbracoSample.Views/Views/Partials/Components/PageHeader.cshtml'),
  ]);

  assert.doesNotMatch(source, /cookie|localStorage|sessionStorage|indexedDB/);
  assert.ok(site.includes("document.querySelectorAll('[data-page-header-video]')"));
  assert.match(view, /<video [^>]*data-page-header-video/);
  assert.match(view, /<button type="button" class="c-page-header__control" hidden>\s*<span class="visually-hidden">Play background video<\/span>/);
});
