#!/usr/bin/env python3
"""Check the P10-01 legacy-import source contract and reproduce the sample measurement.

Offline mode validates doc/parity/legacy-import-contract.json (digest, owner decisions,
family table, pins against the ExAV ledger's file hashes) and the arithmetic of
doc/parity/legacy-import-samples.json. --source-root additionally reads the original-Git
ExAV blobs: each pin's file hash, line excerpt and anchors, and whole-tree searches that
the nine GetObjectData writers, seven IDeserializationCallback implementations and two
[OnDeserialized] repairs are the complete set. Without --check the computed pin fields
and the contract digest are refreshed instead.

Owner samples are measured when found at their recorded tmp/ path (or given with
--sample); absent samples are skipped. Samples are decoded with the inert parity_nrbf
reader: no CLR type, binder or callback is activated. Contribution IDs are classified
against the shipped bundled catalog and the committed metadata-only review of the
non-free V2 suite, so no plugin checkout is needed.
"""
import argparse
from collections import Counter
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import sys

import parity_nrbf

ROOT = Path(__file__).resolve().parents[1]
PARITY = ROOT / 'doc/parity'
CONTRACT = PARITY / 'legacy-import-contract.json'
SAMPLES = PARITY / 'legacy-import-samples.json'
BUNDLED_CATALOG = ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json'
OPTIONAL_REVIEW = PARITY / 'exav-optional-review.json'
DECISIONS = {f'OWNER-IMPORT-D{i}' for i in range(1, 8)}
FALLBACK = 'OWNER-IMPORT-FALLBACK-2026-12-16'
ROLE_COUNTS = {'writer': 9, 'callback': 7, 'repair': 2}
ROLES = set(ROLE_COUNTS) | {'load-path', 'object-reference', 'resolution'}
OUTCOMES = {'keep', 'omit', 'substitute-default-bell'}
IDENTITIES = {'clr-type', 'contribution-slot', 'contribution-array'}
# P10-04 added the stable-only holders no sample contains, read from the pinned source.
EVIDENCE = {'sample', 'source-derived'}
OWNERS = {f'P10-{i:02}' for i in range(1, 16)} | {'P10-02a', 'P10-07a'}
REFERENCE = 'freetrain.framework.plugin.Contribution+ReferenceImpl'
# Owner samples are identified by hash; the path is only where to look for them.
KNOWN_SAMPLES = {
    '35b24fae1b40e5004ca46e9968dd34f3da61d5e6009f8ea1b4f60d256a7b9313':
        ('exav-0.4', 'tmp/000-001-sample-save/データ０１.ftgd'),
    '8991dbba1b2f73c14eb921e3dcb4a69d2bce26e45d81c5e318bc19c20e061263':
        ('exav-0.6.2', 'tmp/チョココロネB400x600x16.ftgd'),
    # Owner-made with ExAV 2.1.1.12 on Windows XP, 16 December 2026: a 127×127 world with
    # edited terrain, track, two stations with platforms and the starter trains. Committed
    # (bundled content only); the two samples above are third-party cities and stay untracked.
    '1465fdca1a29773356307e6bea503cb4eab88fc11a5ab4e96838f0f16da00c55':
        ('exav-2.1.1.12', 'tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd'),
    # The same owner world with optional V2 buildings added: five placed commercial
    # structures and two ContribEx (MultiSelectorController) construction sites.
    '15da9b28bb00055359ffaff54177716614b94b1f18f4dc0af54117cfed81b9fd':
        ('exav-2.1.1.12-buildings', 'tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd'),
    # The buildings world grown further, 17 December 2026: a bundled SoccerStadium with its
    # special listener, population, played and upcoming games and season timers (the first real
    # stadium; P10-07a's stadium layouts were source-derived), more V2 structures and sites.
    '1435123a358f137ec8eb168b3f8e462d5dbba9f732326773825c019b1cc4a983':
        ('exav-2.1.1.12-stadium', 'tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd'),
}
# SoapFormatter saves have no Python reader; the C# reader checks each against the binary
# save of the same world (LegacySaveReaderTests). worldMemberDifferences lists the World
# members the owner changed between the two saves (the world name only).
SOAP_SAMPLES = {
    '83652f43ad937c5a47312f8b0d693df514fb3217f32ffb990cea31ffb235d338': dict(
        label='exav-2.1.1.12-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt',
        pairedBinarySha256='1465fdca1a29773356307e6bea503cb4eab88fc11a5ab4e96838f0f16da00c55',
        worldMemberDifferences=['name']),
    '01b16ad6f754e34ce95622cb6d4a00c886f80f57175cbf0e9a5f4e60a099b52e': dict(
        label='exav-2.1.1.12-buildings-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt',
        pairedBinarySha256='15da9b28bb00055359ffaff54177716614b94b1f18f4dc0af54117cfed81b9fd',
        worldMemberDifferences=['name']),
    '9f9e777a8288354812099a326d5726357774d8f9301f30beb1c648370283f0da': dict(
        label='exav-2.1.1.12-stadium-soap', localPath='tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt',
        pairedBinarySha256='1435123a358f137ec8eb168b3f8e462d5dbba9f732326773825c019b1cc4a983',
        worldMemberDifferences=['name']),
}


