# P8-13 stock market content and preparation — 5 December 2026

The stock market's bundled data is prepared into the stable bundled catalog as an
inert `stockMarket` section: **39 business types, 71 companies and 9 events** in
manifest load order, with the manifest settings, source hashes and provenance. The
server reads it into typed records; the browser gets a compact name catalog and an
EN/JA text classification. Nothing consumes the data yet: trends, accounting and
events are P8-14, trading P8-15 and the panels P8-16. Delivered at
content-preparation scope. Save 13 and protocol 16 are unchanged; the catalog hash
is new.

## Source and load order

Stable ExAV `883cf7d…/trunk`, `plugins/jp.co.tripod.chiname.financial.stockmarket/`.
`StockMarketPlugIn` runs `StockMarketConfig.init` (settings) and `Economy.init`
(the `<data>` file list). `Economy.onNewWorld` loads the files in manifest order:
`typelist.xml` (39 `<business>`), `companies.xml` (71 `<company>`) and `events.xml`
(9 `<define type="event">`). All three are Shift_JIS. `sample.xml` (one type, two
companies) is commented out of the manifest and stays inert source-only data
(ECON-D021). The `<debug/>` element is commented out, so `debug` is false.

| Data | Prepared record |
| --- | --- |
| Settings | `businessHour` 9–17 (clamped to 0..24 as the source does); `eventSpans` text `1,2,4,8,10,20,30` and the slots the source parser produces, `[0,30,20,10,8,4,2,1]` (last term backwards into slots 1..6; slot 7 keeps its default). |
| Business type | `id`, `name`, `accountFixed`, `marketScale`, `cycle`, `amplitude`, `exDependency`, `progressivity`, `weights` (brand/marketing/quality). |
| Company | `id` (securities code), `name`, `type`, `capital`, `sales`, `capacity` (brand/marketing/quality/rationality/development), `stock` (declared total/share; `StockData` clamps share at runtime). |
| Event | `id`, `frequency` (0..7), `actions` and `followEvents` (null when absent). Actions are `action` (targets, effects, first `<description>`) or `randomAction` (weighted branches). Targets are `economy`, `business`/`company` with a `rid`, or `randomTarget` (`forEach` or weighted branches). Effects are `effect` (field, `ratio`/`absolute`, value, dispersion, `days` for trend) or `randomEffect`. |

Every record keeps its data file. Arrays keep declaration order, which ECON-D020
makes the order of every enumeration, index and branch walk (the source's
Hashtables are not used).

## Preparation rules

