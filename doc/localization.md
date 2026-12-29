# Localization

How to add a language to FreeTrain Online, and how to change the wording of one it
already has. Writing a plugin? See
[Localization in the plugin guide](plugin-authoring.md#localization) for its text.

The game ships in English (`en`) and Japanese (`ja`). English is the working source: its
files define which texts exist, and new languages are translated from it. Where the
English is unclear, the Japanese is the reference for meaning, because the original game
is Japanese.

## Where the text is

| Text | File | Notes |
| --- | --- | --- |
| Menus, panels, messages | `web/src/locales/<tag>/app.json` | About 1,800 texts. |
| Weekdays, dates, counted phrases | `web/src/locales/<tag>/formats.json` | See [formats](#dates-and-counted-phrases). |
| Import and save reports | `web/src/locales/<tag>/reports.json` | Written by the server, which embeds the file when it is built. |
| Recipe gallery (a developer page) | `web/src/locales/<tag>/gallery.json` | Optional to localize. |
| Stock market and stadium names | `web/src/locales/<tag>/names.json` | Companies, business types, market news and opponents. |
| Names of buildings, trains and other content | `plugins/*/plugin.xml` | A `<localizations>` block in each plugin. |
| Building catalog categories | `content/core/CategoryTree.xml` | One `<name lang="…">` per language. |
| Player's manual | `web/manual/src/locales/<tag>.ts` | A separate website. The pages are in `web/manual/<tag>/`. |

A language is named by its [BCP 47](https://www.rfc-editor.org/info/bcp47) tag, such as
`sv`, `pt-BR` or `zh-Hant`. A player whose browser asks for `sv-FI` gets `sv`. The game
does not guess between regions: `pt-PT` does not get `pt-BR`.

### What players see when something is missing

- `app`, `gallery`, `reports`, `formats` and `names` must be complete. The checks fail on a
  missing key.
- A plugin or category name without a translation shows in English. The checks list these
  names but don't fail.
- A language without a manual opens the English manual.

## Add a language

You need the setup in [README.web.md](../README.web.md) (Deno and .NET). The examples add
Swedish, `sv`. Run the commands from `web/`.

### 1. Create the files

```sh
deno task locale:new sv
```

This creates `web/src/locales/sv/` with English text in all five files. It stops if the
directory exists, so it can't overwrite a translation.

### 2. Register the language

In `web/src/lib/localization.ts`, import the files and add one entry to `locales`:

```ts
import sv from '../locales/sv/app.json' with { type: 'json' };
import svFormats from '../locales/sv/formats.json' with { type: 'json' };
import svGallery from '../locales/sv/gallery.json' with { type: 'json' };
import svNames from '../locales/sv/names.json' with { type: 'json' };

// in locales:
sv: { label: 'Svenska', direction: 'ltr', messages: sv, formats: svFormats, gallery: svGallery, names: svNames },
```

`label` is the language's own name for itself. The language selector, browser language
detection and the saved choice all read this list. `reports.json` needs no registration.

### 3. Translate

Follow the [translation rules](#translation-rules). To see what is left:

```sh
deno task check:locales --missing
```

It lists every text that still reads the same as in English, and every content name
without a translation. Some words are the same in both languages, so the first list
doesn't have to become empty.

### 4. Translate the content names

For each plugin, add a `<locale>` next to the Japanese one in `plugins/*/plugin.xml`.
`source` repeats the current English text:

```xml
<localizations schemaVersion="1" sourceLocale="en">
  <locale lang="ja">…</locale>
  <locale lang="sv">
    <text contribution="{E1C41DF8-6C9B-465d-A798-2624551AC4FD}" field="name" source="Local station 1 (L)">Lokalstation 1 (V)</text>
  </locale>
</localizations>
```

For each category, add a name in `content/core/CategoryTree.xml`. A `<name>` without
`lang` is English:

```xml
<category id="9950">
  <name>Prisons</name>
  <name lang="ja">刑務所</name>
  <name lang="sv">Fängelser</name>
</category>
```

Then prepare the content again:

```sh
deno task import:content
```

Leave author names out, unless the author uses another name in your language.

### 5. Translate the manual

The manual can come later than the game.

```sh
deno task locale:new sv --manual
```

Translate `web/manual/src/locales/sv.ts`. Keep the chapter and section `id`s, links and
picture files, because the game links to them. Then register the language in two files:

- `web/manual/src/languages.ts`: `sv: { label: 'Svenska', direction: 'ltr' },`
- `web/manual/src/content.ts`: import `./locales/sv.ts` and add `sv` to `manual`.

Use `deno task manual:dev` to read it as you work. The game opens the published manual,
so publish the manual before or together with the game.

### 6. Check it

See [checks](#checks). Then play in the language, at desktop size and at 360 pixels wide.
Look for labels that wrap badly or are cut off.

## Change existing wording

### Reword a text

Edit the text in the language's file. If an English change alters the meaning, update the
other languages too. **The checks can't tell that a translation is out of date**, except
for content names, where `source` must match.

Two more places may need the same change:

- **Glossary.** `web/src/locales/glossary.json` fixes the English and Japanese for game
  terms, such as Station list / 駅一覧. If `check:locales` reports a glossary term, either
  use the agreed term or change the glossary entry and every text it lists.
- **Manual.** It quotes button and panel names. Search `web/manual/src/locales/` for the
  old wording.

### Add or remove a text

1. Add the key to `app.json` in **every** language. The TypeScript check and
   `check:locales` both fail until each has it.
2. Use it in the code: `messages[locale].yourKey`, or `interpolate(…)` if it has
   parameters.
3. To remove a text, delete the key from every language.

For a report, use `reports.json` and read it in C# with `ReportText.For(locale)`. Rebuild the
server to see a change.

### Change a content name

- **A translation:** edit the `<text>` in the plugin's `<localizations>` block.
- **The English name:** edit the element itself, then the `source` of every translation
  of it. Loading fails while they differ.

Run `deno task import:content` afterwards.

Stock market and stadium names are ordinary texts: edit `names.json` in each language. Its
keys are the ids of the companies, business types, events and opponents.

### Change the manual

Edit `web/manual/src/locales/<tag>.ts`. A new chapter, section, link or picture must be
added in every manual language. A new chapter also needs its `id` in `manualChapters`
(`web/manual/src/languages.ts`) and a page in each `web/manual/<tag>/`.

## Translation rules

- **Keep the parameters.** `{name}` and `%target%` stay exactly as written. You may move
  them within the sentence.
- **Translate whole messages.** Each text is a complete message or label. If your
  language can't express one without joining it to another, ask for a new text instead.
- **Use one word per game term.** Look up the English term in the glossary and choose one
  translation before you start.
- **Follow the English capitalization only if your language does the same.**
- **Company, place and team names are fictional.** Follow the English romanization or parody,
  and don't replace them with real brands. In English:
  - Companies are romanized, with the kind of company translated: 大製建設 is Daisei
    Construction. Long vowels are not marked. Loanwords take their English form. Where the
    characters allow, choose a reading that isn't a real brand.
  - Teams are parodies that name the real city, such as Kawasaki Front.
  - Business types, market news and plugin names follow the wording of FreeTrain SE, without
    its mistakes.

  Why each name was chosen is recorded in [doc/parity/localization](parity/localization/).
- **Money is always in yen (¥).** The game groups digits for your language by itself.
- **Leave alone** credits, licenses, identifiers and names that players typed.
- **In names.json,** `literal/target-and` and `literal/target-others` join names in market news. Keep their
  spaces if your language needs them.

### Dates and counted phrases

In `formats.json`:

- `weekdays` starts with Sunday.
- `gameTime` and `statusClock` are the date and time in panels and in the command bar. `statusClock`
  may use `{hour}` and `{minute}` instead of `{time}`, as Japanese does. Keep it short: its place is
  fixed.
- `monthDay` is a short date. Put `{day}` first if your language does.
- `counts` holds phrases that depend on a number. Give the plural forms your language
  has, always including `other`. Swedish has `one` and `other`; Polish also has `few`
  and `many`:

  ```json
  "trains": { "one": "{count} pociąg", "few": "{count} pociągi", "many": "{count} pociągów", "other": "{count} pociągu" }
  ```

Counts in other texts have a single form. Word them so they fit any number, for example
“Trains: {count}”. In `reports.json`, `import/entryOne` is used for exactly 1 and
`import/entryOther` for the rest.

## Rules for code

- Don't write player-visible text in a component or in C#. Put it in the catalogs.
- Don't branch on a language (`locale === 'ja'`) or keep a field per language.
- Don't build a sentence from pieces. Use one text with parameters.
- Format numbers with the locale: `toLocaleString(locale)` or `Intl.NumberFormat`.
- For a count, add a phrase to `formats.counts` and use `countText(locale, 'trains', n)`.
- For content names, use `contentText` or `rowText` (`web/src/lib/content-localization.ts`).
- Let labels wrap, and leave room for text 40% longer than the English.

Tests enforce the first two rules in the web client.

### Test with a generated language

`en-XA` is English with accents, brackets and about 40% extra length:
⟦Šţàţîöñ ļîšţ ~~~~~⟧. Text that appears **without** accents didn't come from the
catalogs. It also shows which layouts can't hold longer wording.

It is in the language selector under `deno task dev`. In a built game, run this in the
browser console and reload:

```js
localStorage.setItem('freetrain-online.dev.v1', '{"pseudoLocale":true}')
```

Content names, credits and licenses stay unaccented.

## Checks

From `web/`:

```sh
deno task check:locales           # keys, parameters, plural forms, glossary, content, manual
deno task test                    # includes the rules for code
deno task build                   # type checks, the game and the manual
deno task test:browser:run pseudo-locale.spec.ts localization-closure.spec.ts manual.spec.ts
```

`pseudo-locale.spec.ts` opens every menu, panel, dialog and construction task in the
generated language, at 1280 and 360 pixels wide. `localization-closure.spec.ts` checks the
real English and Japanese layouts. For any other language, take the same tour in it:

```sh
FREETRAIN_TEST_LOCALE=sv deno task test:browser:run pseudo-locale.spec.ts
```

It fails on Japanese text and on wording that doesn't fit, and saves a screenshot of each
surface in the `evidence` directory of the run (`tmp/browser-run-*`).

If you changed `reports.json`, also run the server's report tests from the repository root:

```sh
dotnet test tests/FreeTrain.Online.Tests -c Release --filter "LegacyImportReport|SaveRebind"
```

If `import:content` doesn't pick up a change you made to the C# content loader, rebuild
`src/FreeTrain.Online.Plugins.Cli` in Debug. The task prefers an existing Debug build,
even when the Release build is newer.

## Known limits

- **Right-to-left languages are untested.** `direction: 'rtl'` sets the page direction,
  but no layout has been checked with it.
- **Technical details stay in English**, such as the error text and identifiers in
  reports and diagnostics.
- **Default platform names** are saved in the world as ホーム and a number, whatever the
  language. Players can rename them.
- **Plugin set titles and notices** (`plugin-set.xml`) are required in English and
  Japanese. Other languages are optional and fall back to English.
