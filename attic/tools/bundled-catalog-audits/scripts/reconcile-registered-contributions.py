#!/usr/bin/env python3
"""Read-only P8-22 check of the registered-contribution closure.

doc/parity/registered-contributions.json closes every bundled ExAV registration
(menus, docking content, special structures, account genres, options, manifest
settings and data files) against a runtime implementation or a named owner
decision. This script checks that closure without importing production code:

* every one of the 46 P0-03 consumer routes and every one of the 483 ledger
  contributions (482 declared plus one generated child) resolves to a closure,
  through the P5/P6/P7 and BGM delivery records where they bind it, or through this record;
  a later delivery record may supersede an earlier one's class for a contribution only
  by naming that record and class, which must match (the BGM record supersedes the P6
  station record's deferred-P2-audio class, leaving the P6 record unchanged);
* every exception (removed, deferred, excluded, source-only, assigned) names its
  owner, and no in-scope gameplay contribution is left without an implementation;
* every cited production file, witness and document exists, and every browser
  destination is a registered entry of web/src/lib/game-ui.ts;
* the P4-P7 booking table assigns each production operation one source genre and
  never also lists it as making no booking;
* the bookings scenario save reports, per genre and period, the sums its journal
  gives when each entry's genre is re-derived from its operation (never read from
  the save), and those sums are the record's.

With --source-root (the original-Git ExAV archive) it also re-derives, from the
pinned blobs alone: every plugin.xml contribution type and ID, the bank and stock
<settings> values and <data> files, and every AccountGenre/AccountManager booking
call site, which must be in exactly one booking row, the P8 sources or the
reviewed unreachable list, with the genre the row names.
"""
import argparse
import hashlib
import json
import re
import subprocess
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/registered-contributions.json'
LEDGER = ROOT / 'doc/parity/exav-ledger.json'
ACTIONS = ROOT / 'doc/parity/exav-action-review.json'
GAME_UI = ROOT / 'web/src/lib/game-ui.ts'
DELIVERIES = {
    'doc/parity/train-delivery.json': {'registered-gameplay': 'runtime', 'adapted-browser-action-or-infrastructure': 'runtime',
                                       'owner-removed-2026-11-07': 'owner-removed'},
    'doc/parity/station-delivery.json': {'runtime-bound': 'runtime', 'deferred-P2-audio': 'owner-deferred'},
    'doc/parity/city-delivery.json': {'runtime-bound': 'runtime', 'browser-adaptation': 'runtime', 'reviewed-empty': 'empty-extension'},
    # OWNER-BGM-2026-12-15: the three bundled bgm contributions as rendered recordings (scripts/reconcile-bgm-delivery.py).
    'doc/parity/bgm-delivery.json': {'runtime-bound': 'runtime'},
}
IMPLEMENTED = {'runtime', 'empty-extension', 'support'}
GENRES = ('RailService', 'RoadService', 'Subsidiaries', 'Others', 'SoccerTeam')
GENRE_IDS = {'{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}': 'RailService', '{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}': 'RoadService',
             '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}': 'Subsidiaries', '{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}': 'Others',
             '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}': 'SoccerTeam'}
PERIODS = ('today', 'yesterday', 'thisMonth', 'lastMonth', 'thisYear', 'lastYear')
DAY, YEAR = 24 * 60, 365 * 24 * 60
MONTH_DAYS = (31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31)
BOOKING_CALL = re.compile(r'(?:AccountGenre\.(RAIL_SERVICE|ROAD_SERVICE|SUBSIDIARIES|OTHERS)\.(?:spend|earn)\s*\(|'
                          r'AccountManager\.theInstance\.(?:spend|earn)\s*\()')


def require(ok, message):
    if not ok:
        raise SystemExit('registered-contributions: ' + message)


def load(path):
    return json.loads(Path(path).read_text(encoding='utf-8'))


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


