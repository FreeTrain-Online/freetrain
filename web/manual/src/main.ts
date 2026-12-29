import { mount } from 'svelte';
import Manual from './Manual.svelte';
import { manualLanguages } from './languages.ts';
import './style.css';

const language = Object.entries(manualLanguages).find(([id]) => id === document.documentElement.lang);
if (language) document.documentElement.dir = language[1].direction;
mount(Manual, { target: document.getElementById('manual')! });
if (window.parent !== window) {
  const notify = () => window.parent.postMessage({ type: 'freetrain-manual-location', href: location.href }, '*');
  notify();
  window.addEventListener('hashchange', notify);
  window.addEventListener('keydown', event => {
    if (event.key === 'Escape') {
      event.preventDefault();
      window.parent.postMessage({ type: 'freetrain-manual-close' }, '*');
    }
  });
}
