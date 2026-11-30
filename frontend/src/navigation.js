// The site header's navigation (docs/components/site-chrome.md). Progressive enhancement only: without this module every navigation
// destination is still a plain link, and a panel or the small-screen menu opens as the fragment target of its link.
// With it, those links become disclosure buttons (aria-expanded, aria-controls): one panel open at a time, Escape
// closes and returns focus to the button that opened it, and leaving the navigation by focus or click closes it.

/** Replaces a fragment link with a button that controls the element the link pointed at. */
function toDisclosureButton(link, controlled) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = link.className;
  button.textContent = link.textContent;
  // A panel that holds the current page keeps saying so once its link becomes a button.
  const current = link.getAttribute('aria-current');
  if (current) button.setAttribute('aria-current', current);
  button.setAttribute('aria-expanded', 'false');
  button.setAttribute('aria-controls', controlled.id);
  link.replaceWith(button);
  return { button, controlled };
}

function isOpen(disclosure) {
  return disclosure.button.getAttribute('aria-expanded') === 'true';
}

function setOpen(disclosure, open) {
  disclosure.button.setAttribute('aria-expanded', String(open));
  disclosure.controlled.classList.toggle('is-open', open);
}

/** Enhances the site header's navigation (docs/components/site-chrome.md). */
export function enhanceNavigation(header) {
  const nav = header.querySelector('.c-nav');
  if (!nav) return;

  const panels = [];
  for (const link of nav.querySelectorAll('a[data-nav-toggle]')) {
    const panel = document.getElementById(decodeURIComponent(link.hash.slice(1)));
    if (panel) panels.push(toDisclosureButton(link, panel));
  }

  const menuLink = header.querySelector('a[data-nav-menu]');
  const menu = menuLink ? toDisclosureButton(menuLink, nav) : null;

  const closePanels = (except) => {
    for (const panel of panels) {
      if (panel !== except) setOpen(panel, false);
    }
  };

  for (const panel of panels) {
    panel.button.addEventListener('click', () => {
      const open = !isOpen(panel);
      closePanels(panel);
      setOpen(panel, open);
    });
  }

  menu?.button.addEventListener('click', () => {
    const open = !isOpen(menu);
    setOpen(menu, open);
    if (!open) closePanels();
  });

  // Escape works wherever focus is, so an open panel never stays over the page. Focus returns to the button only
  // when it was inside the header, so Escape never pulls focus away from where the visitor is.
  document.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape') return;
    const target = panels.find(isOpen) ?? (menu && isOpen(menu) ? menu : null);
    if (!target) return;
    const focusWasInHeader = header.contains(document.activeElement);
    setOpen(target, false);
    if (focusWasInHeader) target.button.focus();
    event.preventDefault();
  });

  // A panel covers the page below it, so it closes when focus or a click leaves the navigation.
  nav.addEventListener('focusout', (event) => {
    if (!nav.contains(event.relatedTarget)) closePanels();
  });

  document.addEventListener('click', (event) => {
    if (!nav.contains(event.target)) closePanels();
  });

  // Last, so the stylesheet switches from fragment targets to these buttons only once they work.
  header.setAttribute('data-enhanced', '');
}