def registry_ids():
    text = GAME_UI.read_text(encoding='utf-8')
    block = text[text.index('export const registry = {'):text.index('} as const satisfies Record<string, Descriptor>;')]
    return set(re.findall(r"^\s*'?([A-Za-z][\w-]*)'?\s*:", block, re.M))


def resolve(record, actions, deliveries, superseded=frozenset()):
    """Closure of every contribution: (coverageId, type, route, closure, owner, boundBy)."""
    routes = {r['id']: r for r in record['routes']}
    out = []
    for c in actions['contributions']:
        route = routes.get(c['consumerRoute'])
        require(route is not None, f"contribution {c['coverageId']} has no route closure")
        closure, owner, bound = route['closure'], route.get('owner'), 'doc/parity/registered-contributions.json#' + route['id']
        for o in record['overrides']:
            if o.get('type') == c['contributionType'] and o.get('contributionId', c['contributionId']) == c['contributionId']:
                closure, owner = o['closure'], o['owner']
        for path, classes in deliveries.items():
            if c['coverageId'] in classes and (path, c['coverageId']) not in superseded:
                delivered = classes[c['coverageId']]
                # A delivery record refines an implemented route (an empty generic
                # choice); an exception it records must be this record's exception.
                require(delivered == closure or delivered in IMPLEMENTED and closure in IMPLEMENTED,
                        f"{c['coverageId']}: {path} delivers {delivered} but the closure is {closure}")
                closure, bound = delivered, path
        if c['scope'] == 'excluded':
            require(closure == 'owner-excluded', f"excluded {c['coverageId']} must be owner-excluded, not {closure}")
        out.append({'coverageId': c['coverageId'], 'type': c['contributionType'], 'route': c['consumerRoute'],
                    'closure': closure, 'owner': owner, 'boundBy': bound})
    return out


def delivery_classes():
    """Per record, coverageId -> closure; and the (record, coverageId) classes a later record supersedes."""
    out, raw, superseded = {}, {}, set()
    for path, mapping in DELIVERIES.items():
        doc = load(ROOT / path)
        classes, raw[path] = {}, {}
        for c in doc['contributions']:
            require(c['delivery'] in mapping, f"{path}: unknown delivery class {c['delivery']}")
            classes[c['coverageId']] = mapping[c['delivery']]
            raw[path][c['coverageId']] = c['delivery']
            if 'supersedes' in c:
                earlier, cls = c['supersedes']['record'], c['supersedes']['delivery']
                require(earlier in raw and earlier != path, f"{path}: {c['coverageId']} supersedes an unknown or later record {earlier}")
                require(raw[earlier].get(c['coverageId']) == cls,
                        f"{path}: {c['coverageId']} supersedes {earlier} {cls}, which that record does not deliver")
                superseded.add((earlier, c['coverageId']))
        out[path] = classes
    return out, superseded


def check_owner(record, item, where):
    owner = item.get('owner')
    require(isinstance(owner, str) and owner.strip(), f'{where}: an exception must name its owner')
    if owner.startswith('OWNER-'):
        require(owner in record['owners'], f'{where}: unknown owner decision {owner}')


def check_files(item, where):
    for key, label in (('production', 'production'), ('witnesses', 'witness'), ('docs', 'document')):
        for path in item.get(key, []):
            require((ROOT / path).is_file(), f'{where}: missing {label} {path}')


