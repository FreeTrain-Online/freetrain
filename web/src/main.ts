import { mount } from 'svelte';
import './style.css';
import { applyScheme, initialScheme } from './lib/ui-preferences.ts';
import { initContent, onContentReload } from './lib/content-profiles.ts';

onContentReload(() => {
  if (typeof globalThis.location?.reload === 'function') globalThis.location.reload();
});
void initContent().then(async () => {
  applyScheme(initialScheme());
  const { default: App } = await import('./App.svelte');
  mount(App, { target: document.getElementById('app')! });
}).catch(err => {
  const target = document.getElementById('app');
  if (target) target.textContent = 'Failed to load game content: ' + String(err);
});
