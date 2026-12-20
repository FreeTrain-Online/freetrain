# Localization structure — P2, updated 18 December 2026

The web client now separates application text, formatting rules and pack-owned
content translations. English and Japanese use the same registration path as a
future language. English defines the message-key shape for TypeScript; the
Japanese stable ExAV source remains the authority for gameplay meaning.

```text
web/src/locales/
  en/{app,gallery,formats}.json
  ja/{app,gallery,formats}.json
web/src/lib/
  localization.ts          # typed language registry, negotiation, interpolation
  locale-matching.ts      # shared BCP 47 parent lookup
  content-localization.ts # prepared-manifest presentation lookup
web/src/LanguageSelect.svelte
content/localization/exav-stable-bundled/
  source.json             # historical source-text review ledger (not runtime translations)
plugins/*/plugin.xml
  <localizations>         # reviewed plugin and contribution wording
web/scripts/check-locales.ts
```

## Adding a language

1. Add a directory named with its canonical BCP 47 tag, for example `sv`,
   `pt-BR` or `zh-Hant`. Copy and translate `app.json` and `gallery.json`.
   Preserve keys and named parameters; translate complete messages. Keep credits,
   identifiers and user-authored station/train names intact. Plugin titles and
   author romanizations belong to each owning plugin manifest.
2. Supply `formats.json`: seven weekdays starting on Sunday, a `gameTime`
   template and `frameCount` plural forms. Use the plural categories needed by
   that language (`zero`, `one`, `two`, `few`, `many`, `other`); `other` is required.
   Parameters may move within a sentence. For example Swedish can use
   `"gameTime": "År {year} · {day}/{month} ({weekday}) {time}"`.
3. Import those three files and add one entry to `locales` in
   `web/src/lib/localization.ts`, with its native display label and `ltr`/`rtl`
   direction. TypeScript derives `Locale` from this registry. Both language
   selectors, browser-language matching, HTML language/direction and the gallery
   consume the registry; do not add language branches to individual components.
4. Run `deno task --cwd web check:locales`, `test` and `build`. Check real layout,
   keyboard/focus, fonts and narrow screens for the new language. Direction metadata
   is implemented; a newly registered RTL language still needs layout acceptance.

Each UI locale must have all keys, nonempty messages and the same interpolation
parameters as English. New messages therefore expose missing translations during
builds. Additional domains can follow the gallery's separate file/typed registry
pattern rather than growing an all-language source file. The current small
catalogs are bundled eagerly for synchronous language switching; no remote
translation service or runtime dependency is required. Per-language lazy loading
can be added behind this registry if translation download size warrants it.

`interpolate` substitutes plain text once. It never evaluates code or HTML.
`pluralMessage` uses `Intl.PluralRules` and `Intl.NumberFormat`; it does not assume
that every language has English's singular/plural pair. Use `Intl` with the selected
locale for ordinary numeric and wall-clock presentation. The game clock retains
ExAV's fixed 365-day years, no leap days, source weekday sequence, arbitrary year
range and ten-minute display precision. Its localized template must never convert
simulation minutes through the host calendar or timezone. Raw source coordinates,
IDs and recipe fields in the developer gallery remain technical source evidence.

## Language preference and fallback

An available saved preference wins; otherwise the first supported entry in
`navigator.languages` wins, then English. Tags are canonicalized and matched
case-insensitively, trying the exact tag and progressively less specific parents.
For example `ja-JP` can use `ja`, and `zh-Hant-TW` can use `zh-Hant`; `pt-PT` does
not infer `pt-BR`. Invalid/unsupported preferences cannot block startup. Only the
locale ID is stored, with the existing safe preference key. Both the game and
review gallery set the document language/direction and persist explicit choices.

Optional credits use the same parent lookup, then the enabled set's own default
language. Their existing English/Japanese minimum is an acceptance policy, not a
closed list of supported languages. Operators can include more `<locale lang>`
entries in their own `plugin-set.xml`; original notices remain unchanged. Optional
credits and future content translation files stay in the optional distribution,
never in this repository's bundled catalogs or application locale files.