def require(value, message):
    if not value:
        raise ValueError(message)


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def digest(value):
    return sha(json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode())


def read(path):
    return json.loads(path.read_text(encoding='utf-8'))


def dump(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + '\n').encode('utf-8')


def sealed(contract):
    return dict(contract, reviewSha256=digest({k: v for k, v in contract.items() if k != 'reviewSha256'}))


# ---------------------------------------------------------------- contract


def validate_contract(contract):
    baseline = read(PARITY / 'exav-baseline.json')
    authority = {k: baseline[k] for k in ('sourceId', 'revision', 'subtree', 'engineVersion', 'pluginFamily')}
    require(contract['authority'] == authority, 'Authority drift')
    require(contract['slice'] == 'P10-01' and contract['status'] == 'source-contract-specified' and
            contract['runtimeStatus'] == 'unimplemented', 'Overclaimed specification')
    require(contract['reviewSha256'] == sealed(contract)['reviewSha256'], 'Contract digest drift (re-run without --check)')
    direction = contract['ownerDirection']
    require(direction['id'] == FALLBACK and direction['decidedBy'] == 'owner' and
            direction['classification'] == 'port-addition', 'Owner direction drift')
    decisions = {d['id']: d for d in contract['decisions']}
    require(set(decisions) == DECISIONS and len(decisions) == len(contract['decisions']), 'Owner decision set drift')
    for d in contract['decisions']:
        require(d['decidedBy'] == 'owner' and d['decidedOn'] == '2026-12-16' and d['decision'] and
                set(d['owners']) <= OWNERS, 'Decision record incomplete: ' + d['id'])

    pins = {p['id']: p for p in contract['sourcePins']}
    require(len(pins) == len(contract['sourcePins']), 'Duplicate pin')
    roles = Counter(p['role'] for p in contract['sourcePins'])
    require(set(roles) <= ROLES, 'Unknown pin role')
    for role, count in ROLE_COUNTS.items():
        require(roles[role] == count, f'Expected {count} {role} pins, found {roles[role]}')
    ledger = {r['baselinePath']: r['sha256'] for r in read(PARITY / 'exav-ledger.json')['fileInventory']}
    for p in contract['sourcePins']:
        start, end = p['lines']
        require(0 < start <= end and p['anchors'] and p['review'], 'Malformed pin: ' + p['id'])
        require(ledger.get(contract['authority']['subtree'] + '/' + p['path']) == p['sha256'],
                'Pin file hash differs from the ExAV ledger: ' + p['id'])

    findings = {f['id'] for f in contract['findings']}
    require(len(findings) == len(contract['findings']), 'Duplicate finding')
    for f in contract['findings']:
        require(set(f['pins']) <= set(pins) and f['pins'] and f['owner'] in OWNERS, 'Unbound finding: ' + f['id'])

    families = {f['id']: f for f in contract['families']}
    require(len(families) == len(contract['families']), 'Duplicate family')
    slots = Counter()
    for f in contract['families']:
        require(f['outcome'] in OUTCOMES and f['owner'] in OWNERS and f['portRule'] and f['exavResolution'],
                'Incomplete family: ' + f['id'])
        require(set(f['decisions']) <= DECISIONS | {FALLBACK} and f['decisions'], 'Family without decision: ' + f['id'])
        require(f['identity'] in IDENTITIES and
                sum(bool(f.get(k)) for k in ('slots', 'clrTypes', 'arrays')) == 1 and
                (f['identity'] == 'clr-type') == bool(f.get('clrTypes')) and
                (f['identity'] == 'contribution-array') == bool(f.get('arrays')),
                'Family must be identified by CLR type, contribution slot or contribution array: ' + f['id'])
        require(f.get('evidence', 'sample') in EVIDENCE and
                (f.get('evidence') == 'source-derived') == bool(f.get('sourcePaths')),
                'Source-derived family without pinned source paths: ' + f['id'])
        for s in f.get('slots', []):
            slots[(s['type'], s['member'], s.get('via'))] += 1
        for a in f.get('arrays', []):
            slots[(a['elementType'], '[]', None)] += 1
        require((f['outcome'] == 'keep') == (f['identity'] == 'clr-type'), 'Only CLR-type families are kept unconditionally: ' + f['id'])
    require(all(c == 1 for c in slots.values()), 'Contribution slot claimed by two families')
    require(families['departure-bells']['outcome'] == 'substitute-default-bell' and
            families['departure-bells']['substitute'] == '{9B087AEA-6E9C-48cd-A1F3-1B774500752E}', 'D1 bell stand-in drift')
    require(sum(f['outcome'] == 'substitute-default-bell' for f in contract['families']) == 1, 'D1 allows one stand-in only')
    return contract


