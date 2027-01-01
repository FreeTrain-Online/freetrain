import { mount } from 'svelte';
import './style.css';
import { applyScheme, initialScheme } from './lib/ui-preferences.ts';
import { initContent, onContentReload } from './lib/content-profiles.ts';
import { baseCatalog } from './lib/bundled-catalog.ts';

onContentReload(() => {
  if (typeof globalThis.location?.reload === 'function') globalThis.location.reload();
});
void initContent(undefined, index => {
  if (index.bundled) void baseCatalog(index.bundled).catch(() => {});
}).then(async () => {
  applyScheme(initialScheme());
  const { default: App } = await import('./App.svelte');
  mount(App, { target: document.getElementById('app')! });
}).catch(err => {
  const target = document.getElementById('app');
  if (target) target.textContent = 'Failed to load game content: ' + String(err);
});
