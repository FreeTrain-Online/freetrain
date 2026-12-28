#!/usr/bin/env python3
"""Check P8-01 economy source/decision/control/text evidence; no gameplay execution.

Offline mode checks immutable P0 inputs and this repository's history. --source-root
additionally checks original Git blobs, exact excerpts, bundled data and whole-tree
absence claims, never a developer's corrected working tree.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
REVIEW = 'doc/parity/economy-review.json'
OPERATIONS = {'ledger', 'reports', 'histories', 'bankruptcy', 'options-boundary', 'balance-sheet',
              'subsidiary-market', 'bank', 'stocks', 'stadium'}
DEPENDENCIES = {'city-valuation', 'ledger-history', 'stadium-provider', 'scheduler-streams', 'later-phases'}
STATUSES = {'retain-source', 'existing-plan-adaptation', 'owner-approved-adaptation', 'owner-directed-correction'}
# Fixed classification: a quirk cannot silently become a correction, nor a correction lose its comment.
CORRECTIONS = {f'ECON-D{i:03}' for i in (5, 10, 11, 12, 14, 16, 19, 24)}
ADAPTATIONS = {f'ECON-D{i:03}' for i in (2, 4, 6, 9, 20, 29, 30, 31)}
APPROVED = {'ECON-D007'}
STREAMS = {'subsidiaries', 'time-length', 'stock-economy', 'stock-effects', 'stock-tables', 'stadium'}
STATELESS_CALLBACKS = {'bank-status', 'stock-status'}
CALLBACKS = {'subsidiary-reprice', 'loan-due', 'loan-warning', 'deposit-due', 'bank-status', 'stock-major', 'stock-minor',
             'stock-status', 'stadium-decay', 'stadium-new-year', 'stadium-game', 'stadium-record-timeout',
             'stadium-return-start', 'stadium-return-end', 'account-rollover'}
DATA_COUNTS = {('typelist.xml', 'business'): 39, ('companies.xml', 'company'): 71, ('events.xml', 'define'): 9,
               ('sample.xml', 'business'): 1, ('sample.xml', 'company'): 2}
POLICY_ID = 'ECON-POLICY-001'
TEXT_CLASSES = {'diagnostic', 'presentation-or-dynamic-wording', 'technical-or-format-literal', 'attribution-or-link',
                'catalog-presentation', 'inactive-source-reference'}
BASELINE_BANK = 'plugins/jp.co.tripod.chiname.financial.bank/BankModule.cs'
BASELINE_ACCOUNTS = 'core/world/accounting/AccountManager.cs'


def require(value, message):
    if not value:
        raise ValueError(message)


def read(name):
    return json.loads((ROOT / 'doc/parity' / name).read_text())


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def digest(value):
    return sha(json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode())


def index(rows, key, label):
    result = {r[key]: r for r in rows}
    require(len(result) == len(rows), 'Duplicate ' + label)
    return result


def git(*args, cwd=ROOT):
    return subprocess.check_output(['git', '-C', str(cwd), *args], stderr=subprocess.DEVNULL)


def signed_input(path):
    """Inputs are historical evidence: once the review is committed, verify the bytes
    of the commit that added it; before that, the working tree being signed."""
    try:
        rev = git('log', '--diff-filter=A', '--format=%H', '--', REVIEW).decode().split()
    except (OSError, subprocess.CalledProcessError):
        rev = []
    if not rev:
        return (ROOT / path).read_bytes()
    try:
        return git('show', f'{rev[-1]}:{path}')
    except (OSError, subprocess.CalledProcessError):
        raise ValueError(f'Input evidence unavailable at {rev[-1][:8]} (full git history required): {path}')


def xml_node(e):
    return e.tag, dict(e.attrib), (e.text or '').strip(), [xml_node(c) for c in e]


def recipe_node(n):
    return n['tag'], n['attributes'], n['text'].strip(), [recipe_node(c) for c in n['children']]


def code_lines(text):
    """Source lines with // comments removed (string contents are kept)."""
    return [line.split('//', 1)[0] for line in text.splitlines()]


def data_records(text, path):
    body = text.split('?>', 1)[1] if text.lstrip().startswith('<?xml') else text
    tree = ET.fromstring(body)
    kinds = ('business', 'company') if path.endswith('sample.xml') else \
        {'typelist.xml': ('business',), 'companies.xml': ('company',), 'events.xml': ('define',)}[path.rsplit('/', 1)[1]]
    return [(k, n.get('id')) for k in kinds for n in tree.iter(k)]


