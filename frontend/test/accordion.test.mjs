// The accordion's one-open-at-a-time fallback (frontend/src/accordion.js, docs/components/accordion.md). Every browser
// the end-to-end tests run supports exclusive details natively, so the fallback never runs there; these tests run it
// against a stand-in for the DOM it touches: details elements with a name attribute and an open state, and the
// accordion's capturing toggle listener.
import assert from 'node:assert/strict';
import { test } from 'node:test';

let loads = 0;

/** Loads a fresh copy of the module in a browser with or without native exclusive details. */
async function loadAccordion({ native }) {
  class Details {
    constructor({ name = null, open = false } = {}) {
      this.attributes = new Map(name === null ? [] : [['name', name]]);
      this.open = open;
    }

    getAttribute(attribute) {
      return this.attributes.get(attribute) ?? null;
    }
  }
  if (native) {
    Object.defineProperty(Details.prototype, 'name', {
      get() {
        return this.getAttribute('name') ?? '';
      },
    });
  }
  globalThis.HTMLDetailsElement = Details;
  loads += 1;
  const { enhanceAccordion } = await import(`../src/accordion.js?load=${loads}`);
  return { Details, enhanceAccordion };
}

/** An accordion holding the given items, recording the listeners the module adds. */
function accordionOf(items) {
  const listeners = [];
  return {
    listeners,
    addEventListener(type, listener, capture) {
      listeners.push({ type, listener, capture });
    },
    querySelectorAll(selector) {
      assert.equal(selector, 'details[name]');
      return items.filter((item) => item.getAttribute('name') !== null);
    },
    open(item) {
      item.open = true;
      for (const { listener } of listeners) listener({ target: item });
    },
  };
}

test('without native exclusive details, opening an item closes the others that share its name', async () => {
  const { Details, enhanceAccordion } = await loadAccordion({ native: false });
  const first = new Details({ name: 'a-1', open: true });
  const second = new Details({ name: 'a-1' });
  const third = new Details({ name: 'a-1', open: true });
  const accordion = accordionOf([first, second, third]);

  enhanceAccordion(accordion);
  accordion.open(second);

  assert.deepEqual(accordion.listeners.map(({ type, capture }) => ({ type, capture })), [{ type: 'toggle', capture: true }], 'toggle does not bubble, so the listener captures it');
  assert.deepEqual([first.open, second.open, third.open], [false, true, false]);
});

test('without native exclusive details, items with another name or none stay as they are', async () => {
  const { Details, enhanceAccordion } = await loadAccordion({ native: false });
  const opened = new Details({ name: 'a-1' });
  const otherGroup = new Details({ name: 'a-2', open: true });
  const unnamed = new Details({ open: true });
  const accordion = accordionOf([opened, otherGroup, unnamed]);

  enhanceAccordion(accordion);
  accordion.open(opened);

  assert.deepEqual([opened.open, otherGroup.open, unnamed.open], [true, true, true]);
});

test('without native exclusive details, opening an unnamed item closes nothing', async () => {
  const { Details, enhanceAccordion } = await loadAccordion({ native: false });
  const unnamed = new Details();
  const named = new Details({ name: 'a-1', open: true });
  const accordion = accordionOf([unnamed, named]);

  enhanceAccordion(accordion);
  accordion.open(unnamed);

  assert.equal(named.open, true, 'several may open: an accordion without a details name');
});

test('without native exclusive details, closing an item or a toggle from another element changes nothing', async () => {
  const { Details, enhanceAccordion } = await loadAccordion({ native: false });
  const first = new Details({ name: 'a-1', open: true });
  const second = new Details({ name: 'a-1', open: true });
  const accordion = accordionOf([first, second]);

  enhanceAccordion(accordion);
  const [{ listener }] = accordion.listeners;
  first.open = false;
  listener({ target: first });
  listener({ target: { open: true, getAttribute: () => 'a-1' } });

  assert.deepEqual([first.open, second.open], [false, true]);
});

test('with native exclusive details, the module leaves the accordion to the browser', async () => {
  const { enhanceAccordion } = await loadAccordion({ native: true });
  const accordion = accordionOf([]);

  enhanceAccordion(accordion);

  assert.deepEqual(accordion.listeners, []);
});