`scripts/content_stock_market.py` mirrors the source parsers without executing
them. Default preparation still needs only Python's standard library and the
checked-in inputs (the stock files were already part of P2-01's source index).
Content that the source would reject, crash on or silently ignore fails
preparation, so P8-14 never meets a structure that the bundled data lacks:

- Unknown or duplicate ids. A company whose type is not loaded yet (the
  constructor prices through the type's trend). Unknown target `rid`s, which the
  source resolves silently to `NullType`/`Company.Null`.
- Zero or Int32-overflowing trend steps for business cycles (`cycle/2`) and trend
  effects (`days`) (ECON-D022), and negative or overflowing amplitudes.
- Frequencies outside 0..7, a missing frequency, empty random tables, weights
  below 1, `for_each` outside a target table, a random target beside other targets
  (`SingleEffect.apply` casts each one to `SingleTarget`), and effect fields that
  do not apply to their target kind.
- Elements the source parser skips, such as `<event ref>` and group targets, as
  well as DTDs and entities. Numbers are plain decimals and integers only, so their
  binary64/Int64 values equal `double.Parse`/`long.Parse`.

Faithful source behavior retained: the effect `weight` attribute is ignored
(ECON-D021). A later `<events>` document replaces earlier ones (`EventManager.loadData`
clears every list). Business-hour values are clamped, and declared stock share is
kept as written. All 71 bundled companies and 9 events pass unchanged; no
correction is applied to data.

## Server and browser

- **Catalog.** At P8-13, the checked-in and published catalogs matched byte for byte, with
  hash `dff35572…`. Worlds already name this catalog in `requiredPacks`, so P8-14's
  economy is pinned to its stock data with no separate save binding. (P8-17 adds the
  stadium's fixed-3d recipe; the hash is now `0d444d7e…`.)
- **Server.** `PreparedContentCatalog.StockMarket` (`PreparedStockMarket.cs`)
  revalidates the section at startup and exposes typed settings, business types,
  companies and event trees with `FindBusinessType`/`FindCompany`. A malformed
  section fails the whole catalog.
- **Browser.** `deno task generate:contracts` writes `web/src/generated/stock-market.json`
  (names, types, event descriptions and the catalog binding). `lib/stock-market-catalog.ts`
  supplies `businessTypeName`, `companyName` and `stockMarketAvailable` for P8-16.

## EN/JA text classification

[`stock-market-en.json`](../../content/localization/fto-bundled/stock-market-en.json)
classifies **129 texts**. 127 are bound to P8-01 review rows by path, key, hash and
exact text. The other two companies, `HOWA` and ` ＮＮＴ`, were never inventoried by
P0. The three `sample.xml` rows are listed as excluded and inert. Japanese always
shows the source text. English shows an entry only while its `original` still
equals the prepared field.

| Texts | Classification | English |
| --- | --- | --- |
| 39 business type names | catalog presentation | Sector names following FreeTrain SE (ECON-T009, revised 22 December), e.g. 水産・林業 Fishery and Forestry, 金融（証券） Financial (Securities). |
| 71 company names | fictional proper nouns | FreeTrain SE renderings (ECON-T007, revised 22 December), e.g. 大製建設 Daisei Construction, 五菱重工業 Itsubishi Heavy Industries, 日参自動車 Nichisan Motor. |
| 9 event descriptions, 経済/と/など | source Debug message and its `%target%` composition | Wording recorded; not presented until the owner approves a news design (ECON-T008). |
| その他, 無効 | unreachable fallbacks | Not presented: preparation rejects the unknown ids that would surface them. |
| Holdings window/menu name, contribution name, plugin title/author | manifest | 保有株式一覧 "Stock holdings" for P8-16; the title and author are localized in the plugin manifest. |

New meaning decisions:

- **ECON-T007 (owner decision, 5 December).** English shows romanized company names
  with the company-type words translated (建設 Construction, 重工業 Heavy Industries,
  自動車 Automotive, 製作所 Manufacturing, 製薬 Pharmaceutical, 倉庫 Warehouse, 損害保険 Insurance).
  Japanese shows the source name. Kanji and hiragana use Hepburn without macrons, as
  other bundled names do. The companies parody real firms, so where the kanji allow
  it, the chosen reading avoids a real-brand homophone: 五菱 Itsuhishi, 日参
  Hizan (not Nissan), 常陸 Joriku (not Hitachi), 光井
  Terui (not Mitsui), 清友 Kiyotomo (not Seiyu) and 鷹島屋 Ohshimaya (not Takashimaya).
  Katakana loanwords take their English form, and Latin names keep their letters
  (ＮＮＴ becomes NNT). Remaining close or exact matches (Nippon TV, NNT, Yamato Steel
  Works, Bridgest, Toyoto) are left to POST-BRANDS after parity.
- **ECON-T007/T009 revised (owner decision, 22 December).** Company and business type
  names now follow the FreeTrain SE renderings, which parody brands without matching
  them (五菱 Itsubishi, 清友 Sumidomo, 光井 Mutsui, 常陸 Hidachi, 日参 Nichisan).
  Obvious SE mistakes are corrected: 1942 西電工 Seidenko (SE translated 産電工),
  7013 Morishima Harima Heavy Industries (SE misread 森島), 7741 HOWA (SE "HOUWA"),
  9502 Central Electric Power (SE "Tokai Power"), and the sectors 045 Transportation
  equipment, 047 Printing, 061 Land transportation and 063 Air transportation. The
  event wording follows SE inside the "%target%: …" frame, so a list of names stays
  grammatical; s009 keeps "accident or scandal". The last two exact matches were
  changed to 5631 Yamamoto Steel and 9404 Nihon TV, so no exact real names remain.
  Near-matches such as NNT are accepted as parodies and are not left to POST-BRANDS.
- **ECON-T008 (owner policy, 5 December).** Event messages are source Debug output.
  The owner now allows new player-visible news to be invented, which relaxes
  ECON-D023's "no invented news", but each news design needs the owner's approval
  first. The English wording is recorded; nothing presents it until such an approval.
- **ECON-T009.** Business type names use conventional English sector names. The
  source places 8403 清友信託銀行 under 081 金融（証券）, and it stays there.

` ＮＮＴ` keeps the leading space that XML attribute normalization makes of the
source's tab. Trimming it for display is a P8-16 presentation choice.

## Verification and reproduction

```sh
python3 scripts/check-stock-market-content.py --check
python3 scripts/check-stock-market-content.py --check --source-root /path/to/freetrain-exav-archive
python3 -m unittest scripts/tests/test_stock_market_content.py
dotnet test tests/FreeTrain.Online.Tests --filter FullyQualifiedName~PreparedStockMarketTests
deno test -A --no-check web/tests/stock-market-catalog.test.ts
```

`check-stock-market-content.py` requires the following:

- The server and browser catalogs are identical, with the 39/71/9 denominators,
  settings, load order and exclusion.
- File hashes and records in load order match P8-01's `sourceReviews` and
  `dataRecords`.
- P8-02's independent parser (`economy-fixtures.py`) reads the same records from
  the source XML.
- All **82 data-bound P8-02 fixtures** reproduce from the catalog alone: 71
  `stockCompanies` (scores, supply, prices, the Int32 MAX boundary of ECON-F002), 2
  `stockCreation` and 9 `stockEventFlows`. The flows are re-derived over the
  prepared event trees, with every `stock-tables`/`stock-effects` draw in order.
- The text overlay has full and exact coverage.

Archive mode also re-reads the three data files, `sample.xml` and the manifest
from the original Git objects. `PreparedStockMarketTests` checks the same
P8-01/P8-02 bindings through the production C# reader and rejects 14 malformed
sections.

**Catalog identity rebind.** The new hash is substituted in the current
protocol/browser fixtures, current saves, the rolling-stock localization (its
fields are unchanged) and the generated profiles. Historical saves and recorded
P7 result files keep the hash they were made with. The backend performance pins
(`backend-expectations.json`) and the P7 city construction/capacity save pins were
refreshed by the documented procedure: with the previous hash substituted before
hashing, all 9 benchmark cases and all 114 city pins reproduced their previous
values exactly.

## Open and handed off

- **P8-14** consumes `PreparedContentCatalog.StockMarket` for world creation,
  trends, month-start accounting and events, in catalog order. The ECON-D020
  creation draws cover business types in this order; companies draw nothing.
- **P8-16** owns presentation: sector names via `businessTypeName`, romanized company
  names via `companyName` (ECON-T007), and a news design to propose to the owner
  before shipping it (ECON-T008).
- The native holdings window, chart controls and `SEC_icon.bmp` remain P8-16
  presentation. Native, optional and P8-exit credit are not claimed.