## Content text and review evidence

Shell text and content names have different owners. Never translate a plugin
namespace, contribution ID, recipe parameter or save/world identity. Bind a content
translation to pack ID + plugin ID + contribution ID + field. `source.json` records
the ExAV revision, exact manifest path/key and SHA-256, original Japanese text/hash,
English donor where present and the inventory's comparison classification.
Reviewed wording now lives in each plugin's `<localizations>` block. English is
the manifest source text and Japanese is the embedded translation.

For another content language, add a `<locale lang="...">` under that plugin's
`<localizations>`. Entries may be partial: an absent entry falls back to the source
text. Each `<text>` carries the exact source field, and preparation rejects stale
source text, unknown contribution IDs, duplicate targets and empty translations.
The prepared catalog contains the validated entries and is covered by its content
hash. The historical `source.json` ledger retains donor/comparison review evidence;
it is not loaded by the browser. A source update requires a wording review.

```xml
<localizations schemaVersion="1" sourceLocale="en">
  <locale lang="ja">
    <text field="title" source="Basic BGM Set">基本ＢＧＭセット</text>
    <text contribution="{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}"
          field="name" source="Pioneering">開拓</text>
  </locale>
</localizations>
```

The original fields remain in the same manifest. A `<text>` without
`contribution` addresses the plugin; one with it addresses that direct
contribution. The pinned ExAV revision and source ledger describe the historical
inputs; `source-index.json` hashes the maintained manifests including these
presentation blocks.

