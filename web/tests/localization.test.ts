import assert from 'node:assert/strict';
import { locales, resolveLocale, negotiateLocale, interpolate, pluralMessage } from '../src/lib/localization.ts';
import { matchLocale } from '../src/lib/locale-matching.ts';
import { checkLocales, validateGlossary, validateMessages, type GlossaryTerm } from '../scripts/check-locales.ts';
import glossary from '../src/locales/glossary.json' with { type: 'json' };
import { contentText } from '../src/lib/content-localization.ts';
import { pluginText } from '../src/lib/plugin-localization.ts';
import { objectOrigin } from '../src/lib/object-provenance.ts';
import type { RenderCatalog } from '../src/lib/content-recipes.ts';

Deno.test('registered UI locales and reviewed content strings retain complete source bindings', checkLocales);
Deno.test('BCP 47 lookup handles regions, scripts, extensions, invalid tags and ordered browser preferences', () => {
  assert.equal(resolveLocale('JA-jp'), 'ja');
  assert.equal(resolveLocale('en-US-u-nu-latn'), 'en');
  assert.equal(resolveLocale('sv-SE'), 'en');
  assert.equal(negotiateLocale(['sv-SE','ja-JP','en']), 'ja');
  assert.equal(matchLocale('zh-Hant-TW', ['zh','zh-Hant','zh-Hans']), 'zh-Hant');
  assert.equal(matchLocale('pt-PT', ['pt-BR']), undefined);
  for (const tag of ['__proto__','constructor','en_uk','',null]) assert.equal(resolveLocale(tag), 'en');
  for (const id of Object.keys(locales)) assert.equal(resolveLocale(id), id);
});
Deno.test('catalog validation rejects missing/unknown keys, empty wording and changed interpolation', () => {
  for (const bad of [{}, {hello:''}, {hello:'Hi',extra:'Unexpected'}, {hello:'Hello {person}'}]) {
    assert.throws(() => validateMessages({hello:'Hello {name}'}, bad, 'fixture'));
  }
  validateMessages({hello:'{name}: {count}'}, {hello:'{count} — {name}'}, 'fixture');
  assert.equal(interpolate('{name}: {count}', {name:'{count}<b>',count:2n}), '{count}<b>: 2');
  assert.throws(() => interpolate('{missing}', {}));
});
// P9-15: a label whose Japanese is a glossary term cannot drift to another English word.
Deno.test('the glossary binds its keys and fixes the English of exact Japanese labels', () => {
  const en = { ...locales.en.messages } as Record<string, string>, ja = { ...locales.ja.messages } as Record<string, string>;
  const terms = glossary.terms as GlossaryTerm[];
  validateGlossary(terms, en, ja);
  assert.throws(() => validateGlossary(terms, { ...en, walletFunds: 'Cash' }, { ...ja, walletFunds: '資金' }), /Glossary funds: walletFunds reads "Cash"/);
  assert.throws(() => validateGlossary(terms, { ...en, speedFast: 'Quick' }, ja), /Glossary speed-high: speedFast English lacks High \/ Fast/);
  assert.throws(() => validateGlossary(terms, en, { ...ja, accountGenreRoad: '道路' }), /Glossary bus: accountGenreRoad Japanese lacks バス/);
  assert.throws(() => validateGlossary([...terms, terms[0]], en, ja), /Invalid glossary term: station-information/);
  assert.throws(() => validateGlossary([{ ...terms[0], keys: ['noSuchKey'] }], en, ja), /unknown key noSuchKey/);
  // Homographs: 高速 is High as a speed limit and Fast as a clock speed; 地表 is Surface and Ground cover.
  assert.equal(en.speedFast, 'High'); assert.equal(en.gameSpeedFast, 'Fast');
  assert.equal(en.heightCutSurface, 'Surface'); assert.equal(en.menuGround, 'Ground cover');
});
Deno.test('plural rules accommodate languages with more categories than English', () => {
  assert.equal(pluralMessage('en',locales.en.formats.frameCount,1),'1 frame');
  assert.equal(pluralMessage('en',locales.en.formats.frameCount,2),'2 frames');
  assert.equal(pluralMessage('ja',locales.ja.formats.frameCount,1),'1コマ');
  const forms={one:'one {count}',few:'few {count}',many:'many {count}',other:'other {count}'};
  assert.equal(pluralMessage('pl',forms,2),'few 2');assert.equal(pluralMessage('pl',forms,5),'many 5');
});
Deno.test('embedded presentation falls back for missing languages and changed source text', async () => {
  const catalog: RenderCatalog = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url)));
  const target = {pluginId:'org.kohsuke.freetrain.music',id:'{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}'};
  const translated = (locale:string, original='Pioneering') => contentText(catalog,target,'name',original,locale);
  assert.equal(translated('en-GB'), 'Pioneering');
  assert.equal(translated('ja-JP'), '開拓'); assert.equal(translated('sv-SE'), 'Pioneering');
  assert.equal(translated('ja','Changed'), 'Changed');
  const empty = {...catalog,localizations:{}};
  assert.equal(contentText(empty,target,'name','Pioneering','ja'), 'Pioneering');
});

