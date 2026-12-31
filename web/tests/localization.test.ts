import { bundledCatalog } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import { countText, locales, resolveLocale, negotiateLocale, interpolate, pluralMessage, type Locale, type LocaleDefinition } from '../src/lib/localization.ts';
import { matchLocale } from '../src/lib/locale-matching.ts';
import { checkLocales, manualOutline, nameKeys, validateFormats, validateGlossary, validateMessages, type GlossaryTerm } from '../scripts/check-locales.ts';
import { manual } from '../manual/src/content.ts';
import { templateText, withoutComments } from './helpers/source-text.ts';
import glossary from '../src/locales/glossary.json' with { type: 'json' };
import { contentText, contributionNames, rowText } from '../src/lib/content-localization.ts';
import { bundledProfiles } from '../src/lib/content-profiles.ts';
import { pseudoLocaleEnabled } from '../src/lib/dev-mode.ts';
import { formatMonthDay, formatStatusClock } from '../src/lib/game-time.ts';
import { manualUrl } from '../src/lib/manual-site.ts';
import { pseudoDefinition, pseudoLocale, pseudoText } from '../src/lib/pseudo-locale.ts';
import { opponentName } from '../src/lib/stadium-properties.ts';
import { stockText } from '../src/lib/stock-catalog.ts';
import { companyName } from '../src/lib/stock-market-catalog.ts';
import { pluginText } from '../src/lib/plugin-localization.ts';
import { objectOrigin } from '../src/lib/object-provenance.ts';
import type { RenderCatalog } from '../src/lib/content-recipes.ts';

Deno.test('registered languages have every text, name, format and manual chapter', checkLocales);
Deno.test('BCP 47 lookup handles regions, scripts, extensions, invalid tags and ordered browser preferences', () => {
  assert.equal(resolveLocale('JA-jp'), 'ja');
  assert.equal(resolveLocale('en-US-u-nu-latn'), 'en');
  assert.equal(resolveLocale('qaa-SE'), 'en');
  assert.equal(negotiateLocale(['qaa-SE','ja-JP','en']), 'ja');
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
  assert.equal(pluralMessage('en',locales.en.formats.counts.trains,1),'1 train');
  assert.equal(pluralMessage('en',locales.en.formats.counts.trains,2),'2 trains');
  assert.equal(pluralMessage('ja',locales.ja.formats.counts.trains,1),'1編成');
  const forms={one:'one {count}',few:'few {count}',many:'many {count}',other:'other {count}'};
  assert.equal(pluralMessage('pl',forms,2),'few 2');assert.equal(pluralMessage('pl',forms,5),'many 5');
});
Deno.test('embedded presentation falls back for missing languages and changed source text', async () => {
  const catalog: RenderCatalog = bundledCatalog();
  const target = {pluginId:'org.kohsuke.freetrain.music',id:'{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}'};
  const translated = (locale:string, original='Pioneers') => contentText(catalog,target,'name',original,locale);
  assert.equal(translated('en-GB'), 'Pioneers');
  assert.equal(translated('ja-JP'), '開拓'); assert.equal(translated('qaa-SE'), 'Pioneers');
  assert.equal(translated('ja','Changed'), 'Changed');
  const empty = {...catalog,localizations:{}};
  assert.equal(contentText(empty,target,'name','Pioneers','ja'), 'Pioneers');
});

Deno.test('contribution names list every language of the plugin, a variant with its parent\'s translations and gaps left open', () => {
  const catalog: RenderCatalog = bundledCatalog();
  const track = {pluginId:'org.kohsuke.freetrain.music',id:'{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}'};
  const names = contributionNames(catalog, track);
  assert.deepEqual(names.languages, ['en', 'ja']);
  assert.deepEqual(names.rows.find(row => row.field === 'name'), {field:'name', texts:['Pioneers','開拓']});
  const variant = catalog.contributions!.find(c => c.generatedFrom === '{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}')!;
  const parent = contributionNames(catalog, {pluginId:variant.pluginId,id:variant.generatedFrom!});
  assert.deepEqual(parent.rows.find(row => row.field === 'design')!.texts, ['Large A','(大)A']);
  assert.deepEqual(contributionNames(catalog, variant).rows, parent.rows);
  // A recipe without a contribution still names its plugin, and a translation of another text is not shown.
  assert.deepEqual(contributionNames(catalog, {pluginId:'system',id:'system:girder-0'}).rows, [{field:'plugin', texts:['System','システム']}]);
  const changed = {...catalog, plugins:[{id:'system',title:'Changed',author:null}]};
  assert.deepEqual(contributionNames(changed, {pluginId:'system',id:'system:girder-0'}).rows, [{field:'plugin', texts:['Changed',undefined]}]);
});

