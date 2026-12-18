#!/usr/bin/env python3
"""P8-13 preparation checks for the bundled stock market data.

Binds the prepared catalog's `stockMarket` section to the pinned sources, to P8-01's
data/text review and to P8-02's independent fixtures, and checks the EN/JA text
classification overlay. Read-only. --source-root additionally re-reads the data
files and manifest from the original Git objects.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
CATALOGS = (ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json', ROOT / 'web/public/content/bundled-v2/catalog.json')
OVERLAY = ROOT / 'content/localization/exav-stable-bundled/stock-market-en.json'
DIRECTORY = 'trunk/plugins/jp.co.tripod.chiname.financial.stockmarket/'
EXPECTED_COUNTS = dict(businessTypes=39, companies=71, events=9)
CLASSIFICATIONS = {'catalog-presentation', 'fictional-proper-noun', 'source-debug-message', 'message-composition',
                   'unreachable-fallback', 'non-presentation-identifier', 'plugin-metadata', 'attribution-or-link'}
STATUSES = {'wording-reviewed', 'retained-source-name', 'not-presented', 'delegated'}
JAPANESE = re.compile(r'[぀-ヿ㐀-鿿＀-￯]')
DATA_FAMILIES = ('stockCompanies', 'stockCreation', 'stockEventFlows')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def read(name):
    return json.loads((ROOT / 'doc/parity' / name).read_text())


def oracle_rows(market):
    """The catalog in the P8-02 oracle's record shape."""
    types = [dict(id=t['id'], fixed=t['accountFixed'], scale=t['marketScale'], cycle=t['cycle'], amp=t['amplitude'],
                  depend=t['exDependency'], progress=t['progressivity'], wb=t['weights']['brand'],
                  wm=t['weights']['marketing'], wq=t['weights']['quality']) for t in market['businessTypes']]
    companies = [dict(id=c['id'], type=c['type'], sales=c['sales'], **c['capacity'],
                      total=c['stock']['total'], share=c['stock']['share']) for c in market['companies']]
    return types, companies


def event_flows(oracle, market, case_input):
    """EconomicalEvent.execute over the prepared tree: RandomTable draws on stock-tables
    before each SingleEffect's dispersion draw on stock-effects (ECON-D020)."""
    event = next(e for e in market['events'] if e['id'] == case_input['event'])
    rnd, applications = oracle.Stream(case_input['draws']), []
    pools = dict(business=market['businessTypes'], company=market['companies'])

    def pick(branches):
        return branches[oracle.pick_branch([b['weight'] for b in branches],
                                           rnd.int('stock-tables', sum(b['weight'] for b in branches)))]

    def targets(rows):
        # A one-element ArrayedTarget collapses to its element; arrays hold single targets only.
        return enumerate_one(rows[0]) if len(rows) == 1 else [single(t) for t in rows]

    def single(t):
        require(t['kind'] in ('economy', 'business', 'company'), 'Random target in a target array')
        return (t['kind'], t.get('rid'))

    def enumerate_one(t):
        if t['kind'] != 'randomTarget':
            return [single(t)]
        if 'forEach' in t:
            pool = pools[t['forEach']]
            return [(t['forEach'], pool[rnd.int('stock-tables', len(pool))]['id'])]
        return targets(pick(t['branches'])['targets'])

    def effect(e, rows):
        if e['kind'] == 'randomEffect':
            for inner in pick(e['branches'])['effects']:
                effect(inner, rows)
            return
        resolved = targets(rows)
        v = e['value'] + rnd.two('stock-effects', 100) * e['dispersion'] / 100
        for kind, rid in resolved:
            applications.append(dict(target=kind, rid=rid, field=e['field'], by=e['by'], v=v, days=e['days']))

    def actions(rows):
        for a in rows:
            if a['kind'] == 'randomAction':
                actions(pick(a['branches'])['actions'])
            else:
                for e in a['effects']:
                    effect(e, a['targets'])

    actions(event['actions'])
    require(event['followEvents'] is None, 'Follow events need a fixture before they can be checked')
    return dict(random=rnd.finish(), applications=applications)


def descriptions(prefix, rows):
    for k, a in enumerate(rows):
        if a['kind'] == 'action':
            if a['description'] is not None:
                yield f'{prefix}/{k}/description', a['description']
        else:
            for b, branch in enumerate(a['branches']):
                yield from descriptions(f'{prefix}/{k}/branches/{b}/actions', branch['actions'])