def check_structure(record, actions):
    kinds = record['closureKinds']
    require(set(kinds) == {'runtime', 'support', 'empty-extension', 'owner-removed', 'owner-deferred', 'owner-excluded', 'source-only', 'assigned'},
            'closure kinds changed')
    for entry in record['inputs']:
        require(sha(entry['path']) == entry['sha256'], f"input {entry['path']} changed; re-review the closure")
    ids = [r['id'] for r in record['routes']]
    require(len(ids) == len(set(ids)), 'duplicate route closure')
    require(set(ids) == set(actions['consumerRoutes']), 'route closures differ from the P0-03 consumer routes: '
            + str(sorted(set(ids) ^ set(actions['consumerRoutes']))))
    registry = registry_ids()
    for r in record['routes']:
        where = 'route ' + r['id']
        require(r['closure'] in kinds, f"{where}: unknown closure {r['closure']}")
        if r['closure'] in ('runtime', 'empty-extension'):
            require(r.get('production') and r.get('witnesses') and r.get('slices'), f'{where}: an implementation needs production, witnesses and slices')
        elif r['closure'] != 'support':
            check_owner(record, r, where)
        check_files(r, where)
        for d in r.get('destinations', []):
            require(d in registry, f'{where}: {d} is not a registered browser entry')
        for rest in r.get('remaining', []):
            check_owner(record, rest, where + ' remaining')
            if 'decision' in rest:
                require(rest['decision'] in record['owners'], f"{where}: unknown decision {rest['decision']}")
        if 'deliveryRecord' in r:
            require(r['deliveryRecord'] in DELIVERIES, f"{where}: unknown delivery record {r['deliveryRecord']}")
    for o in record['overrides']:
        require(o['closure'] in kinds and o['closure'] not in IMPLEMENTED, 'an override must be an owned exception')
        check_owner(record, o, 'override ' + o.get('contributionId', o['type']))
    runtime_ids = {r['id'] for r in actions['runtimeRegistrations']}
    require({r['id'] for r in record['runtimeRegistrations']} == runtime_ids, 'runtime registrations differ from the P0-03 review')
    for r in record['runtimeRegistrations']:
        if r['closure'] not in IMPLEMENTED:
            check_owner(record, r, 'runtime registration ' + r['id'])
        check_files(r, 'runtime registration ' + r['id'])
    for group in ('options', 'settings', 'dataFiles'):
        seen = set()
        for item in record[group]:
            where = f"{group} {item['id']}"
            require(item['id'] not in seen, where + ' duplicated'); seen.add(item['id'])
            require(item['closure'] in kinds, f'{where}: unknown closure')
            if item['closure'] in IMPLEMENTED:
                require(item.get('production'), f'{where}: an implementation needs production code')
            else:
                check_owner(record, item, where)
            check_files(item, where)
            for d in item.get('destinations', []):
                require(d in registry, f'{where}: {d} is not a registered browser entry')
            if 'symbol' in item:
                require(any(item['symbol'] in (ROOT / p).read_text(encoding='utf-8') for p in item['production']),
                        f"{where}: {item['symbol']!r} is not in its production file")


def check_bookings(record):
    b = record['bookings']
    ops = Counter(op for row in b['rows'] for op in row['operations'])
    require(all(n == 1 for n in ops.values()), 'an operation is in two booking rows: ' + str([o for o, n in ops.items() if n > 1]))
    free = {op for row in b['noBooking'] for op in row['operations']}
    require(not set(ops) & free, 'an operation is both booked and free: ' + str(sorted(set(ops) & free)))
    for row in b['rows']:
        require(row['genre'] in GENRES, f"{row['id']}: unknown genre {row['genre']}")
        require((ROOT / row['production']).is_file(), f"{row['id']}: missing production {row['production']}")
        require(row['sources'], f"{row['id']}: no source call site")
        if row['genre'] != 'SoccerTeam':
            require(row['genre'] in b['genres'].values(), f"{row['id']}: genre not mapped from a source genre")
    return ops, free


def genre_of(operation, rows):
    for row in rows:
        for pattern in row['operations']:
            if re.fullmatch(re.escape(pattern).replace(r'\*', r'[0-9]+'), operation):
                return row['genre']
    return None