def code(text):
    """Lines with // comments removed; block comments are not used by these hooks."""
    return [line.split('//', 1)[0] for line in text.splitlines()]


def hook_files(tree, pattern):
    regex = re.compile(pattern)
    return {path for path in tree.entries if path.endswith('.cs') and any(regex.search(line) for line in code(tree.text(path)[0]))}


def check_sources(contract, source_root, refresh):
    spec = importlib.util.spec_from_file_location('inventory_parity', Path(__file__).with_name('inventory-parity.py'))
    inventory = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(inventory)
    authority = contract['authority']
    tree = inventory.Tree(source_root, authority['revision'], authority['subtree'])
    require(tree.revision == authority['revision'], 'Archive revision mismatch')
    for p in contract['sourcePins']:
        raw = tree.read(p['path'])
        start, end = p['lines']
        lines = raw.split(b'\n')
        require(end <= len(lines), 'Pin outside file: ' + p['id'])
        excerpt = b'\n'.join(lines[start - 1:end])
        text = tree.text(p['path'])[0].split('\n')[start - 1:end]
        missing = [a for a in p['anchors'] if not any(a in line for line in text)]
        require(not missing, f'Pin anchors missing in {p["id"]}: {missing}')
        if refresh:
            p.update(sha256=sha(raw), excerptSha256=sha(excerpt))
        require(p['sha256'] == sha(raw), 'Pin file drift: ' + p['id'])
        require(p['excerptSha256'] == sha(excerpt), 'Pin excerpt drift: ' + p['id'])
    # The counts in the plan ("nine writers, seven callbacks, two repairs") are a
    # whole-tree claim: any further live hook in the pinned source must fail here.
    by_role = lambda role: {p['path'] for p in contract['sourcePins'] if p['role'] == role}
    require(hook_files(tree, r'\bvoid\s+GetObjectData\s*\(') == by_role('writer'), 'GetObjectData writer set drift')
    require(hook_files(tree, r'\bIDeserializationCallback\b') == by_role('callback'), 'IDeserializationCallback set drift')
    repairs = sum(len(re.findall(r'\[OnDeserialized\b', '\n'.join(code(tree.text(p)[0])))) for p in tree.entries if p.endswith('.cs'))
    require(repairs == ROLE_COUNTS['repair'] and len(by_role('repair')) == 1, '[OnDeserialized] repair set drift')
    writers = {p['path'] for p in contract['sourcePins'] if p['role'] == 'writer'}
    require(all(sum('GetObjectData' in l for l in code(tree.text(p)[0])) == 1 for p in writers), 'Writer file with two writers')
    return contract


