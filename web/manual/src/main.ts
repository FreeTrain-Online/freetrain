import { mount } from 'svelte';
import Manual from './Manual.svelte';
import './style.css';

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
