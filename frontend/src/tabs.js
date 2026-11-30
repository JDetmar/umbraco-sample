// Tabs (docs/components/tabs.md): the WAI-ARIA tabs pattern with automatic activation. Without script the block is a
// list of links to its panels, with the first panel or the linked one shown. This keeps the same links and gives them
// the tab role, so nothing moves: the panel shown before is the one selected after.

const keys = {
  ArrowRight: (index, count) => (index + 1) % count,
  ArrowLeft: (index, count) => (index - 1 + count) % count,
  Home: () => 0,
  End: (index, count) => count - 1,
};

/** Turns a tabs block's links and panels into a tablist, tabs and tabpanels. */
export function enhanceTabs(block) {
  const list = block.querySelector('[data-tabs-list]');
  const tabs = list ? [...list.querySelectorAll('a.c-tabs__tab')] : [];
  const panels = tabs.map((tab) => document.getElementById(decodeURIComponent(tab.hash.slice(1))));
  if (tabs.length === 0 || panels.some((panel) => !panel)) return;

  list.setAttribute('role', 'tablist');
  for (const item of list.children) item.setAttribute('role', 'presentation');
  tabs.forEach((tab, index) => {
    tab.setAttribute('role', 'tab');
    tab.setAttribute('aria-controls', panels[index].id);
    panels[index].setAttribute('role', 'tabpanel');
    panels[index].setAttribute('aria-labelledby', tab.id);
    panels[index].tabIndex = 0;
  });

  const select = (index, { focus = false, updateHash = false } = {}) => {
    tabs.forEach((tab, i) => {
      const selected = i === index;
      tab.setAttribute('aria-selected', String(selected));
      tab.tabIndex = selected ? 0 : -1;
      panels[i].classList.toggle('is-selected', selected);
    });
    if (focus) tabs[index].focus();
    // The selected tab is in the address, so the link can be shared; replaceState neither scrolls nor adds history.
    if (updateHash) history.replaceState(history.state, '', `#${panels[index].id}`);
  };

  const fromHash = () => panels.findIndex((panel) => `#${panel.id}` === decodeURIComponent(location.hash));

  list.addEventListener('click', (event) => {
    const index = tabs.indexOf(event.target.closest('a'));
    if (index < 0) return;
    event.preventDefault();
    select(index, { updateHash: true });
  });

  list.addEventListener('keydown', (event) => {
    const index = tabs.indexOf(document.activeElement);
    if (index < 0) return;
    if (event.key === ' ') {
      event.preventDefault();
      select(index, { updateHash: true });
      return;
    }
    const next = keys[event.key];
    if (!next) return;
    event.preventDefault();
    select(next(index, tabs.length), { focus: true, updateHash: true });
  });

  window.addEventListener('hashchange', () => {
    const index = fromHash();
    if (index >= 0) select(index);
  });

  select(Math.max(0, fromHash()));
  block.setAttribute('data-enhanced', '');
}