# ---------------------------------------------------------------- measurement


def catalogs():
    bundled = {c['id'] for c in read(BUNDLED_CATALOG)['contributions']}
    review = read(OPTIONAL_REVIEW)
    selected = {p['path']: p['pluginId'] for p in review['plugins'] if p['directChildOfPluginRoot']}
    explicit, generated = {}, {}
    for r in review['recipes']:
        if r['path'] in selected:
            explicit.setdefault(r['id'], selected[r['path']])
    for g in review['generatedChildren']:
        owners = [o['path'] for o in g['owners'] if o['path'] in selected]
        if owners:
            generated.setdefault(g['id'], selected[owners[0]])
    bindings = {b['sampleSha256']: {r['id']: r for r in b['references']} for b in review['saveReferenceBindings']}
    return dict(bundled=bundled, explicit=explicit, generated=generated, bindings=bindings,
                optionalRevision=review['source']['revision'])


def classify(identifier, cat):
    if identifier in cat['bundled']:
        return 'bundled', None
    if identifier in cat['explicit']:
        return 'optionalExact', cat['explicit'][identifier]
    if identifier in cat['generated']:
        return 'optionalGenerated', cat['generated'][identifier]
    return 'unknown', None


def members(node, name):
    return [m['value'] for m in node['members'] if m['name'] == name]


