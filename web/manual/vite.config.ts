import { defineConfig } from 'vite';
import { svelte } from '@sveltejs/vite-plugin-svelte';
import { resolve } from 'node:path';

const root = import.meta.dirname;
const pages = ['interface', 'worlds', 'railway', 'stations', 'trains', 'city', 'saves', 'troubleshooting'];
export default defineConfig({
  root,
  base: process.env.FREETRAIN_MANUAL_BASE || '/freetrain/',
  plugins: [svelte()],
  build: {
    outDir: resolve(root, 'dist'),
    emptyOutDir: true,
    rollupOptions: { input: Object.fromEntries([['index', resolve(root, 'index.html')], ...['en', 'ja'].flatMap(locale => pages.map(page => [`${locale}/${page}`, resolve(root, locale, `${page}.html`)]))]) },
  },
});