Deno.test('plugin titles and authors localize by owning plugin, retaining English and Latin names', async () => {
  const catalog: RenderCatalog = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url)));
  // The review also retains excluded plugins; every prepared plugin is covered.
  assert.ok(catalog.plugins!.length > 0);
  for (const plugin of catalog.plugins!) {
    for (const field of ['title', 'author'] as const) {
      const expected = catalog.localizations?.[plugin.id]?.locales.ja?.[field]?.text ?? plugin[field];
      assert.equal(pluginText(catalog, plugin, field, 'ja-JP'), expected);
      for (const locale of ['en', 'en-US', 'sv-SE', 'invalid_tag'])
        assert.equal(pluginText(catalog, plugin, field, locale), plugin[field]);
    }
  }
  const signal = catalog.contributions!.find(item => item.pluginId === 'org.kohsuke.freetrain.rail.signal')!;
  assert.deepEqual(objectOrigin(catalog, signal.id, 'en'), {author:'Kohsuke Kawaguchi', plugin:'Railway Signals'});
  assert.deepEqual(objectOrigin(catalog, signal.id, 'ja'), {author:'川口耕介', plugin:'鉄道用信号機'});
  // A generated recipe without a direct declaration still follows its owner.
  const generated = catalog.renderRecipes.find(item => !catalog.contributions!.some(c => c.id === item.id))!;
  const owner = catalog.plugins!.find(plugin => plugin.id === generated.pluginId)!;
  assert.deepEqual(objectOrigin(catalog, generated.id, 'en'), {
    author: pluginText(catalog, owner, 'author', 'en')?.trim() || undefined,
    plugin: pluginText(catalog, owner, 'title', 'en')?.trim() || undefined,
  });
  const latin = catalog.plugins!.find(plugin => plugin.author === 'romulanWarbird')!;
  assert.equal(pluginText(catalog, latin, 'author', 'en'), 'romulanWarbird');
  assert.equal(pluginText(catalog, latin, 'author', 'ja'), 'romulanWarbird');
  assert.equal(pluginText(catalog, catalog.plugins!.find(plugin => plugin.id === 'org.kohsuke.freetrain.music')!, 'author', 'en'), '');
  assert.equal(objectOrigin(catalog, 'missing', 'en'), undefined);
});

Deno.test('plugin translations fall back for unknown plugins and changed fields', async () => {
  const pack: RenderCatalog = JSON.parse(await Deno.readTextFile(new URL('../public/content/bundled-v2/catalog.json', import.meta.url)));
  const plugin = {id:'system', title:'System', author:'Kohsuke Kawaguchi'};
  assert.equal(pluginText(pack, plugin, 'title', 'ja'), 'システム');
  assert.equal(pluginText({...pack,localizations:{}}, plugin, 'title', 'ja'), plugin.title);
  assert.equal(pluginText(pack, {...plugin, id:'unknown'}, 'author', 'ja'), plugin.author);
  assert.equal(pluginText(pack, {...plugin, author:'Another author'}, 'author', 'ja'), 'Another author');
  assert.equal(pluginText(pack, {...plugin, title:'Changed'}, 'title', 'ja'), 'Changed');
  assert.equal(pluginText(pack, {...plugin, author:null}, 'author', 'ja'), undefined);
});
