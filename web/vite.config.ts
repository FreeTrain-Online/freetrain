import { defineConfig, loadEnv } from 'vite';
import { svelte } from '@sveltejs/vite-plugin-svelte';
// @ts-ignore: Vite runs under Deno's Node compatibility; svelte-check has no Node type definitions.
import { execFileSync } from 'node:child_process';
import { appName } from './src/lib/app-identity.ts';
// P9-08: the build identity quoted by error reports.
function gitBuild(): string {
  try { return execFileSync('git', ['rev-parse', '--short=12', 'HEAD'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim() || 'development'; } catch { return 'development'; }
}
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, '.', 'FREETRAIN_ONLINE_');
  const proxy = { '/api': { target: env.FREETRAIN_ONLINE_API_TARGET ?? 'http://127.0.0.1:5080', ws: true } };
  const build = env.FREETRAIN_ONLINE_BUILD || gitBuild();
  return { define: { __FREETRAIN_BUILD__: JSON.stringify(build), __FREETRAIN_MANUAL_URL__: JSON.stringify(env.FREETRAIN_ONLINE_MANUAL_URL || 'https://freetrain-online.github.io/freetrain/') }, build: { rollupOptions: { input: { app: 'index.html', contentGallery: 'content-gallery.html' } } }, plugins: [svelte(), { name: 'app-name', transformIndexHtml: { order: 'post', handler(html: string, ctx) {
    let out = html.replace('%APP_NAME%', appName);
    if (ctx.bundle && ctx.path.endsWith('/index.html')) {
      const tags: string[] = [];
      for (const item of Object.values(ctx.bundle)) {
        if (item.type === 'chunk' && item.name === 'App') {
          tags.push(`  <link rel="modulepreload" crossorigin href="/${item.fileName}">`);
          for (const css of item.viteMetadata?.importedCss ?? []) {
            tags.push(`  <link rel="preload" as="style" crossorigin href="/${css}">`);
          }
        }
      }
      if (tags.length) out = out.replace('</head>', `${tags.join('\n')}\n</head>`);
    }
    return out;
  } } }], server: { proxy }, preview: { proxy } };
});