Deno.test('plugin titles and authors localize by owning plugin, retaining English and Latin names', async () => {
  const catalog: RenderCatalog = bundledCatalog();
  // The review also retains excluded plugins; every prepared plugin is covered.
  assert.ok(catalog.plugins!.length > 0);
  for (const plugin of catalog.plugins!) {
    for (const field of ['title', 'author'] as const) {
      const expected = catalog.localizations?.[plugin.id]?.locales.ja?.[field]?.text ?? plugin[field];
      assert.equal(pluginText(catalog, plugin, field, 'ja-JP'), expected);
      for (const locale of ['en', 'en-US', 'qaa-SE', 'invalid_tag'])
        assert.equal(pluginText(catalog, plugin, field, locale), plugin[field]);
    }
  }
  const signal = catalog.contributions!.find(item => item.pluginId === 'org.kohsuke.freetrain.rail.signal')!;
  assert.deepEqual(objectOrigin(catalog, signal.id, 'en'), {author:'Kohsuke Kawaguchi', plugin:'Rail Signals'});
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
  const pack: RenderCatalog = bundledCatalog();
  const plugin = {id:'system', title:'System', author:'Kohsuke Kawaguchi'};
  assert.equal(pluginText(pack, plugin, 'title', 'ja'), 'システム');
  assert.equal(pluginText({...pack,localizations:{}}, plugin, 'title', 'ja'), plugin.title);
  assert.equal(pluginText(pack, {...plugin, id:'unknown'}, 'author', 'ja'), plugin.author);
  assert.equal(pluginText(pack, {...plugin, author:'Another author'}, 'author', 'ja'), 'Another author');
  assert.equal(pluginText(pack, {...plugin, title:'Changed'}, 'title', 'ja'), 'Changed');
  assert.equal(pluginText(pack, {...plugin, author:null}, 'author', 'ja'), undefined);
});

const read = (path: string) => Deno.readTextFileSync(new URL(`../${path}`, import.meta.url));
function* sources(dir: string, pattern: RegExp): Generator<string> {
  for (const entry of Deno.readDirSync(new URL(`../${dir}`, import.meta.url))) {
    if (entry.isDirectory) { if (!['generated', 'locales'].includes(entry.name)) yield* sources(`${dir}/${entry.name}`, pattern); }
    else if (pattern.test(entry.name)) yield `${dir}/${entry.name}`;
  }
}
// doc/localization.md: a component shows text from the catalogs. These are the same in every language.
Deno.test('Svelte templates have no wording of their own', () => {
  const same = new Set(['px', 'px 0', 'url(', 'crosshair', 'Ctrl+Q', 'Ctrl+M', 'FreeTrain', 'Online', '· FreeTrain Online',
    'GNU Lesser General Public License 2.1', '© Copyright by', 'et al,']);
  const found = [...sources('src', /\.svelte$/), ...sources('manual/src', /\.svelte$/)]
    .flatMap(path => templateText(read(path)).filter(t => !same.has(t.text)).map(t => `${path}:${t.line}: ${t.text}`));
  assert.deepEqual(found, []);
  // The check itself sees text, labels and shown literals, and not names or call arguments.
  assert.deepEqual(templateText(`<p title="Hint" class="card">{open ? 'Yes' : text.no}</p>\n<b data-x="skip">{label('key')} Bold</b>`),
    [{ line: 1, text: 'Hint' }, { line: 1, text: 'Yes' }, { line: 2, text: 'Bold' }]);
});
Deno.test('code does not branch on a language or hold Japanese wording', () => {
  // Credits show an author's own name to everyone, and road-cars.ts reads the (前) and (後) type names of older sets.
  const fields = new Set(['src/lib/bundled-audio.ts', 'src/lib/credits.ts', 'src/CreditsDialog.svelte', 'src/lib/localization.ts', 'manual/src/languages.ts']);
  const japanese = new Set(['src/lib/localization.ts', 'src/lib/road-cars.ts', 'src/lib/credits.ts', 'manual/src/languages.ts']);
  const found: string[] = [];
  for (const path of [...sources('src', /\.(svelte|ts)$/), ...sources('manual/src', /\.(svelte|ts)$/)]) {
    for (const [i, line] of withoutComments(read(path)).split('\n').entries()) {
      if (/\b(locale|language|lang)\s*[!=]==?\s*['"]|['"](en|ja)['"]\s*[!=]==?/.test(line)) found.push(`${path}:${i + 1}: language branch: ${line.trim()}`);
      if (!fields.has(path) && /\.ja\b|\bja\??:/.test(line)) found.push(`${path}:${i + 1}: a field for one language: ${line.trim()}`);
      if (!japanese.has(path) && /[\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Han}]/u.test(line)) found.push(`${path}:${i + 1}: Japanese text: ${line.trim()}`);
    }
  }
  assert.deepEqual(found, []);
});

