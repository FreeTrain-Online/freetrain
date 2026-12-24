import { applyScheme, colorSchemes, resolveScheme, schemeName } from '../src/lib/ui-preferences.ts';
function equal(actual: unknown, expected: unknown, message: string) {
  if (JSON.stringify(actual) !== JSON.stringify(expected)) throw new Error(`${message}: ${JSON.stringify(actual)}`);
}
Deno.test('bundled color schemes keep the IDs that saved preferences use', () => {
  equal(colorSchemes().map(scheme => scheme.id), ['evergreen', 'classic-blue', 'slate', 'plum', 'polka-dot', 'nineties'], 'IDs');
  equal(['en', 'ja'].map(locale => schemeName(colorSchemes()[1], locale as 'en' | 'ja')), ['Classic blue', 'クラシックブルー'], 'names');
});
Deno.test('only installed scheme IDs resolve; anything else is the first bundled scheme', () => {
  for (const { id } of colorSchemes()) equal(resolveScheme(id), id, 'installed scheme');
  for (const value of [null, undefined, '', 'unknown', '__proto__', 'PLUM', {}, 1]) equal(resolveScheme(value), 'evergreen', 'fallback');
});
function appliedStyles(id: string) {
  const styles = new Map<string, string>(), dataset: Record<string, string> = {};
  const scope = globalThis as { document?: unknown }, previous = scope.document;
  scope.document = { documentElement: { dataset, style: { setProperty: (name: string, value: string) => styles.set(name, value) } } };
  try { applyScheme(id); } finally { if (previous === undefined) delete scope.document; else scope.document = previous; }
  equal(dataset, { uiScheme: id }, 'root attribute');
  return Object.fromEntries(styles);
}
Deno.test('applying a scheme sets every surface color on the document root', () => {
  equal(appliedStyles('slate'), {
    '--ui-menu-bar': '#cbd2d8', '--ui-window-background': '#d3d9de', '--ui-button-primary': '#37495a',
    '--ui-button-alternative': '#edf1f4', '--ui-button-inactive': '#c7cfd6', '--ui-title-bar': '#37495a',
    '--ui-menu-bar-text-background': 'transparent',
  }, 'CSS properties');
});
Deno.test('a tiled surface repeats its bitmap over a fallback color, and menu bar text gets a plain background', () => {
  const styles = appliedStyles('polka-dot');
  if (!/^#[0-9a-f]{6} url\("\/api\/content\/fto-bundled\/[0-9a-f]{64}\/media\/tiles\/[0-9a-f]{16}\.png"\)$/.test(styles['--ui-menu-bar'])) throw new Error(styles['--ui-menu-bar']);
  equal([styles['--ui-window-background'], styles['--ui-menu-bar-text-background']], ['#f6e2e4', '#f6e2e4'], 'plain surfaces');
});
