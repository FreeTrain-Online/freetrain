#!/usr/bin/env python3
"""Reconcile P8-27 economy delivery without rewriting the historical P8-01/P8-02 reviews.

The P8-01 source review, the P8-01 translation scope and the P8-02 fixtures are immutable
source specifications. This script overlays the current runtime evidence on them: every
declaration, control, decision, data record, random stream, clock registration, booking
call, resource, source literal and catalog string is resolved to a delivered mechanism or
to a named owner. It imports no production code and runs nothing; it only reads files,
so a binding names an executable witness and never claims that the witness ran. Fresh
execution is recorded separately in doc/parity/economy-delivery-results.json.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from plugin_localizations import catalog_views

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'doc/parity/economy-delivery.json'


def read(path):
    return json.loads((ROOT / path).read_bytes())


def text(path):
    return (ROOT / path).read_text(encoding='utf-8')


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


SIM = 'src/FreeTrain.Online.Simulation/'
SES = 'src/FreeTrain.Online.Session/'
CON = 'src/FreeTrain.Online.Contracts/'
CS = 'tests/FreeTrain.Online.Tests/'
UI = 'web/src/'
UT = 'web/tests/'
BR = 'web/tests/browser/'
DOC = 'doc/web-parity-economy-'
CONTENT = 'content/localization/exav-stable-bundled/'

# Production consumers, focused .NET/client tests, browser witnesses and slice reports for
# each P8-01 operation. Existence closes the binding. No live-file hashes are recorded, so
# ordinary later edits cannot break --check; point-in-time hashes live in the results file.
BINDINGS = {
    'ledger': [SIM + 'ConstructionAccounting.cs', SIM + 'EconomyState.cs', SIM + 'EconomyScheduler.cs', SES + 'EconomySession.cs',
               SES + 'QuoteValidation.cs', 'src/FreeTrain.Online.Persistence/EconomyWire.cs', CON + 'EconomyContracts.cs',
               UI + 'lib/economy-edit.ts', UI + 'lib/economy-state.ts', CS + 'EconomyStateTests.cs', CS + 'EconomySchedulerTests.cs',
               CS + 'EconomyPersistenceTests.cs', CS + 'AccountJournalTests.cs', CS + 'MoneyLimitTests.cs',
               CS + 'RegisteredBookingTests.cs', UT + 'economy-state.test.ts', BR + 'registered-contributions.spec.ts',
               DOC + 'state.md', DOC + 'scheduler.md', DOC + 'transport.md', DOC + 'registrations.md'],
    'reports': [SES + 'AccountReportSession.cs', UI + 'AccountSummary.svelte', UI + 'lib/account-report.ts',
                CS + 'AccountReportTests.cs', UT + 'account-report.test.ts', BR + 'account-summary.spec.ts', DOC + 'report.md'],
    'histories': [SES + 'AccountReportSession.cs', UI + 'AccountSummary.svelte', UI + 'lib/account-report.ts',
                  CS + 'AccountHistoryTests.cs', UT + 'account-history.test.ts', BR + 'account-history.spec.ts', DOC + 'history.md'],
    'bankruptcy': [SES + 'BankruptcySession.cs', SIM + 'ConstructionAccounting.cs', UI + 'BankruptcySettings.svelte',
                   UI + 'lib/bankruptcy.ts', CS + 'BankruptcyTests.cs', UT + 'bankruptcy.test.ts', BR + 'bankruptcy.spec.ts',
                   DOC + 'bankruptcy.md'],
    'balance-sheet': [SIM + 'BalanceSheet.cs', UI + 'BalanceSheet.svelte', UI + 'lib/balance-sheet.ts', CS + 'BalanceSheetTests.cs',
                      UT + 'balance-sheet.test.ts', BR + 'balance-sheet.spec.ts', 'scripts/economy-balance-sheet.py',
                      'doc/parity/economy-balance-sheet.json', DOC + 'balance-sheet.md'],
    'subsidiary-market': [SIM + 'SubsidiaryTrading.cs', SIM + 'CityValuation.cs', UI + 'SubsidiaryMarket.svelte',
                          UI + 'lib/subsidiary-market.ts', CS + 'SubsidiaryMarketTests.cs', CS + 'SubsidiaryMarketWindowTests.cs',
                          UT + 'subsidiary-market.test.ts', BR + 'subsidiary-market.spec.ts', DOC + 'subsidiaries.md', DOC + 'market.md'],
    'bank': [SIM + 'BankCounter.cs', SES + 'BankSession.cs', UI + 'BankCounter.svelte', UI + 'BankInstrumentTable.svelte',
             UI + 'Bankbook.svelte', UI + 'lib/bank-counter.ts', CS + 'BankCounterTests.cs', CS + 'BankCounterWindowTests.cs',
             UT + 'bank-counter.test.ts', BR + 'bank.spec.ts', 'scripts/economy-bank-decisions.py', 'scripts/economy-bank-timers.py',
             'doc/parity/economy-bank-decisions.json', 'doc/parity/economy-bank-timers.json', DOC + 'bank.md', DOC + 'bank-counter.md'],
    'stocks': [SIM + 'StockEconomy.cs', SIM + 'StockTrading.cs', SES + 'StockSession.cs', UI + 'StockMarket.svelte',
               UI + 'StockChart.svelte', UI + 'StockHoldings.svelte', UI + 'lib/stock-market.ts', UI + 'lib/stock-market-catalog.ts',
               UI + 'lib/stock-catalog.ts', 'src/FreeTrain.Online.Content/PreparedStockMarket.cs',
               'src/FreeTrain.Online.Content/StockMarketProfiles.cs', CS + 'PreparedStockMarketTests.cs', CS + 'StockEconomyTests.cs',
               CS + 'StockTradingTests.cs', CS + 'StockMarketWindowTests.cs', UT + 'stock-market.test.ts',
               UT + 'stock-market-catalog.test.ts', BR + 'stock-market.spec.ts', 'scripts/content_stock_market.py',
               'scripts/check-stock-market-content.py', 'scripts/economy-stock-traces.py', 'doc/parity/economy-stock-traces.json',
               DOC + 'stock-content.md', DOC + 'stock-simulation.md', DOC + 'stock-trading.md', DOC + 'stock-panels.md'],
    'stadium': [SIM + 'CityConstruction.cs', SIM + 'EconomyScheduler.cs', SIM + 'Population.cs', SES + 'FixedCitySession.cs',
                UI + 'StadiumControls.svelte', UI + 'StadiumProperties.svelte', UI + 'lib/stadium-edit.ts',
                UI + 'lib/stadium-properties.ts', CS + 'StadiumConstructionTests.cs', CS + 'StadiumSeasonTests.cs',
                CS + 'StadiumPropertiesTests.cs', CS + 'StadiumServiceTests.cs', UT + 'stadium.test.ts',
                UT + 'stadium-properties.test.ts', BR + 'stadium.spec.ts', BR + 'stadium-properties.spec.ts',
                BR + 'stadium-service.spec.ts', 'scripts/economy-stadium-traces.py', 'scripts/economy-stadium-service.py',
                'scripts/check-stadium-localization.py', 'doc/parity/economy-stadium-traces.json',
                'doc/parity/economy-stadium-service.json', CONTENT + 'stadium-en.json', DOC + 'stadium-construction.md',
                DOC + 'season.md', DOC + 'stadium-properties.md', DOC + 'stadium-service.md'],
    'options-boundary': [UI + 'lib/game-ui.ts', UI + 'BankruptcySettings.svelte', DOC + 'registrations.md',
                         'doc/parity/registered-contributions.json'],
}
# Integrated witnesses shared by every economy operation (P8-23..26).
INTEGRATION = [CS + 'IntegratedEconomyScenarioTests.cs', CS + 'EconomyRegressionTests.cs', CS + 'EconomyContinuationTests.cs',
               CS + 'EconomyCapacityTests.cs', BR + 'integrated-economy.spec.ts', BR + 'economy-multiplayer.spec.ts',
               BR + 'economy-continuation.spec.ts', BR + 'economy-capacity.spec.ts', 'scripts/economy-integrated-scenario.py',
               'scripts/summarize-economy-capacity.py', 'doc/parity/economy-integrated-scenario.json',
               'doc/parity/economy-capacity-results.json', DOC + 'integrated.md', DOC + 'regression.md', DOC + 'continuation.md',
               DOC + 'capacity.md']

DELIVERY = {
    'ledger': 'P8-03..05 detached domain, bounded transport and authority (Save 14/protocol 17 today); P8-22 booking closure',
    'reports': 'P8-06 bundled browser/portable', 'histories': 'P8-07 bundled browser/portable',
    'bankruptcy': 'P8-08 bundled browser/portable', 'balance-sheet': 'P8-21 bundled browser/portable',
    'subsidiary-market': 'P8-09 domain/session; P8-10 bundled browser/portable',
    'bank': 'P8-11 domain/session; P8-12 bundled browser/portable',
    'stocks': 'P8-13 content preparation; P8-14/P8-15 domain/session; P8-16 bundled browser/portable',
    'stadium': 'P8-17 bundled browser/portable; P8-18 domain/session; P8-19/P8-20 bundled browser/portable',
    'options-boundary': 'P8-08 bankruptcy tab; P9 final options, appearance and action map; P1/P10 native/desktop remainder',
}

# Decisions after the 32 recorded in the P8-01 review, taken from the contract addenda.
# Each id must appear in doc/web-parity-economy-contract.md; the status is the addendum's.
ADDENDA = [
    ('ECON-D033', 'owner-directed-correction', ['ledger', 'reports', 'bank', 'stocks', 'balance-sheet'], 'P8-03 money limit'),
    ('ECON-D034', 'owner-directed-correction', ['stadium'], 'P8-03 detached state; P8-18 traces'),
    ('ECON-D035', 'owner-directed-correction', ['bank'], 'P8-11'),
    ('ECON-D036', 'owner-directed-correction', ['bank'], 'P8-11'),
    ('ECON-D037', 'existing-plan-adaptation', ['stocks'], 'P8-14'),
    ('ECON-D038', 'owner-directed-correction', ['stocks'], 'P8-16'),
    ('ECON-D039', 'existing-plan-adaptation', ['stocks'], 'P8-16'),
    ('ECON-D040', 'owner-directed-correction', ['stocks'], 'P8-16'),
    ('ECON-D041', 'owner-decision', ['balance-sheet', 'bank'], 'P8-21'),
    ('ECON-D042', 'owner-decision', ['balance-sheet'], 'P8-21'),
    ('ECON-F006', 'retain-source', ['stadium'], 'P8-17 removal booking'),
]

# Source clock registrations: the production token that implements each one.
CALLBACKS = {
    'subsidiary-reprice': (SIM + 'CityConstruction.cs', r'SubsidiaryMarketSchedule\.Reprice'),
    'loan-due': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.LoanDue'),
    'loan-warning': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.LoanWarning'),
    'deposit-due': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.DepositDue'),
    'bank-status': (SIM + 'BankCounter.cs', r'public static BankStatus Status'),
    'stock-major': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.StockMajor'),
    'stock-minor': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.StockMinor'),
    'stock-status': (SIM + 'EconomyScheduler.cs', r'class StockMarketSchedule'),
    'stadium-decay': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.StadiumDecay'),
    'stadium-new-year': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.StadiumNewYear'),
    'stadium-game': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.GamePlay'),
    'stadium-record-timeout': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.GameTimeout'),
    'stadium-return-start': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.GameReturnStart'),
    'stadium-return-end': (SIM + 'EconomyScheduler.cs', r'EconomyHandlerKind\.GameReturnEnd'),
    'account-rollover': (SIM + 'ConstructionAccounting.cs', r'Rollover'),
}
# Saved or unsaved random streams reserved by the port (RandomStreams) per P8-01 stream id.
STREAMS = {'subsidiaries': 'subsidiaries', 'time-length': 'time-length', 'stock-economy': 'stock-economy',
           'stock-effects': 'stock-effects', 'stock-tables': 'stock-tables', 'stadium': 'stadium'}

# Source contributions: the registered-contribution route that closes each, and the browser
# destinations or UI keys that present it.
CONTRIBUTIONS = {
    '{8254AA45-A93B-4989-C477-3D3BD31F7A8D}': ('bank', 'panel', ['bankbook']),
    '{AD26D946-C86C-4904-C477-C79CDAAADBD6}': ('bank', 'menu entry', ['bankbook']),
    '{25FBD928-C82D-4EB3-C477-D08AC8A5504F}': ('stocks', 'panel', ['holdings']),
    '{7DA77890-54E8-43EB-C477-F9B7C7F6F31C}': ('stocks', 'menu entry', ['shares']),
    '{458C17B4-9426-4060-97B5-9A7090664175}': ('special-structures', 'special structure picker', ['stadium']),
    '{0EB17496-838E-43c8-941F-896EAF9396AF}': ('stadium', 'structure (not a development candidate)', ['stadium']),
    '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}': ('reports', 'account genre', ['accounts']),
    '{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}': ('reports', 'account genre', ['accounts']),
    '{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}': ('reports', 'account genre', ['accounts']),
    '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}': ('reports', 'account genre', ['accounts']),
    '{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}': ('reports', 'account genre', ['accounts']),
    '{12DB2C30-14B2-426D-B324-639BE17268C5}': ('reports', 'panel', ['accounts']),
    '{7A5AE360-0974-4e6a-A7BB-70A3906C406E}': ('subsidiaries', 'panel', ['market']),
}
# Catalog-text keys of those contributions whose browser wording is a UI label.
CONTRIBUTION_LABELS = {
    '{8254AA45-A93B-4989-C477-3D3BD31F7A8D}': ['bankbook'], '{AD26D946-C86C-4904-C477-C79CDAAADBD6}': ['bankbook'],
    '{25FBD928-C82D-4EB3-C477-D08AC8A5504F}': ['sharesHoldings'], '{7DA77890-54E8-43EB-C477-F9B7C7F6F31C}': ['sharesMarket'],
    '{458C17B4-9426-4060-97B5-9A7090664175}': ['stadiumTask'], '{0EB17496-838E-43c8-941F-896EAF9396AF}': ['stadiumTask'], '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}': ['accountGenreSoccerTeam'],
    '{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}': ['accountGenreRail'], '{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}': ['accountGenreRoad'],
    '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}': ['accountGenreSubsidiaries'], '{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}': ['accountGenreOthers'],
    '{12DB2C30-14B2-426D-B324-639BE17268C5}': ['accountSummary'], '{7A5AE360-0974-4e6a-A7BB-70A3906C406E}': ['subsidiaryMarket'],
}

# Content/plugin text resolvers use `.text` fields, not UI message keys.
STRING_METHODS = {'trim', 'length', 'split', 'replace', 'slice', 'startsWith', 'endsWith', 'includes', 'match'}
NOT_MESSAGES = {UI + 'lib/content-localization.ts', UI + 'lib/plugin-localization.ts'}
# Catalogs of fictional company data are content, not message tables.
CONTENT_TABLES = {UI + 'lib/stock-catalog.ts', UI + 'lib/stock-market-catalog.ts'}


def bound_files():
    files = sorted({p for paths in BINDINGS.values() for p in paths} | set(INTEGRATION))
    missing = [p for p in files if not (ROOT / p).is_file()]
    assert not missing, f'Missing witness binding: {missing}'
    return files


def ui_keys(english, japanese):
    result = {}
    for operation, paths in BINDINGS.items():
        keys = set()
        for path in paths:
            if path.endswith('.svelte') or (path.startswith(UI + 'lib/') and path.endswith('.ts')
                                              and path not in NOT_MESSAGES | CONTENT_TABLES):
                body = text(path)
                keys |= set(re.findall(r'\btext\.([A-Za-z][A-Za-z0-9_]*)', body))
                for index in re.findall(r'\btext\[([^\[\]]*)\]', body):
                    # Only branch results are keys; comparison operands (`action==='sell'`) are not.
                    keys |= set(re.findall(r"(?:^|[?:])\s*['\"]([A-Za-z][A-Za-z0-9_]*)['\"]", index.strip()))
        keys -= STRING_METHODS
        missing = sorted(k for k in keys if not (english.get(k) and japanese.get(k)))
        assert not missing, f'Missing bilingual UI wording for {operation}: {missing}'
        result[operation] = sorted(keys)
    return result


def contributions(review, registered, ui_body, english, japanese):
    routes = {r['id']: r for r in registered['routes']}
    rows = []
    for row in review['contributions']:
        sc = row['sourceContribution']
        identity = sc['contributionId']
        assert identity in CONTRIBUTIONS, f'Unbound economy contribution {identity}'
        route, kind, destinations_ = CONTRIBUTIONS[identity]
        assert routes[route]['closure'] == 'runtime', f'Route {route} is not runtime-closed'
        for key in destinations_:
            assert re.search(rf"^\s*{re.escape(key)}\s*:", ui_body, re.M), f'Unregistered destination {key}'
        labels = CONTRIBUTION_LABELS[identity]
        assert all(english.get(k) and japanese.get(k) for k in labels), f'Missing bilingual label for {identity}'
        rows.append(dict(id=identity, coverageId=sc['coverageId'], type=sc['contributionType'], operation=row['operation'],
                         owner=row['owner'], sourceSha256=sc['sourceSha256'], delivery='runtime-bound', kind=kind, route=route,
                         destinations=destinations_, labels=labels))
    assert len({r['id'] for r in rows}) == len(rows) == len(CONTRIBUTIONS)
    return rows


def actions(review):
    rows = []
    for x in review['actions']:
        assert x['operation'] in BINDINGS, x['operation']
        surfaces = [p for p in BINDINGS[x['operation']] if p.endswith('.svelte')]
        rows.append(dict(id=x['sourceAction']['id'], operation=x['operation'], owner=x['owner'],
                         controlContract=x['controlContract'], delivered=DELIVERY[x['operation']],
                         surfaces=surfaces or ['no direct control; consumed by bound runtime']))
    assert len({r['id'] for r in rows}) == len(rows)
    return rows


def decisions(review, contract):
    rows = []
    for x in review['decisions']:
        assert x['id'] in contract, f'Decision {x["id"]} is missing from the contract'
        rows.append(dict(id=x['id'], status=x['status'], operations=x['operations'], owner=x['owner'],
                         delivered=[DELIVERY[o] for o in x['operations']]))
    for identity, status, operations, owner in ADDENDA:
        assert identity in contract, f'Decision {identity} is missing from the contract'
        assert all(o in BINDINGS for o in operations), identity
        rows.append(dict(id=identity, status=status, operations=operations, owner=owner,
                         delivered=[DELIVERY[o] for o in operations]))
    assert len({r['id'] for r in rows}) == len(rows)
    return rows


def data_records(review, catalog):
    market = catalog['stockMarket']
    loaded = {(r['kind'], r['id']) for r in review['dataRecords'] if r['disposition'] == 'bundled-data-loaded-in-manifest-order'}
    prepared = {('business', x['id']) for x in market['businessTypes']} | {('company', x['id']) for x in market['companies']} | \
               {('define', x['id']) for x in market['events']}
    # events.xml defines are keyed s001.. in both; compare as sets of identity.
    assert loaded == prepared, f'Stock data records drift: {sorted(loaded ^ prepared)[:6]}'
    sourced = [r for r in review['dataRecords'] if r['disposition'] != 'bundled-data-loaded-in-manifest-order']
    assert {r['file'].rsplit('/', 1)[-1] for r in sourced} == {'sample.xml'}, 'Unexpected inactive stock data'
    assert market['counts'] == dict(businessTypes=39, companies=71, events=9), 'Stock market counts changed'
    assert not any(f['path'].endswith('sample.xml') for f in market['dataFiles']), 'sample.xml became distributed data'
    return [dict(file=r['file'], kind=r['kind'], id=r['id'], ordinal=r['ordinal'], owner=r['owner'],
                 delivery='prepared-catalog-record' if r['disposition'].startswith('bundled') else 'source-only-never-loaded')
            for r in review['dataRecords']]


STADIUM_RECIPE = '{0EB17496-838E-43c8-941F-896EAF9396AF}'
# Converted menu icons that no browser surface draws: assigned, never silently dropped.
UNDISPLAYED_ICONS = {
    'plugins/jp.co.tripod.chiname.financial.bank/bank_icon.bmp': 'bank',
    'plugins/jp.co.tripod.chiname.financial.stockmarket/SEC_icon.bmp': 'stocks'}


def art(catalog):
    """The stadium sheets close through the city recipe table; menu icons are assigned to P9."""
    city = read('doc/parity/city-delivery.json')
    recipe = next((r for r in city['geometryRecipes'] if r['id'] == STADIUM_RECIPE), None)
    assert recipe and recipe['ready'] > 0 and recipe['corrected'] == 0 and recipe['recipeStatus'] == 'ready', \
        'Stadium art has no drawable, uncorrected frame'
    sheets = {a['path']: a for a in catalog['assets']}
    stadium = ['trunk/plugins/org.kohsuke.freetrain.soccerStadium/stadium.bmp', 'trunk/plugins/org.kohsuke.freetrain.soccerStadium/stadium_n.bmp']
    assert all(sheets[p]['status'] == 'converted-surface' for p in stadium), 'Stadium sheet not converted'
    icons = []
    for path, operation in UNDISPLAYED_ICONS.items():
        asset = sheets['trunk/' + path]
        assert asset['status'] == 'converted-surface', f'Menu icon not converted {path}'
        icons.append(dict(path=path, operation=operation, sourceSha256=asset['sourceSha256'], delivery='converted-asset-not-displayed',
                          owner='P9 menu/toolbar icon adaptation (browser menus use shared window icons)'))
    return dict(stadium=dict(recipeId=STADIUM_RECIPE, frames=recipe['frames'], ready=recipe['ready'], invisible=recipe['invisible'],
                             corrected=recipe['corrected'], sheets=stadium, binding='city-delivery.json geometryRecipes'), menuIcons=icons)


def callbacks(review):
    ids = {c['id'] for c in review['callbacks']}
    assert ids == set(CALLBACKS), f'Callback closure: {sorted(ids ^ set(CALLBACKS))}'
    rows = []
    for c in review['callbacks']:
        path, token = CALLBACKS[c['id']]
        assert re.search(token, text(path)), f'Callback {c["id"]} has no production registration ({token} in {path})'
        rows.append(dict(id=c['id'], source=c['source'], owner=c['owner'], production=path, token=token))
    return rows


def streams(review):
    reserved = text(SIM + 'RandomStreams.cs')
    ids = {s['id'] for s in review['streams']}
    assert ids == set(STREAMS), f'Stream closure: {sorted(ids ^ set(STREAMS))}'
    rows = []
    for s in review['streams']:
        assert f'"{STREAMS[s["id"]]}"' in reserved, f'Random stream {s["id"]} is not reserved'
        rows.append(dict(id=s['id'], sourceSymbol=s['sourceSymbol'], saved=s['saved'], owner=s['owner'],
                         decisions=s['decisions'], reservedAs=STREAMS[s['id']]))
    return rows


def bookings(review, registered):
    table = registered['bookings']
    rows = []
    for b in review['sourceBookings']:
        rows.append(dict(source=b['source'], genre=b['genre'], call=b['call'], witnesses=[CS + 'RegisteredBookingTests.cs',
                                                                                         CS + 'IntegratedEconomyScenarioTests.cs']))
    assert table, 'Registered booking table is empty'
    callers = []
    for c in review['existingBookingCallers']:
        assert (ROOT / c['path']).is_file(), f'Booking caller moved: {c["path"]}'
        callers.append(dict(path=c['path'], genres=c['genres'], disposition=c['disposition']))
    return rows, callers


def resources(review, catalog):
    assets = {a['path']: a for a in catalog['assets']}
    rows = []
    for r in review['resources']:
        path = 'trunk/' + r['path']
        asset = assets.get(path)
        if r['path'].endswith('.resx'):
            assert asset is None, f'Desktop resource promoted to content {path}'
            delivery = 'inert-hashed-not-deserialized'
        elif asset is not None:
            assert asset['sourceSha256'] == r['sha256'], f'Resource hash drift {path}'
            delivery = 'converted-content-asset' if asset['status'] == 'converted-surface' else asset['status']
        else:
            delivery = 'inert-hashed-not-distributed'
        rows.append(dict(path=r['path'], sha256=r['sha256'], owner=r['owner'], delivery=delivery))
    return rows


SOURCE_TEXT = {
    'technical-or-format-literal': 'invariant-technical-reference',
    'diagnostic': 'typed-rejection-or-diagnostic-wording',
    'presentation-or-dynamic-wording': 'semantic-browser-adaptation',
}


def source_texts(locale, ui, english, japanese, stadium):
    stadium_by_path = {(v['sourcePath'], v['sourceKey']) for v in stadium['entries'].values()}
    rows = []
    for row in locale['sourceStrings']:
        t = row['sourceText']
        operation = row['operation']
        assert operation in BINDINGS, f'Unbound source text operation {operation}'
        disposition = SOURCE_TEXT[row['classification']]
        if disposition == 'semantic-browser-adaptation':
            assert ui[operation] or operation in {'ledger', 'stadium'}, operation
            if (t['path'], t['key']) in stadium_by_path:
                disposition = 'reviewed-stadium-text (stadium-en.json, EN/JA app keys)'
        rows.append(dict(key=t['key'], path=t['path'], line=t.get('line'), sourceSha256=t['sourceSha256'],
                         originalTextSha256=t['originalTextSha256'], classification=row['classification'],
                         operation=operation, owner=row['owner'], disposition=disposition))
    return rows


def catalog_texts(locale, stock, plugin_notes):
    by_source = {(v['sourcePath'], v['sourceKey']): k for k, v in stock['entries'].items()}
    excluded = {(v['sourcePath'], v['sourceKey']) for v in stock['excluded']}
    rows = []
    for row in locale['catalogStrings']:
        t = row['sourceText']
        result = dict(path=t['path'], key=t['key'], originalTextSha256=t['originalTextSha256'], operation=row['operation'],
                      owner=row['owner'], classification=row['classification'],
                      donorSha256=t['englishDonor']['sourceSha256'] if t.get('englishDonor') else None)
        plugin = t['path'].split('/')[2]
        field = re.match(r'plug-in/(title|author)\[0\]/text\(\)$', t['key'])
        identity = re.search(r'contribution:([^/]+)/', t['key'])
        key = (t['path'], t['key'])
        if field:
            note = plugin_notes.get(plugin, {}).get(field.group(1))
            assert note and note['original'] == t['originalText'] and note['text'].strip(), f'Missing plugin attribution {plugin}'
            result.update(mechanism='plugin-attribution', binding=f'{plugin}/{field.group(1)}')
        elif key in excluded:
            assert row['classification'] == 'inactive-source-reference'
            result.update(mechanism='inactive-source-never-loaded', binding='stock-market-en.json excluded (sample.xml, ECON-D021)')
        elif key in by_source:
            entry = stock['entries'][by_source[key]]
            assert entry['originalTextSha256'] == t['originalTextSha256'], f'Stock text source drift {by_source[key]}'
            assert entry['text'].strip(), f'Missing reviewed EN stock text {by_source[key]}'
            result.update(mechanism='reviewed-stock-text', binding=by_source[key])
        elif identity and identity.group(1) in CONTRIBUTION_LABELS:
            result.update(mechanism='feature-ui-label', binding=CONTRIBUTION_LABELS[identity.group(1)])
        else:
            raise AssertionError(f'Unbound catalog text {t["path"]} {t["key"]}')
        rows.append(result)
    return rows


def reconcile(catalog, english, japanese):
    review = read('doc/parity/economy-review.json')
    locale = read('doc/parity/economy-localization-review.json')
    fixtures = read('doc/parity/economy-fixtures.json')
    registered = read('doc/parity/registered-contributions.json')
    stock = read(CONTENT + 'stock-market-en.json')
    stadium = read(CONTENT + 'stadium-en.json')
    _, plugin_notes = catalog_views(catalog)
    contract = text('doc/web-parity-economy-contract.md')
    assert set(BINDINGS) == {x['id'] for x in review['operations']}, 'Operation closure'
    files = bound_files()
    ui = ui_keys(english, japanese)
    ui_body = text(UI + 'lib/game-ui.ts')
    scenarios = []
    for x in fixtures['scenarioBindings']:
        scenarios.append(dict(id=x['id'], expectedSha256=x['expectedSha256'], fixtures=x['fixtures'],
                              credit='implementing-slice runtime witnesses; inherited fixtures grant no execution credit by themselves'))
    assert {s['id'] for s in scenarios} == {s['id'] for s in review['scenarioBindings']}, 'Scenario closure'
    book_rows, callers = bookings(review, registered)
    reciprocal = {}
    section = text('doc/web-parity-actions.md')
    for x in review['operations']:
        listed = [r for r in x['requirements'] if r in section]
        assert listed == x['requirements'], f'Reciprocal MAN/DEV row lost an obligation: {x["id"]}'
        reciprocal[x['id']] = listed
    return dict(
        schemaVersion=1, slice='P8-27', authority=review['authority'],
        inputs=['doc/parity/economy-review.json', 'doc/parity/economy-localization-review.json', 'doc/parity/economy-fixtures.json',
                'doc/parity/registered-contributions.json', CONTENT + 'stock-market-en.json', CONTENT + 'stadium-en.json',
                'content/bundled-v2/source-index.json', 'web/src/locales/en/app.json', 'web/src/locales/ja/app.json',
                'src/FreeTrain.Online.Content/bundled-v2.json'],
        bindings={k: list(v) for k, v in BINDINGS.items()}, integration=list(INTEGRATION),
        operations=[dict(id=x['id'], historicalOwner=x['owner'], requirements=x['requirements'],
                         reciprocalRequirements=reciprocal[x['id']], workflows=x['workflows'], controls=x['controls'],
                         delivered=DELIVERY[x['id']]) for x in review['operations']],
        contributions=contributions(review, registered, ui_body, english, japanese),
        actions=actions(review), decisions=decisions(review, contract),
        dependencies=[dict(id=x['id'], owner=x['owner'], operations=x['operations'], contract=x['contract'])
                      for x in review['dependencies']],
        followUps=[dict(x) for x in review['followUps']],
        dataRecords=data_records(review, catalog), callbacks=callbacks(review), streams=streams(review),
        sourceBookings=book_rows, existingBookingCallers=callers, scenarios=scenarios,
        differenceBindings=[dict(x) for x in review['differenceBindings']],
        resources=resources(review, catalog), art=art(catalog),
        sourceTexts=source_texts(locale, ui, english, japanese, stadium),
        catalogTexts=catalog_texts(locale, stock, plugin_notes),
        meaningDecisions=locale['meaningDecisions'] + stock['meaningDecisions'] + stadium['meaningDecisions'],
        qualifications=[
            'Bindings identify executable witnesses; fresh runs and historical counts are recorded separately in the delivery report.',
            'P9 final action-map/help closure, P10 historical imports and P11 year-scale soak and capacity misses (ECON-CAP-001..004) remain open.',
            'Real-world brand names in stock company data stay romanized parodies until POST-BRANDS.',
            'Original-runtime/native/human fidelity is not accepted; synthetic source/prepared mounts grant no real optional-suite acceptance.'])


def generate():
    return reconcile(read('src/FreeTrain.Online.Content/bundled-v2.json'), read('web/src/locales/en/app.json'),
                     read('web/src/locales/ja/app.json'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    result = generate()
    data = json.dumps(result, ensure_ascii=False, indent=2) + '\n'
    if args.check:
        assert OUTPUT.read_text(encoding='utf-8') == data, 'P8 delivery evidence drift; regenerate and review'
    else:
        OUTPUT.write_text(data, encoding='utf-8')
    print('P8-27: %d operations, %d declarations, %d actions, %d decisions, %d data records, %d source texts, %d catalog texts, '
          '%d resources reconciled' % tuple(len(result[k]) for k in (
              'operations', 'contributions', 'actions', 'decisions', 'dataRecords', 'sourceTexts', 'catalogTexts', 'resources')))