def date(minute):
    """Port calendar: 365-day years from Y1-01-01 00:00, fiscal years from April 1."""
    year, day = divmod(minute // DAY, 365)
    month = 0
    while day >= MONTH_DAYS[month]:
        day -= MONTH_DAYS[month]; month += 1
    return year + 1, month + 1


def fiscal(year, month):
    return year if month >= 4 else year - 1


def report(save, rows):
    """Per-genre sales and expenditures for the six periods at the save's clock."""
    accounts = save['mixed']['accounts']
    require('baseline' not in accounts, 'the bookings save must keep its whole journal')
    now = int(save['clock']['absoluteMinute'])
    today, (year, month) = now // DAY, date(now)
    last = (year, month - 1) if month > 1 else (year - 1, 12)
    out = {g: {'sales': dict.fromkeys(PERIODS, 0), 'expenditures': dict.fromkeys(PERIODS, 0)} for g in GENRES}
    for t in accounts['transactions']:
        genre = genre_of(t['operation'], rows)
        require(genre is not None, f"operation {t['operation']} has no booking row")
        require(GENRE_IDS[t['genre']] == genre, f"{t['operation']} is saved under {GENRE_IDS[t['genre']]}, its source genre is {genre}")
        minute = int(t['absoluteMinute']); d = date(minute)
        hits = {'today': minute // DAY == today, 'yesterday': minute // DAY == today - 1,
                'thisMonth': d == (year, month), 'lastMonth': d == last,
                'thisYear': fiscal(*d) == fiscal(year, month), 'lastYear': fiscal(*d) == fiscal(year, month) - 1}
        for period, hit in hits.items():
            if hit:
                out[genre]['sales'][period] += int(t.get('revenue', 0))
                out[genre]['expenditures'][period] += int(t['expenditure'])
    return {g: {k: {p: str(v) for p, v in periods.items()} for k, periods in value.items()} for g, value in out.items()}


def check_scenario(record, ops, free):
    s = record['bookings']['scenario']
    data = (ROOT / s['save']).read_bytes()
    require(hashlib.sha256(data).hexdigest() == s['sha256'], 'the bookings scenario save changed')
    save = json.loads(data)
    require(int(save['clock']['absoluteMinute']) == s['minute'], 'scenario minute differs')
    require(report(save, record['bookings']['rows']) == s['report'], 'scenario report differs from the record')
    seen = {t['operation'] for t in save['mixed']['accounts']['transactions']}
    require(not seen & free, 'a free operation booked: ' + str(sorted(seen & free)))
    return save


def git(source_root, *args):
    return subprocess.run(['git', '-C', str(source_root), *args], check=True, capture_output=True).stdout


def blob(source_root, revision, path):
    return git(source_root, 'show', f'{revision}:{path}')


def text(data):
    for encoding in ('utf-8-sig', 'cp932'):
        try:
            return data.decode(encoding)
        except UnicodeDecodeError:
            pass
    return data.decode('latin-1')


def xml(data):
    """Parse a manifest whatever its declared encoding (most are Shift_JIS)."""
    head = data[:200].decode('ascii', 'replace')
    declared = re.search(r'encoding\s*=\s*["\']([^"\']+)', head)
    name = (declared.group(1) if declared else 'utf-8').lower()
    decoded = data.decode('cp932' if name in ('shift_jis', 'shift-jis', 'sjis', 'cp932') else name)
    return ET.fromstring(re.sub(r'^\ufeff?<\?xml[^>]*\?>', '', decoded.lstrip('\ufeff')))


def check_source(record, actions, source_root):
    revision = record['authority']['revision']
    files = git(source_root, 'ls-tree', '-r', '--name-only', revision, 'trunk/').decode().splitlines()
    # Declared contributions from the manifests themselves.
    declared = Counter()
    manifests = [f for f in files if f.endswith('/plugin.xml') and (f.startswith('trunk/plugins/') or f.startswith('trunk/core/'))]
    for m in manifests:
        root = xml(blob(source_root, revision, m))
        for c in root.iter('contribution'):
            declared[(c.get('type'), c.get('id'))] += 1
    reviewed = Counter((c['contributionType'], c['contributionId']) for c in actions['contributions'] if not c['generatedFrom'])
    require(len(manifests) == 56, f'expected 56 bundled manifests, found {len(manifests)}')
    require(declared == reviewed, 'manifest contributions differ from the review: ' + str(sorted((declared - reviewed) + (reviewed - declared))[:6]))
    # Manifest <settings> and <data>.
    for item in record['settings']:
        root = xml(blob(source_root, revision, item['manifest']))
        element = next(root.iter(item['element']), None)
        require(element is not None, f"{item['id']}: no <{item['element']}> in {item['manifest']}")
        values = dict(element.attrib) | ({'text': element.text.strip()} if element.text and element.text.strip() else {})
        require(values == item['value'], f"{item['id']}: source value {values} differs")
    stock = blob(source_root, revision, 'trunk/plugins/jp.co.tripod.chiname.financial.stockmarket/plugin.xml')
    data = [d.get('file') for d in xml(stock).iter('data')]
    registered = [i['file'].rsplit('/', 1)[1] for i in record['dataFiles'] if i['id'].startswith('stock-') and i['closure'] == 'runtime']
    require(data == registered, f'stock <data> files {data} differ from {registered}')
    # Every booking call site.
    rows = record['bookings']['rows']
    genres = record['bookings']['genres']
    cited = {}  # One call site may serve two production operations (Train.cs fares).
    for row in rows:
        for src in row['sources']:
            for line in src['lines']:
                cited.setdefault((src['path'], line), []).append(row)
    unreachable = {(u['source']['path'], line): u for u in record['bookings']['unreachable'] for line in u['source']['lines']}
    found = 0
    for f in files:
        if not f.endswith('.cs') or '/accounting/' in f or any(f.startswith(p) for p in record['bookings']['p8Sources']):
            continue
        lines = text(blob(source_root, revision, f)).splitlines()
        for number, line in enumerate(lines, 1):
            if line.lstrip().startswith('//') or not BOOKING_CALL.search(line):
                continue
            found += 1
            window = ' '.join(lines[number - 1:number + 3])
            genre = re.search(r'AccountGenre\.(RAIL_SERVICE|ROAD_SERVICE|SUBSIDIARIES|OTHERS)', window)
            require(genre, f'{f}:{number}: no genre at the call')
            if (f, number) in unreachable:
                require(unreachable[(f, number)]['genre'] == genre.group(1), f'{f}:{number}: unreachable genre differs')
                continue
            owners = cited.pop((f, number), None)
            require(owners is not None, f'{f}:{number}: booking call site is in no booking row')
            for row in owners:
                require(genres[genre.group(1)] == row['genre'], f"{f}:{number}: source genre {genre.group(1)} but row {row['id']} says {row['genre']}")
    require(not cited, 'cited lines are not booking call sites: ' + str(sorted(cited)))
    return {'manifests': len(manifests), 'declared': sum(declared.values()), 'bookingSites': found}


def summary(resolved):
    return {'contributions': len(resolved), 'byClosure': dict(sorted(Counter(r['closure'] for r in resolved).items())),
            'byBinding': dict(sorted(Counter(r['boundBy'].split('#')[0] for r in resolved).items()))}


def validate(record, source_root=None):
    actions = load(ACTIONS)
    check_structure(record, actions)
    resolved = resolve(record, actions, *delivery_classes())
    require(len(resolved) == 483, f'expected 483 contributions, resolved {len(resolved)}')
    for r in resolved:
        if r['closure'] not in IMPLEMENTED:
            require(r['owner'], f"{r['coverageId']}: {r['closure']} without an owner")
    counts = summary(resolved)
    require(counts == record['counts'], f"closure counts differ from the record: {counts}")
    ops, free = check_bookings(record)
    check_scenario(record, ops, free)
    result = dict(counts)
    if source_root:
        result['source'] = check_source(record, actions, source_root)
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--check', action='store_true', required=True)
    p.add_argument('--source-root', type=Path, help='original-Git ExAV archive (pinned blobs are read with git show)')
    a = p.parse_args()
    result = validate(load(RECORD), a.source_root)
    print(json.dumps(result, indent=1))


if __name__ == '__main__':
    main()