def measure_streams(streams, contract, cat, sample_sha=None):
    bgm, world_stream = streams
    nodes = world_stream['nodes']
    world = nodes[world_stream['rootId']]
    bgm_root = bgm['nodes'][bgm['rootId']]
    require(world.get('type') == 'freetrain.world.World' and bgm_root.get('kind') == 'array' and
            bgm_root.get('additional', {}).get('name') == 'freetrain.contributions.sound.BGMContribution',
            'Unexpected ExAV root types')
    ids = {i: nodes[members(n, 'id')[0]['ref']]['value'] for i, n in nodes.items() if n.get('type') == REFERENCE}
    contribution = lambda v: ids.get(v['ref']) if isinstance(v, dict) and 'ref' in v else None

    classes = {i: classify(i, cat) for i in sorted(set(ids.values()))}
    binding = cat['bindings'].get(sample_sha)
    if binding is not None:
        # Independent P0-08 evidence: both classifications must agree for every reference.
        require(set(binding) == set(classes), 'Sample references differ from the optional review bindings')
        for i, (kind, _) in classes.items():
            require(bool(binding[i]['bundled']) == (kind == 'bundled') and
                    bool(binding[i]['optional']) == kind.startswith('optional'), 'Binding disagreement: ' + i)

    occurrences = sum(contribution(m['value']) is not None for n in nodes.values() if n['kind'] == 'class' for m in n['members'])
    occurrences += sum(contribution(v) is not None for n in nodes.values() if n['kind'] == 'array' for v in n['values'].values())
    claimed = 0
    by_type = {}
    for i, n in nodes.items():
        by_type.setdefault(n.get('type'), []).append(i)
    families = []
    for f in contract['families']:
        row = dict(family=f['id'])
        if f['identity'] == 'clr-type':
            row['instances'] = {t: len(by_type.get(t, [])) for t in f['clrTypes'] if by_type.get(t)}
            families.append(row)
            continue
        instances = []  # (refs held by the instance, child count)
        for a in f.get('arrays', []):
            # Every reference in an array of this element type is one instance (one fence slot).
            for n in nodes.values():
                extra = n.get('additional') if n['kind'] == 'array' else None
                if isinstance(extra, dict) and extra.get('name') == a['elementType']:
                    instances.extend([contribution(v)] for v in n['values'].values() if contribution(v))
        for s in f.get('slots', []):
            for i in by_type.get(s['type'], []):
                if s.get('via') == 'Hashtable.Keys':
                    table = nodes[members(nodes[i], s['member'])[0]['ref']]
                    keys = nodes[members(table, 'Keys')[0]['ref']]
                    for v in keys['values'].values():
                        if contribution(v):
                            instances.append([contribution(v)])
                else:
                    instances.append([contribution(v) for v in members(nodes[i], s['member']) if contribution(v)])
        children = f.get('children')
        cars = {}
        if children:
            for i in by_type.get(children['type'], []):
                car = nodes[i]
                cars.setdefault(members(car, children['parent'])[0]['ref'], []).extend(
                    contribution(v) for v in members(car, children['member']) if contribution(v))
            parents = by_type.get(f['slots'][0]['type'], [])
            require(set(cars) <= set(parents), 'Orphan child in ' + f['id'])
            instances = [refs + cars.get(i, []) for refs, i in zip(instances, parents)]
        claimed += sum(len(r) for r in instances)
        outcome = Counter()
        lost = Counter()
        for refs in instances:
            unresolved = [r for r in refs if classes[r][0] != 'bundled']
            if not unresolved:
                outcome['kept'] += 1
            elif f['outcome'] == 'substitute-default-bell':
                outcome['substituted'] += 1
            else:
                outcome['omitted'] += 1
                lost[classes[unresolved[0]][1] or 'unknown:' + unresolved[0]] += 1
        row.update(instances=len(instances), kept=outcome['kept'], omitted=outcome['omitted'],
                   substituted=outcome['substituted'], omittedBy=dict(sorted(lost.items())))
        if children:
            kept_cars = sum(len(cars.get(i, [])) for i, refs in zip(by_type.get(f['slots'][0]['type'], []), instances)
                            if all(classes[r][0] == 'bundled' for r in refs))
            total_cars = len(by_type.get(children['type'], []))
            row['children'] = dict(type=children['type'], instances=total_cars, kept=kept_cars, omitted=total_cars - kept_cars)
        families.append(row)
    require(claimed == occurrences, f'{occurrences - claimed} contribution references are held by no family')

    size = nodes[members(world, 'size')[0]['ref']]
    libraries = sorted(world_stream['libraries'].values())
    core = [l for l in libraries if l.startswith('FreeTrain.Core,')]
    require(len(core) == 1, 'Expected one FreeTrain.Core assembly')
    kinds = Counter(k for k, _ in classes.values())
    return dict(
        coreAssembly=core[0],
        assemblies=sorted(l.split(',', 1)[0] for l in libraries),
        world=dict(size={k: members(size, k)[0] for k in ('x', 'y', 'z')}, waterLevel=members(world, 'waterLevel')[0],
                   objects=len(nodes)),
        contributionIds=dict(total=len(classes), bundled=kinds['bundled'], optionalExact=kinds['optionalExact'],
                             optionalGenerated=kinds['optionalGenerated'], unknown=kinds['unknown'],
                             unknownIds=sorted(i for i, (k, _) in classes.items() if k == 'unknown')),
        families=families)