def check_overlay(market):
    overlay = json.loads(OVERLAY.read_text())
    locale = read('economy-localization-review.json')
    require(overlay['schemaVersion'] == 1 and overlay['slice'] == 'P8-13' and overlay['packId'] == 'exav-stable-bundled' and
            overlay['sourceRevision'] == locale['authority']['revision'] and overlay['sourceLocale'] == 'ja', 'Overlay identity')
    require([d['id'] for d in overlay['meaningDecisions']] == ['ECON-T007', 'ECON-T008', 'ECON-T009'] and
            all(d['owner'] and d['decision'] for d in overlay['meaningDecisions']), 'Meaning decision drift')
    entries = overlay['entries']
    expected = {f"business/{t['id']}/name": t['name'] for t in market['businessTypes']}
    expected |= {f"company/{c['id']}/name": c['name'] for c in market['companies']}
    for e in market['events']:
        expected |= dict(descriptions(f"event/{e['id']}/actions", e['actions']))
    data_keys = {k for k in entries if k.split('/')[0] in ('business', 'company', 'event')}
    require(data_keys == expected.keys(), 'Data text coverage drift: ' + str(sorted(data_keys ^ expected.keys())))
    files = {f['path']: f['sourceSha256'] for f in market['dataFiles']}
    rows = {(r['sourceText']['path'], r['sourceText']['key']): r for r in locale['catalogStrings'] + locale['sourceStrings']}
    bound = set()
    for key, e in entries.items():
        require(e['classification'] in CLASSIFICATIONS and e['status'] in STATUSES and e['owner'], 'Unclassified: ' + key)
        require(sha(e['original'].encode()) == e['originalTextSha256'], 'Original hash drift: ' + key)
        if key in expected:
            require(e['original'] == expected[key] and e['sourceSha256'] == files[e['sourcePath']], 'Stale data text: ' + key)
        row = rows.get((e['sourcePath'], e['sourceKey']))
        require(e['inP801Review'] == (row is not None), 'P8-01 binding flag drift: ' + key)
        if row:
            bound.add((e['sourcePath'], e['sourceKey']))
            require(row['sourceText']['originalText'] == e['original'] and row['sourceText']['sourceSha256'] == e['sourceSha256'],
                    'P8-01 text drift: ' + key)
        text = e['text']
        if e['status'] == 'retained-source-name':
            require(text == e['original'], 'Retained name changed: ' + key)
        elif e['status'] in ('wording-reviewed', 'not-presented'):
            require(isinstance(text, str) and text.strip() and not JAPANESE.search(text), 'Missing/unreviewed English: ' + key)
            require(text.count('%target%') == e['original'].count('%target%'), 'Placeholder drift: ' + key)
    title = market['pluginId']
    catalog = json.loads(CATALOGS[0].read_text())
    translated = catalog['localizations'][title]['locales']['en']['title']['text']
    require(entries['manifest/plugin-title']['text'] == translated, 'Delegated plugin title drift')
    # Company names are romanized proper nouns (ECON-T007); business types are translated (ECON-T009).
    require(all(entries[f"company/{c['id']}/name"]['status'] == 'wording-reviewed' and
                entries[f"company/{c['id']}/name"]['classification'] == 'fictional-proper-noun' and
                re.fullmatch(r"[A-Za-z][A-Za-z'& -]*", entries[f"company/{c['id']}/name"]['text'])
                for c in market['companies']) and
            all(entries[f"business/{t['id']}/name"]['status'] == 'wording-reviewed' for t in market['businessTypes']),
            'Classification policy drift')
    stock_rows = {k for k in rows if k[0].startswith(DIRECTORY) and (k[0].endswith('.xml') or k in bound)}
    excluded = {(r['sourcePath'], r['sourceKey']) for r in overlay['excluded']}
    require(all(r['sourcePath'] == DIRECTORY + 'sample.xml' and r['status'] == 'excluded-inert' for r in overlay['excluded']),
            'Excluded text outside sample.xml')
    require(stock_rows == bound | excluded and not bound & excluded, 'P8-01 stock text coverage drift: ' +
            str(sorted(stock_rows ^ (bound | excluded))))
    unbound = sorted(k for k, e in entries.items() if not e['inP801Review'])
    require(unbound == ['company/7741/name', 'company/9432/name'], 'Unexpected P8-01 additions: ' + str(unbound))
    return dict(entries=len(entries), p801Rows=len(bound), additions=len(unbound), excluded=len(excluded),
                translated=sum(e['status'] == 'wording-reviewed' for e in entries.values()),
                retained=sum(e['status'] == 'retained-source-name' for e in entries.values()))


