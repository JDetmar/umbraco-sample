// Accordion (docs/components/accordion.md). Items are native details and summary, so they open and close without
// script. "One open at a time" is the shared details name, which current browsers honour natively; this only closes
// the others where the browser does not.

const nativeExclusive = 'name' in HTMLDetailsElement.prototype;

/** Keeps one item open at a time in browsers without exclusive details. */
export function enhanceAccordion(accordion) {
  if (nativeExclusive) return;

  accordion.addEventListener(
    'toggle',
    (event) => {
      const opened = event.target;
      if (!(opened instanceof HTMLDetailsElement) || !opened.open || !opened.getAttribute('name')) return;
      for (const other of accordion.querySelectorAll('details[name]')) {
        if (other !== opened && other.getAttribute('name') === opened.getAttribute('name')) other.open = false;
      }
    },
    true,
  );
}
