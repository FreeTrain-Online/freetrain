// The shared scroll bar's geometry (ScrollFrame.svelte), and that every scrolling list uses it.
import assert from 'node:assert/strict';
import { minimumThumb, scrollable, scrollThumb, scrollTopAt } from '../src/lib/scroll-bar.ts';

Deno.test('a bar shows only for content more than a pixel taller than its frame', () => {
  assert(!scrollable({ client: 100, scroll: 100 })); assert(!scrollable({ client: 100, scroll: 101 }));
  assert(scrollable({ client: 100, scroll: 102 })); assert(!scrollable({ client: 0, scroll: 50 }));
});
Deno.test('the thumb is the visible share, reaches both ends and stays large enough to grab', () => {
  assert.deepEqual(scrollThumb({ client: 100, scroll: 400, top: 0 }, 100), { offset: 0, length: 25 });
  assert.deepEqual(scrollThumb({ client: 100, scroll: 400, top: 300 }, 100), { offset: 75, length: 25 });
  assert.deepEqual(scrollThumb({ client: 100, scroll: 100000, top: 99900 }, 100), { offset: 100 - minimumThumb, length: minimumThumb });
  // Elastic overscroll stays on the track, and a tiny track never gets a longer thumb.
  assert.equal(scrollThumb({ client: 100, scroll: 400, top: -40 }, 100).offset, 0);
  assert.equal(scrollThumb({ client: 100, scroll: 400, top: 390 }, 100).offset, 75);
  assert.equal(scrollThumb({ client: 100, scroll: 400, top: 0 }, 12).length, 12);
});
Deno.test('dragging the thumb is the inverse of placing it', () => {
  for (const top of [0, 37, 150, 300]) {
    const extent = { client: 100, scroll: 400, top }, { offset } = scrollThumb(extent, 90);
    assert(Math.abs(scrollTopAt(extent, 90, offset) - top) < 1e-9);
  }
  assert.equal(scrollTopAt({ client: 100, scroll: 400, top: 0 }, 90, 500), 300);
  assert.equal(scrollTopAt({ client: 100, scroll: 400, top: 0 }, 12, 5), 0);
});
Deno.test('every scrolling frame uses the shared bar, or is a panel, toolbar or text named here', async () => {
  // Whole panels and their columns, dialogs and menus, toolbars, running text and the credits roll keep native scrolling.
  const native = ['.tool-strip', '.catalog-strip-options', '.panel-body', '.tool-card', '.game-menu', '.fleet-placement .fleet-details', '.fleet-sidebar, .fleet-details',
    '.error-details', '.roll', '.full', ':global(.decision-dialog:has(iframe) .panel-body)', '.task-review', '.table-scroll@SubsidiaryMarket.svelte'];
  const shared = ['.train-strip-cells', '.catalog-content', '.rail-losses', '.fleet-sidebar .catalog', '.catalog-tree-region', '.account-list', '.table-scroll',
    '.bank-review .details', '.diagram-list', '.import-rules', '.legacy-counts', '.prices', '.holdings-list', '.shares-list', '.stock-description', '.save-details .save-description', '.save-list'];
  const src = new URL('../src/', import.meta.url), unknown: string[] = [];
  for await (const file of Deno.readDir(src)) {
    if (!/\.svelte$|^style\.css$/.test(file.name)) continue;
    const text = await Deno.readTextFile(new URL(file.name, src)), css = file.name.endsWith('.css') ? text : text.slice(Math.max(0, text.lastIndexOf('<style>')));
    for (const [, selector] of css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{[^{}]*overflow(?:-[xy])?:[^;}]*(?:auto|scroll)/g)) {
      const name = selector.trim().replace(/^<style>\s*/, '');
      if (native.includes(name) || native.includes(`${name}@${file.name}`)) continue;
      if (!shared.includes(name)) unknown.push(`${file.name}: ${name}`);
      else if (file.name.endsWith('.svelte')) assert.match(text, /<ScrollFrame/, `${file.name} ${name}`);
    }
  }
  assert.deepEqual(unknown, []);
});