// A language that is not English or Japanese, registered for these tests only. qaa is a tag for private use, so no
// real language that the game gets can collide with it.
const third = 'qaa' as Locale;
async function withThird(run: () => void | Promise<void>) {
  const registry = locales as Record<string, LocaleDefinition>;
  registry.qaa = { ...locales.en, label: 'Test', names: { ...locales.en.names, 'company/1801/name': 'Dajsej Bygg', 'opponent/0': 'Sendai Test' },
    formats: { ...locales.en.formats, statusClock: 'År {year}, {day}/{month} ({weekday}) kl. {hour}.{minute}', monthDay: '{day}/{month}' } };
  try { await run(); } finally { delete registry.qaa; }
}
Deno.test('a third language gets its own names and formats, and English rather than Japanese for untranslated content', () => withThird(() => {
  assert.equal(companyName({ id: '1801' }, third), 'Dajsej Bygg');
  assert.equal(opponentName(0, third), 'Sendai Test');
  assert.equal(formatStatusClock('130089', third), 'År 1, 1/4 (Sat) kl.  8.00');
  assert.equal(formatMonthDay('130089', third), '1/4');
  assert.equal(resolveLocale('qaa-FI'), 'qaa');
  // Prepared rows: a translated field of the best language, else the English source.
  const row = { name: 'Dusk', translations: { ja: { name: '夕暮れ' }, 'pt-BR': { name: 'Anoitecer' } } };
  assert.deepEqual(['en', 'ja-JP', 'pt-BR', 'pt', 'qaa'].map(l => rowText(row, 'name', l)), ['Dusk', '夕暮れ', 'Anoitecer', 'Dusk', 'Dusk']);
  for (const stock of bundledProfiles.stockCatalog) assert.equal(stockText(stock, 'name', third), stock.name);
  for (const scheme of bundledProfiles.colorSchemes) assert.equal(rowText(scheme, 'name', third), scheme.name);
  // A game language without a manual opens the English manual.
  assert.match(manualUrl(third, 'saves'), /\/en\/saves\.html#save$/);
  assert.match(manualUrl('ja', 'saves'), /\/ja\/saves\.html#save$/);
  for (const tool of ['signal', 'speed'] as const) assert.match(manualUrl('ja', undefined, tool), /\/ja\/railway\.html#traffic$/);
}));
Deno.test('counts take the plural form of the language', () => {
  assert.deepEqual([countText('en', 'trains', 1), countText('en', 'trains', 2), countText('en', 'daysAgo', 1)], ['1 train', '2 trains', '1 day ago']);
  assert.deepEqual([countText('ja', 'trains', 1), countText('ja', 'monthsAgo', 12)], ['1編成', '12ヶ月前']);
});
Deno.test('format validation refuses unusable plural forms and clock templates', () => {
  const formats = locales.en.formats;
  validateFormats('en', formats);
  const trains = (forms: Record<string, string>) => ({ ...formats, counts: { ...formats.counts, trains: forms } }) as LocaleDefinition['formats'];
  assert.throws(() => validateFormats('sv', trains({ few: '{count} tåg', other: '{count} tåg' })), /invalid plural form trains\.few/);
  validateFormats('pl', trains({ one: '{count} pociąg', few: '{count} pociągi', many: '{count} pociągów', other: '{count} pociągu' }));
  assert.throws(() => validateFormats('en', trains({ one: '{count} train' })), /plural fallback required: trains/);
  assert.throws(() => validateFormats('en', { ...formats, statusClock: '{year} {time}' }), /statusClock/);
  assert.throws(() => validateFormats('en', { ...formats, weekdays: ['Mon'] }), /seven weekdays/);
});
Deno.test('names.json has exactly the stock market and stadium names', () => {
  for (const id of ['en', 'ja'] as const) assert.deepEqual(Object.keys(locales[id].names).sort(), nameKeys().sort(), id);
});
Deno.test('manual languages must have the English chapters, sections and links', () => {
  const outline = manualOutline(manual.en), [first, ...rest] = manual.ja.chapters;
  assert.equal(manualOutline(manual.ja), outline);
  assert.notEqual(manualOutline({ ...manual.ja, chapters: rest }), outline);
  assert.notEqual(manualOutline({ ...manual.ja, chapters: [{ ...first, sections: first.sections.slice(1) }, ...rest] }), outline);
});
Deno.test('the generated test language keeps parameters and is offered only with the developer flag', () => {
  assert.equal(pseudoText('Hi {name}'), '⟦Ĥî {name} ~~⟧');
  const pseudo = pseudoDefinition(locales.en);
  validateMessages(locales.en.messages, pseudo.messages, 'pseudo');
  validateFormats('en', pseudo.formats);
  assert.equal(pseudoLocale in locales, false);
  const flag = (value: string) => ({ getItem: () => value });
  assert.equal(pseudoLocaleEnabled(false, flag('{"pseudoLocale":true}')), true);
  assert.equal(pseudoLocaleEnabled(false, flag('{"coordinateFields":true}')), false);
});