def measure(path, contract, cat):
    limits = parity_nrbf.Limits()
    require(path.stat().st_size <= limits.file_bytes, 'fileLimit before read')
    raw = path.read_bytes()
    sample_sha = sha(raw)
    require(sample_sha in KNOWN_SAMPLES, f'Unreviewed sample {path} ({sample_sha})')
    label, local = KNOWN_SAMPLES[sample_sha]
    result = measure_streams(parity_nrbf.Reader(raw, limits).streams(), contract, cat, sample_sha)
    return dict(label=label, localPath=local, sampleSha256=sample_sha, sampleBytes=len(raw), **result)


def validate_samples(document, contract):
    require(document['slice'] == 'P10-01' and document['contractSha256'] == contract['reviewSha256'],
            'Sample measurement predates the contract (re-run without --check)')
    require({s['sampleSha256'] for s in document['samples']} == set(KNOWN_SAMPLES), 'Sample set drift')
    families = {f['id']: f for f in contract['families']}
    for s in document['samples']:
        c = s['contributionIds']
        require(c['total'] == c['bundled'] + c['optionalExact'] + c['optionalGenerated'] + c['unknown'] and
                c['unknown'] == len(c['unknownIds']), 'ID class arithmetic: ' + s['label'])
        require([f['family'] for f in s['families']] == list(families), 'Family order drift: ' + s['label'])
        for f in s['families']:
            if families[f['family']]['identity'] == 'clr-type':
                continue
            require(f['instances'] == f['kept'] + f['omitted'] + f['substituted'] and
                    sum(f['omittedBy'].values()) == f['omitted'], f'Family arithmetic: {s["label"]} {f["family"]}')
            require(f['substituted'] == 0 or families[f['family']]['outcome'] == 'substitute-default-bell',
                    'Substitution outside D1: ' + f['family'])
    return document


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--source-root', type=Path, help='original-Git ExAV archive')
    parser.add_argument('--sample', type=Path, action='append', default=[], help='owner sample (default: recorded tmp/ paths)')
    args = parser.parse_args()

    contract = read(CONTRACT)
    if args.source_root:
        check_sources(contract, args.source_root, refresh=not args.check)
    if not args.check:
        contract = sealed(contract)
        CONTRACT.write_bytes(dump(contract))
    validate_contract(contract)

    document = read(SAMPLES) if SAMPLES.exists() else dict(samples=[])
    committed = {s['sampleSha256']: s for s in document['samples']}
    paths = args.sample or [ROOT / local for _, local in KNOWN_SAMPLES.values()]
    found = [p for p in paths if p.is_file()]
    for p in paths:
        if not p.is_file():
            print(f'skipped: sample absent: {p}')
    if found:
        cat = catalogs()
        for p in found:
            result = measure(p, contract, cat)
            if args.check:
                require(committed.get(result['sampleSha256']) == result, 'Sample measurement drift: ' + result['label'])
            committed[result['sampleSha256']] = result
            print(json.dumps(dict(label=result['label'], ids=result['contributionIds']['total'],
                                  objects=result['world']['objects']), ensure_ascii=False))
        if not args.check:
            document = dict(schemaVersion=1, slice='P10-01', contractSha256=contract['reviewSha256'],
                            status='offline-structural-measurement; base-only resolution; no conversion',
                            catalogs=dict(bundled=str(BUNDLED_CATALOG.relative_to(ROOT)),
                                          optional=str(OPTIONAL_REVIEW.relative_to(ROOT)),
                                          optionalRevision=cat['optionalRevision']),
                            samples=[committed[h] for h in KNOWN_SAMPLES if h in committed])
            SAMPLES.write_bytes(dump(document))
    validate_samples(document, contract)
    print(json.dumps(dict(pins=len(contract['sourcePins']), families=len(contract['families']),
                          measured=len(found), sourceChecked=bool(args.source_root))))


if __name__ == '__main__':
    try:
        main()
    except ValueError as error:
        sys.exit(f'error: {error}')