The P2 content ledger retains the three music names from the feasibility
experiment and the six departure-bell names used by the current preview controls.
Music now plays through the [rendered BGM workflow](web-audio-policy.md). The
retained translations are **not** an approval of all 977 bundled
XML candidates or later gameplay names/help. Those continue with their implementing
P3–P9 slices and final P11 reconciliation. Retained source authors and notices
remain literal attribution; plugin presentation can use the romanizations below.
Follow the existing terminology review in
[the content specification](web-parity-content.md#translation-and-implementation-status)
and `doc/parity/exav-content-rules.json` when adding feature vocabulary.

## Plugin names and authors

Each bundled `plugin.xml` now supplies its English title and author romanization
in `<localizations>` (57 plugins including the port-original car plugin and the two
excluded source plugins). Japanese displays the original catalog strings. Latin-only author
names stay identical in both languages; mixed-script handles are romanized only
in English using the spellings in the manifest. An empty author remains
unspecified. Historical English manifests inform established spellings, but their
changed credits are not substituted for the ExAV author (for example, `いっちー`
is `Itchy`, the spelling of the historical English sets, not the historical pier
plugin's different author).

`pluginText` looks up each field in the owning catalog's embedded entries and
requires the exact original text. Regional tags use the shared locale matcher;
unknown languages, plugins or changed source fields fall back to the original.
Edit the owning `plugin.xml` when reviewing metadata; preparation regenerates the
catalog and its hashes.

`ObjectProvenance` resolves the contribution's owning plugin, including generated
recipes, and updates titles and authors when the UI language changes. This covers
catalog cards, construction details and inspected objects. The developer gallery
continues to show literal source attribution as evidence. Translation does not
change plugin IDs, gameplay bindings or saved worlds. It changes the prepared
catalog hash.

Departure-bell **Audio credits** reuse the same author romanizations when the
retained audio credit exactly matches its owning plugin's author. For example,
`川口耕介` displays as `Kohsuke Kawaguchi`, and `915さん` as `915` in English.
Japanese retains the source credit, and language changes update it immediately.
Latin names and distinct contribution or asset credits remain intact; plugin
metadata never replaces a different audio credit.

## Verification

Builds now run `check:locales`. Client tests cover missing/unknown keys, parameters,
regional/script fallback, ordered browser preferences, plural categories beyond
English, source drift, distribution boundaries and missing-entry fallback. Browser tests
cover English/Japanese audio controls, a 360-pixel Japanese screen, gallery language
switch/reload, preserved canvas/selection and localized optional credits. Adding
another language requires its own linguistic/layout review; a matching key set
alone is not translation acceptance.

## P3 terrain delivery reconciliation — 30 October 2026

The [P3-17 review](parity/terrain-acceptance-review.json) assigns all59 pinned
`TERRAIN-TEXT-*` records to shipped EN/JA keys, prepared-map metadata presentation,
or an explicit portable adaptation. The P3-01 source-text ledger retains its
historical wording-review status; current delivery is the separate execution
overlay. The original Mountain-only terrace message is superseded by the owner's
bare-ground extension. Paint instructions/statuses are new owner-requested UI
text and do not inflate source translation totals. Help and limits in each
creation/terrain tool are checked with generated locale keys and the ordinary
EN/JA keyboard/narrow browser workflows.

## P7-01 city text scope — 11 November 2026

The [city localization review](parity/city-localization-review.json) classifies
776 source literals, 324 manifest text records and 252 category names, retaining
stable hashes/context and historical English donor provenance. Technical/format,
source-only extension, diagnostic, presentation and attribution records have named
P7/P8/P9 owners. No wording is credited as shipped. Actual EN/JA catalog/help/
inspector/settings/authority delivery follows P7's playable slices. See the
[city meaning decisions](web-parity-city-contract.md): current-value land resale,
three bundled road definitions, empty extension menus, settings presets versus
world saves, actual category metadata versus proposed economics, and event-driven
stadium demand remain distinct meanings.

## P8-01 economy text scope — 2 December 2026

The [economy localization review](parity/economy-localization-review.json)
classifies 898 source literals and 141 manifest/data text records with stable
hashes, context and historical English donors. Shared option/appearance literals
stay with P1/P9. No wording is credited as shipped. Meaning decisions ECON-T001–006
fix that 借入/負債総額 mean outstanding bank loans, bank amounts are yen (the
designer 千円 labels are residue), stock quantities are units of 100 shares and
時間外 does not block trading, the balance sheet is computed, opponent names stay
proper nouns, and bankruptcy shows one notification per booking.

## P8-13 stock market text — 5 December 2026

[`stock-market-en.json`](../content/localization/exav-stable-bundled/stock-market-en.json)
classifies all 129 stock market names and messages. Each entry is bound to its
source path, key, hash and exact text, and 127 of them to P8-01 review rows.
Japanese shows the source text. English shows reviewed wording only while the
prepared text still matches (`stockMarketText`). Business types use conventional
English sector names (ECON-T009). The 71 company names are fictional parodies; by
owner decision English shows them romanized, with company types translated and
readings chosen to avoid real-brand homophones where the kanji allow it (五菱
Itsuhishi, 日参 Hizan). Japanese shows them as written (ECON-T007). Event descriptions are
source Debug output; their wording is recorded, and presenting it as news waits for
the owner's approval of a news design (ECON-T008). `check:locales` requires
exact coverage. See [stock market content](web-parity-economy-stock-content.md).

## P9-15 localization closure — 9 December 2026

The [localization overlay](parity/localization-overlay.json) classifies every text candidate P9-01 left to
P9-15 (809 in 149 files) as presentation, invariant, technical, diagnostic or inactive, and binds each
presentation candidate to EN/JA app messages; see [the P9-15 report](web-parity-workflow-localization.md).
`web/src/locales/glossary.json` is the EN/JA glossary. Each term names the keys that carry it, and an exact
term fixes the English of every app message whose Japanese is exactly that term. `check:locales` enforces
it, so when you add a label whose Japanese is a glossary term, use the glossary's English or record a new
homograph there. A new language follows the same terms: translate the glossary's meaning, not its English.