def validate(review, locale, source_root=None):
    baseline = read('exav-baseline.json')
    authority = {k: baseline[k] for k in ('sourceId', 'revision', 'subtree', 'engineVersion', 'pluginFamily')}
    require(review['authority'] == locale['authority'] == authority, 'Authority drift')
    require(review['slice'] == locale['slice'] == 'P8-01' and review['status'] == 'source-contract-specified' and
            review['runtimeStatus'] == 'unimplemented' and
            locale['status'] == 'translation-scope-recorded-not-shipped', 'Overclaimed specification')
    for doc in (review, locale):
        require(doc['reviewSha256'] == digest({k: v for k, v in doc.items() if k != 'reviewSha256'}),
                'Review digest drift')
    policy = review['ownerPolicy']
    require(policy['id'] == POLICY_ID and policy['decidedBy'] == 'owner' and policy['decidedOn'] == '2026-12-02' and
            'code' in policy['text'] and 'comment' in policy['text'], 'Owner policy drift')
    require(review['policies'] == dict(save='current-format-only-Save11-protocol13-unchanged',
                                       semanticCorrections=POLICY_ID, runtimeAcceptance='none',
                                       fixtures='P8-02-independent-not-generated-here', approvalGates=[]),
            'Unapproved semantic/runtime policy')
    for row in review['inputs']:
        require(sha(signed_input(row['path'])) == row['sha256'], 'Input hash drift: ' + row['path'])
    ledger = {r['baselinePath'].removeprefix('trunk/'): r for r in read('exav-ledger.json')['fileInventory']}
    sources = index(review['sourceReviews'], 'path', 'source')
    require(len(sources) == 79, 'Source denominator drift')
    texts = {}
    for path, row in sources.items():
        original = ledger[path]
        require(row['sha256'] == original['sha256'] and
                row['gitBlob'] == original.get('gitBlob', original.get('blob')), 'Source hash/blob drift')
        require(row['review'] and row['operations'] and row['bindings'] and all(
            b['line'] > 0 and b['symbol'] and b['symbol'] in b['text'] for b in row['bindings']),
            'Missing source review/excerpt')
        if source_root is not None:
            raw = git('show', f"{authority['revision']}:trunk/{path}", cwd=source_root)
            require(sha(raw) == row['sha256'], 'Pinned source bytes drift: ' + path)
            texts[path] = raw.decode(row['encoding'])
            lines = texts[path].splitlines()
            require(all(b['line'] <= len(lines) and lines[b['line'] - 1] == b['text'] for b in row['bindings']),
                    'Pinned excerpt drift: ' + path)
    operations = index(review['operations'], 'id', 'operation')
    require(operations.keys() == OPERATIONS, 'Operation scope drift')
    decisions = index(review['decisions'], 'id', 'decision')
    require(decisions.keys() == {f'ECON-D{i:03}' for i in range(1, 33)}, 'Decision scope drift')
    for row in operations.values():
        require(all(row.get(k) for k in ('owner', 'requirements', 'controls', 'semantics', 'acceptance', 'decisions'))
                and row['status'] == 'source-contract-specified', 'Incomplete operation contract')
        require(row['sources'] and set(row['sources']) <= sources.keys() and
                set(row['decisions']) <= decisions.keys(), 'Unbound operation')
    for path, row in sources.items():
        require(set(row['operations']) == {o['id'] for o in operations.values() if path in o['sources']},
                'Nonreciprocal source ownership')
    for row in decisions.values():
        require(row['status'] in STATUSES and
                all(row.get(k) for k in ('owner', 'sourceBehavior', 'disposition', 'acceptance', 'authority')),
                'Unowned/unapproved source decision')
        require(row['sources'] and set(row['sources']) <= sources.keys() and
                set(row['operations']) == {o['id'] for o in operations.values() if row['id'] in o['decisions']},
                'Nonreciprocal decision')
        expected = ('owner-directed-correction' if row['id'] in CORRECTIONS else
                    'existing-plan-adaptation' if row['id'] in ADAPTATIONS else
                    'owner-approved-adaptation' if row['id'] in APPROVED else 'retain-source')
        require(row['status'] == expected, 'Source quirk silently reclassified')
        correction = row['status'] == 'owner-directed-correction'
        require(correction == bool(row.get('exavDiscrepancy')) == bool(row.get('codeComment')) and
                (not correction or ('ExAV' in row['codeComment'] and POLICY_ID in row['authority'])),
                'Correction without recorded ExAV discrepancy/code comment')
    deps = index(review['dependencies'], 'id', 'dependency')
    require(deps.keys() == DEPENDENCIES and all(r['owner'] and r['contract'] and r['operations'] and
            set(r['operations']) <= OPERATIONS for r in deps.values()), 'Dependency ownership drift')
    actions = read('exav-action-review.json')
    content = read('exav-content-review.json')
    expected = [r for r in actions['contributions'] if 'P8' in r['phases']]
    require([r['sourceContribution'] for r in review['contributions']] == expected,
            'Contribution denominator/provenance drift')
    recipes = {r['coverageId']: r for r in content['recipes']}
    for row in review['contributions']:
        old = row['sourceContribution']
        require(row['operation'] in operations and row['owner'] == operations[row['operation']]['owner'] and
                row['disposition'] and row['status'] == 'source-bound-runtime-not-credited',
                'Unowned/overclaimed contribution')
        require(old['path'].removeprefix('trunk/') in operations[row['operation']]['sources'],
                'Unbound contribution manifest')
        require(xml_node(ET.fromstring(row['declarationXml'])) == recipe_node(recipes[old['coverageId']]['declaration']),
                'Declaration XML drift')
    workflows = {k for k, v in actions['workflows'].items() if 'P8' in v['phases']}
    require({w for r in operations.values() for w in r['workflows']} | {'options'} == workflows, 'Workflow scope drift')
    require([r['sourceAction'] for r in review['actions']] == [r for r in actions['actions'] if r['workflow'] in workflows],
            'Control/action denominator drift')
    for row in review['actions']:
        old = row['sourceAction']
        require(row['operation'] in operations and row['owner'] == operations[row['operation']]['owner'] and
                row['controlContract'] == operations[row['operation']]['controls'] and row['disposition'] and
                old['path'].removeprefix('trunk/') in operations[row['operation']]['sources'], 'Unbound control')
        if old['workflow'] == 'options':
            economic = bool(re.search(r'[Bb]unkrupt|buttonOK', old['id']))
            require(row['operation'] == ('bankruptcy' if economic else 'options-boundary'),
                    'Shared option control assigned to the wrong owner')
    resources = index(review['resources'], 'path', 'resource')
    economy_dirs = ('plugins/jp.co.tripod.chiname.financial.bank/', 'plugins/jp.co.tripod.chiname.financial.stockmarket/',
                    'plugins/org.kohsuke.freetrain.soccerStadium/')
    expected_resources = {p for p in ledger if (p.startswith(economy_dirs) and p not in sources and not p.endswith('.cs')) or
                          (p.startswith(('core/world/accounting/', 'core/world/subsidiaries/')) and p.endswith('.resx'))}
    require(resources.keys() == expected_resources, 'Resource denominator drift')
    for path, row in resources.items():
        require(row['sha256'] == ledger[path]['sha256'] and row['owner'] and
                row['disposition'] == 'inert-resource-never-activate-desktop-objects', 'Resource binding drift')
        if source_root is not None:
            raw = git('show', f"{authority['revision']}:trunk/{path}", cwd=source_root)
            require(sha(raw) == row['sha256'], 'Pinned resource drift: ' + path)
    counts = {}
    for row in review['dataRecords']:
        key = (row['file'].rsplit('/', 1)[1], row['kind'])
        counts[key] = counts.get(key, 0) + 1
        require(row['file'] in sources and row['owner'] and row['disposition'] and row['id'], 'Unowned data record')
        require(row['file'].endswith('sample.xml') == (row['disposition'] == 'source-only-commented-out-data-never-loaded'),
                'Sample data promoted into bundled scope')
    require(counts == DATA_COUNTS, 'Data record denominator drift')
    if texts:
        for path in {r['file'] for r in review['dataRecords']}:
            pinned = data_records(texts[path], path)
            recorded = [(r['kind'], r['id']) for r in review['dataRecords'] if r['file'] == path]
            require(sorted(pinned) == sorted(recorded) and
                    [i for k, i in pinned if k == pinned[0][0]] == [i for k, i in recorded if k == pinned[0][0]],
                    'Pinned data record drift: ' + path)
    port_streams = re.search(r'Ids \{ get; \} =\s*\[([^\]]*)\]', (ROOT / 'src/FreeTrain.Online.Simulation/RandomStreams.cs').read_text())
    port_ids = set(re.findall(r'"([a-z-]+)"', port_streams.group(1))) if port_streams else set()
    streams = index(review['streams'], 'id', 'stream')
    require(streams.keys() == STREAMS and STREAMS <= port_ids and
            all(r['sourceSymbol'] and r['consumers'] and r['owner'] and set(r['decisions']) <= decisions.keys()
                for r in streams.values()), 'Random stream scope drift')
    callbacks = index(review['callbacks'], 'id', 'callback')
    require(callbacks.keys() == CALLBACKS and
            all(r['state'] == (k not in STATELESS_CALLBACKS) and r['owner'] and r['timing'] for k, r in callbacks.items()),
            'Callback inventory drift')
    require(review['sourceBookings'] and all(r['source'] and r['genre'] and r['call'] for r in review['sourceBookings']),
            'Booking inventory drift')
    require(review['existingBookingCallers'] and
            all((ROOT / r['path']).exists() and r['genres'] and r['disposition'] for r in review['existingBookingCallers']),
            'Existing booking caller inventory drift')
    scenarios = read('exav-scenarios.json')
    expected_scenarios = {r['id']: r for r in scenarios['scenarios']}
    require({r['id'] for r in review['scenarioBindings']} == {f'EXAV-SCN-{i:03}' for i in range(25, 30)} and
            all(r['expectedSha256'] == digest(expected_scenarios[r['id']]['expected']) and r['owner'] and r['disposition']
                for r in review['scenarioBindings']), 'Scenario expectation drift')
    differences = {r['id']: r for r in scenarios['differences']}
    require({r['id'] for r in review['differenceBindings']} == {'EXAV-SCN-D02', 'EXAV-SCN-D04'} and
            all(r['findingSha256'] == digest(differences[r['id']]['finding']) and r['owner'] and
                set(r['decision'].split()) <= decisions.keys() for r in review['differenceBindings']),
            'Scenario difference drift')
    require({r['id'] for r in review['followUps']} == {f'ECON-F{i:03}' for i in range(1, 6)} and
            all(r['owner'] and r['requirement'] for r in review['followUps']), 'Follow-up ownership drift')
    # Exact reciprocal records keep implementing MAN/DEV controls reviewable.
    for file, heading in [('doc/parity/parity-economy-contract.md', 'Operation and MAN/DEV bindings'),
                          ('doc/parity/parity-actions.md', 'P8-01 economy workflow bindings'),
                          ('doc/parity/parity-manual.md', 'P8-01 economy source reconciliation')]:
        section = (ROOT / file).read_text().split('## ' + heading, 1)[1].split('\n## ', 1)[0]
        for row in operations.values():
            line = next((l for l in section.splitlines() if l.startswith('| `' + row['id'] + '` |')), '')
            listed = [q.strip() for q in line.split('|')[2].split(',')] if line else []
            require(line and listed == row['requirements'] and row['owner'] in line,
                    'Missing reciprocal MAN/DEV/action binding: ' + row['id'])
    contract = (ROOT / 'doc/parity/parity-economy-contract.md').read_text()
    require(all(f'| {d} |' in contract for d in decisions), 'Decision register not published')
    # Historical scale evidence for ECON-D012, from this repository's own history.
    try:
        historic = baseline['historicalComparisonRevision']
        bank = git('show', f'{historic}:{BASELINE_BANK}').decode('cp932')
        accounts = git('show', f'{historic}:{BASELINE_ACCOUNTS}').decode('cp932', errors='replace')
    except (OSError, subprocess.CalledProcessError):
        raise ValueError('Historical comparison unavailable (full git history required)')
    require('return 5000000-totalDebt;' in bank and 'this(1500*10000)' in accounts, 'Loan-limit scale evidence drift')
    require(set(locale['sourcePaths']) == {p for p in sources if p.endswith('.cs')}, 'Text source scope drift')
    expected_text = [r for r in actions['translationEntries'] if 'line' in r and r['path'].removeprefix('trunk/') in sources]
    require([r['sourceText'] for r in locale['sourceStrings']] == expected_text, 'Text/donor provenance drift')
    contribution_keys = {(r['sourceContribution']['path'], r['sourceContribution']['contributionId']) for r in review['contributions']}
    catalog_expected = [r for r in content['translationEntries'] if r['path'].removeprefix('trunk/') in sources and
                        r['path'].endswith('.xml') and (r['path'] != 'trunk/plugins/system/plugin.xml' or any(
                            p == r['path'] and 'contribution:' + i + '/' in r['key'] for p, i in contribution_keys))]
    require([r['sourceText'] for r in locale['catalogStrings']] == catalog_expected, 'Catalog/donor scope drift')
    for row in locale['sourceStrings'] + locale['catalogStrings']:
        old = row['sourceText']
        require(row['operation'] in operations and row['owner'] == operations[row['operation']]['owner'] and
                row['status'] == 'scope-reviewed-wording-not-shipped' and row['classification'] in TEXT_CLASSES and
                row['disposition'], 'Unclassified/overclaimed translation')
        require(sha(old['originalText'].encode()) == old['originalTextSha256'] and
                sources[old['path'].removeprefix('trunk/')]['sha256'] == old['sourceSha256'], 'Text source drift')
        if texts and 'line' in old:
            require(old['expression'] in texts[old['path'].removeprefix('trunk/')].splitlines()[old['line'] - 1],
                    'Pinned literal drift')
    require({r['id'] for r in locale['meaningDecisions']} == {f'ECON-T{i:03}' for i in range(1, 7)} and
            all(r['owner'] and r['decision'] for r in locale['meaningDecisions']), 'Meaning decision drift')
    if texts:
        absence = whole_tree_absence(source_root, authority['revision'], ledger)
        require(absence == EXPECTED_ABSENCE, 'Source absence evidence changed: ' + json.dumps(absence, sort_keys=True))
    return dict(sources=len(sources), resources=len(resources), operations=len(operations), decisions=len(decisions),
                corrections=len(CORRECTIONS), contributions=len(expected), controls=len(review['actions']),
                dataRecords=len(review['dataRecords']), streams=len(streams), callbacks=len(callbacks),
                sourceStrings=len(expected_text), catalogStrings=len(catalog_expected),
                scenarios=len(review['scenarioBindings']))


