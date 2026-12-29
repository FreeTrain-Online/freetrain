import { defineConfig } from 'vite';
import { svelte } from '@sveltejs/vite-plugin-svelte';
import { resolve } from 'node:path';
import { manualChapters, manualLanguages } from './src/languages.ts';

const root = import.meta.dirname;
const languages = Object.entries(manualLanguages);
export default defineConfig({
  root,
  base: process.env.FREETRAIN_MANUAL_BASE || '/freetrain/',
  plugins: [svelte(), {
    // The start page opens English and links every language for a browser without scripts.
    name: 'manual-language-links',
    transformIndexHtml: html => html.replace('<!--languages-->', languages.map(([id, { label, direction }]) =>
      `<a href="./${id}/interface.html" lang="${id}" dir="${direction}">${label}</a>`).join(' · ')),
  }],
  build: {
    outDir: resolve(root, 'dist'),
    emptyOutDir: true,
    rollupOptions: { input: Object.fromEntries([['index', resolve(root, 'index.html')], ...languages.flatMap(([locale]) => manualChapters.map(page => [`${locale}/${page}`, resolve(root, locale, `${page}.html`)]))]) },
  },
});