def check(source_root=None):
    raw = [p.read_bytes() for p in CATALOGS]
    require(raw[0] == raw[1], 'Server/browser catalog drift')
    market = json.loads(raw[0])['stockMarket']
    require(market['counts'] == EXPECTED_COUNTS and {k: len(market[k]) for k in EXPECTED_COUNTS} == EXPECTED_COUNTS,
            'Stock denominator drift (ECON-D021)')
    require(market['settings'] == dict(businessHour=dict(open=9, close=17),
            eventSpans=dict(text='1,2,4,8,10,20,30', slots=[0, 30, 20, 10, 8, 4, 2, 1]), debug=False), 'Settings drift')
    require([f['file'] for f in market['dataFiles']] == ['typelist.xml', 'companies.xml', 'events.xml'] and
            [f['path'] for f in market['excludedFiles']] == [DIRECTORY + 'sample.xml'], 'Load order/exclusion drift')
    # P8-01: source hashes and data records in manifest order.
    review = read('economy-review.json')
    hashes = {r['path']: r['sha256'] for r in review['sourceReviews']}
    for f in market['dataFiles'] + market['excludedFiles']:
        require(hashes['plugins/' + f['path'].split('/plugins/', 1)[1]] == f['sourceSha256'], 'Source hash drift: ' + f['path'])
    loaded = [r for r in review['dataRecords'] if r['disposition'] == 'bundled-data-loaded-in-manifest-order']
    require([(r['id'], r['name'], r['cycle'], r['amplitude']) for r in loaded if r['kind'] == 'business'] ==
            [(t['id'], t['name'], t['cycle'], t['amplitude']) for t in market['businessTypes']], 'Business record drift')
    require([(r['id'], r['name'], r['type'], r['total'], r['share']) for r in loaded if r['kind'] == 'company'] ==
            [(c['id'], c['name'], c['type'], c['stock']['total'], c['stock']['share']) for c in market['companies']],
            'Company record drift')
    require([r['id'] for r in loaded if r['kind'] == 'define'] == [e['id'] for e in market['events']], 'Event record drift')
    # P8-02's independent parser reads the same records from the source XML.
    oracle = load('economy_fixtures', ROOT / 'scripts/economy-fixtures.py')
    types, companies = oracle_rows(market)
    parsed = oracle.stock_data(source_root)
    require(parsed[0] == types and parsed[1] == companies, 'Prepared data differs from the P8-02 parser')
    # P8-02 fixtures recomputed from the prepared catalog alone.
    oracle.stock_data = lambda source_root=None: (types, companies, None)
    fixtures = json.loads((ROOT / 'doc/parity/economy-fixtures.json').read_text())
    cases = 0
    for family in DATA_FAMILIES:
        for case in fixtures['groups'][family]['cases']:
            actual = (event_flows(oracle, market, case['input']) if family == 'stockEventFlows'
                      else oracle.EVALUATORS[family](case['input']))
            require(oracle.equal(actual, case['expected']), f'Fixture mismatch {family}/{case["id"]}')
            cases += 1
    archive = None
    if source_root:
        revision = review['authority']['revision']
        for f in market['dataFiles'] + market['excludedFiles'] + [dict(path=market['sourcePath'],
                                                                      sourceSha256=hashes['plugins/' + market['sourcePath'].split('/plugins/', 1)[1]])]:
            blob = subprocess.check_output(['git', '-C', str(source_root), 'show', f'{revision}:{f["path"]}'])
            require(sha(blob) == f['sourceSha256'], 'Archive drift: ' + f['path'])
        archive = revision
    return dict(counts=market['counts'], fixtureCases=cases, overlay=check_overlay(market), archive=archive)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', required=True)
    parser.add_argument('--source-root', type=Path)
    args = parser.parse_args()
    print(json.dumps(check(args.source_root), sort_keys=True))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, KeyError, OSError, subprocess.CalledProcessError) as error:
        print('Stock market content error: ' + str(error), file=sys.stderr)
        sys.exit(1)
