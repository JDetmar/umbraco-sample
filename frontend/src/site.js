// Site behaviour: one first-party module, served from 'self' (dist/site.js). Everything here is progressive
// enhancement: every block works without it, and it changes only what the block's markup already allows.
import { enhanceAccordion } from './accordion.js';
import { enhanceNavigation } from './navigation.js';
import { enhanceTabs } from './tabs.js';

const header = document.querySelector('[data-site-header]');
if (header) enhanceNavigation(header);

for (const accordion of document.querySelectorAll('[data-accordion]')) enhanceAccordion(accordion);
for (const tabs of document.querySelectorAll('[data-tabs]')) enhanceTabs(tabs);