# Whole-tree claims behind ECON-D005/D016/D018/D022 and the price-listener disposition.
EXPECTED_ABSENCE = {
    'debtConstructorCallers': [],
    'addDebtCallers': ['core/world/accounting/Debt.cs'],
    'next2DExtCallers': [],
    'initParamsCallers': [],
    'stockFormHourGate': [],
    'canceledFalseAssignments': [],
    'persistentPriceSubscribers': [],
}


def whole_tree_absence(source_root, revision, ledger):
    hits = {k: set() for k in EXPECTED_ABSENCE}
    for path in ledger:
        if not path.endswith('.cs'):
            continue
        raw = git('show', f'{revision}:trunk/{path}', cwd=source_root)
        for line in code_lines(raw.decode('cp932', errors='replace')):
            if re.search(r'\bnew\s+Debt\s*\(', line):
                hits['debtConstructorCallers'].add(path)
            if re.search(r'\baddDebt\s*\(', line) and not re.search(r'void\s+addDebt', line):
                hits['addDebtCallers'].add(path)
            if 'Next2DExt(' in line and not re.search(r'int\s+Next2DExt', line):
                hits['next2DExtCallers'].add(path)
            if 'initParams(' in line and not re.search(r'void\s+initParams', line):
                hits['initParamsCallers'].add(path)
            if path.endswith('StockMarketForm.cs') and re.search(r'spanToOpen|isBusinessHour|\.status\b', line):
                hits['stockFormHourGate'].add(path)
            if 'financial.bank/' in path and re.search(r'\bcanceled\s*=\s*false', line):
                hits['canceledFalseAssignments'].add(path)
            if re.search(r'\bonPriceChanged\s*\+=', line):
                hits['persistentPriceSubscribers'].add(path)
    return {k: sorted(v) for k, v in hits.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Read-only check (also the default)')
    parser.add_argument('--source-root', type=Path, help='Explicit archive Git repository')
    args = parser.parse_args()
    print('P8-01 economy source specification:', json.dumps(validate(
        read('economy-review.json'), read('economy-localization-review.json'), args.source_root), sort_keys=True))


if __name__ == '__main__':
    main()
