#!/usr/bin/env python3
"""P9-01 pinned workflow/action-map contract and residual inventory; no runtime credit.

Joins every pinned ExAV source action, workflow, consumer route and EXAV-ACTION
finding, every MAN/DEV row and every text candidate to the existing delivery
overlays and source reviews, and assigns what remains to a P9 step or a recorded
disposition. Hand decisions live in doc/parity/workflow-rules.json; this script
derives doc/parity/workflow-review.json from them.

--check (default) regenerates and requires byte equality with the committed record.
--write rewrites it. --source-root additionally checks every planning-observation
excerpt, every action source file and the whole-tree absence claims against the
original Git blobs of the pinned revision, never a working-tree checkout.
"""
import argparse
import functools
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
PARITY = ROOT / 'doc/parity'
RULES = 'workflow-rules.json'
OUTPUT = 'workflow-review.json'
MANUAL_DOCS = ('doc/web-parity-manual.md', 'doc/web-parity-online-manual.md')
DEVELOPER_DOC = 'tmp/web-feature-parity-developer-docs.md'  # local-only; cross-checked when present
DEV_ROWS = ([f'DEV-P{i:02}' for i in range(1, 43)] + [f'DEV-D{i:02}' for i in range(1, 7)] +
            [f'DEV-A{i:02}' for i in range(1, 9)])
EXPECTED = dict(actions=1406, workflows=87, routes=46, findings=15, texts=3671, manRows=89, devRows=56)
ACTION_DISPOSITIONS = {'delivered', 'p9-closure', 'p9-residue', 'adaptation', 'infrastructure', 'later-phase',
                       'deferred', 'excluded', 'stretch', 'source-only', 'supporting-code'}
SCOPE_DISPOSITIONS = {'source-only-reference', 'source-only', 'authoring-reference', 'source-only-player-entry',
                      'excluded', 'supporting-code'}
STEP_DISPOSITIONS = {'p9-closure', 'p9-residue'}
ROW_DISPOSITIONS = {'closed-by-slices', 'p9-residue', 'historical-context', 'authoring-reference',
                    'proposal-no-credit', 'deferred'}
DECISION_STATUSES = {'owner-directed', 'owner-directed-empirical-gate', 'retain-source', 'existing-plan-adaptation'}
# Only slice records count as an existing MAN/DEV owner, not the P0 inventories.
INVENTORY_RECORDS = {'exav-action-review', 'exav-action-rules', 'exav-manual-review', 'exav-scenarios',
                     'workflow-review', 'workflow-rules'}
# Whole-tree claims behind P9-OBS-001/002 (comment-stripped C#).
ABSENCE_PATTERNS = {
    'weatherOverlayImplConstructed': r'\bnew\s+WeatherOverlayImpl\s*\(',
    'previewMapWindowConstructed': r'\bnew\s+PreviewMapWindow\s*\(',
    'previewFormConstructed': r'\bnew\s+PreviewForm\s*\(',
    'previewWorldBuilderReferences': r'\bIPreviewWorldBuilder\b',
}
EXPECTED_ABSENCE = {
    'weatherOverlayImplConstructed': [],
    'previewMapWindowConstructed': [],
    'previewFormConstructed': [],
    # Only the interface and its two implementer class headers; no consumer.
    'previewWorldBuilderReferences': ['core/contributions/common/FixedSizeStructureContribution.cs',
                                      'core/contributions/common/IPreviewWorldBuilder.cs',
                                      'core/contributions/structs/VarHeightBuildingContribution.cs'],
}
OBSERVATION_ABSENCE = {'P9-OBS-001': ['weatherOverlayImplConstructed'],
                       'P9-OBS-002': ['previewMapWindowConstructed', 'previewFormConstructed',
                                      'previewWorldBuilderReferences']}


def require(value, message):
    if not value:
        raise ValueError(message)


@functools.lru_cache(maxsize=None)
def pinned_revision():
    """Inputs are historical evidence: once this record is committed, read every
    input as of the commit that added it; before that, the working tree being signed.
    The rules and the generated record themselves are always the working tree."""
    try:
        revs = git('log', '--diff-filter=A', '--format=%H', '--', 'doc/parity/' + OUTPUT, cwd=ROOT).decode().split()
    except (OSError, subprocess.CalledProcessError):
        revs = []
    return revs[-1] if revs else None



def input_bytes(path):
    """Bytes of a repository-relative input path."""
    pinned = pinned_revision()
    if pinned is None or path in ('doc/parity/' + RULES, 'doc/parity/' + OUTPUT):
        return (ROOT / path).read_bytes()
    try:
        return git('show', f'{pinned}:{path}', cwd=ROOT)
    except (OSError, subprocess.CalledProcessError):
        raise ValueError(f'Input evidence unavailable at {pinned[:8]} (full git history required): {path}')


def parity_records():
    """Stems of the parity JSON records the inputs saw."""
    pinned = pinned_revision()
    if pinned is None:
        return sorted(f.stem for f in PARITY.glob('*.json'))
    names = git('ls-tree', '--name-only', pinned, 'doc/parity/', cwd=ROOT).decode().split()
    return sorted(Path(n).stem for n in names if n.endswith('.json'))


@functools.lru_cache(maxsize=None)
def _parsed(name):
    return json.loads(input_bytes('doc/parity/' + name))


def read(name):
    """Parsed input record; the rules are re-read so they may be edited and regenerated."""
    if name == RULES:
        return json.loads(input_bytes('doc/parity/' + name))
    return _parsed(name)  # shared and treated as read-only


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def git(*args, cwd):
    return subprocess.check_output(['git', '-C', str(cwd), *args], stderr=subprocess.DEVNULL)


def strip(path):
    return path.removeprefix('trunk/')


def tail(action_id, path):
    """The part of an action id after its source path."""
    marker = strip(path) + ':'
    return action_id.split(marker, 1)[1] if marker in action_id else action_id


def matches(match, action, path, overlay, review_paths):
    workflow = match.get('workflow')
    if workflow is not None and action['workflow'] not in ([workflow] if isinstance(workflow, str) else workflow):
        return False
    prefix = match.get('path')
    if prefix is not None and not (path.startswith(prefix) if prefix.endswith('/') else path == prefix):
        return False
    if 'id' in match and not re.search(match['id'], tail(action['id'], action['path'])):
        return False
    if 'overlay' in match and (overlay is None or overlay.get('operation') != match['overlay']):
        return False
    if match.get('reviewOwned') and not review_paths.get(path):
        return False
    return True


def overlay_rows(rules):
    """Action id -> overlay binding; one id may be bound by more than one overlay."""
    rows = defaultdict(list)
    for name, file in rules['overlays'].items():
        for row in read(file)['actions']:
            rows[row['id']].append(dict(overlay=name, operation=row.get('operation') or row.get('binding'),
                                        owner=row.get('owner') or {'station': 'P6'}.get(name),
                                        delivered=row.get('delivered')))
    return rows


def review_index(rules):
    paths = defaultdict(set)
    for name, file in rules['reviews'].items():
        for row in read(file)['sourceReviews']:
            paths[row['path']].add(name)
    return paths


def classify_actions(source, rules, overlays, review_paths):
    out, used = [], Counter()
    for action in source['actions']:
        path = strip(action['path'])
        bound = overlays.get(action['id'], [])
        p9 = [b for b in bound if b['owner'] and 'P9' in b['owner']]
        overlay = p9[0] if p9 else (bound[0] if bound else None)
        row = dict(id=action['id'], workflow=action['workflow'], scope=action['scope'])
        if action['scope'] != 'in-scope':
            require(action['scope'] in SCOPE_DISPOSITIONS, 'Unknown source scope: ' + action['scope'])
            row.update(disposition=action['scope'], owner='P0-03 scope decision',
                       basis='exav-action-review ' + action['status'])
            out.append(row)
            continue
        rule = next((i for i, r in enumerate(rules['actionRules'])
                     if ('overlay' in r['match']) == bool(bound) and
                     matches(r['match'], action, path, overlay, review_paths)), None)
        if rule is None:
            require(bound and not p9, 'Unassigned in-scope action: ' + action['id'])
            row.update(disposition='delivered', owner=bound[0]['owner'],
                       evidence=sorted({b['overlay'] + '-delivery' for b in bound}),
                       basis='delivery overlay binding')
            out.append(row)
            continue
        used[rule] += 1
        r = rules['actionRules'][rule]
        require(r['disposition'] in ACTION_DISPOSITIONS, 'Unknown disposition: ' + r['disposition'])
        require((r['disposition'] in STEP_DISPOSITIONS or r['disposition'] == 'adaptation') == ('step' in r),
                'Step/disposition mismatch in rule %d' % rule)
        require('step' not in r or r['step'] in rules['steps'], 'Unknown step in rule %d' % rule)
        evidence = sorted({b['overlay'] + '-delivery' for b in bound})
        if r.get('review'):
            require(r['review'] in review_paths.get(path, ()),
                    f"{action['id']} not in the {r['review']} review sources")
            evidence.append(r['review'] + '-review')
        if r['match'].get('reviewOwned'):
            evidence += sorted(n + '-review' for n in review_paths[path])
        owner = r.get('owner')
        if owner == 'owning reviews':
            owner = '/'.join(sorted(review_paths[path]))
        if bound and owner is None:
            owner = overlay['owner']
        row.update({k: v for k, v in dict(disposition=r['disposition'], owner=owner, step=r.get('step'),
                                          destination=r['destination'], basis=r['basis'],
                                          evidence=sorted(set(evidence)) or None).items() if v is not None})
        out.append(row)
    dead = [i for i in range(len(rules['actionRules'])) if not used[i]]
    require(not dead, 'Rules that match nothing: %s' % dead)
    return out


@functools.lru_cache(maxsize=None)
def record_citations():
    """MAN/DEV ids each slice record cites as a JSON string value."""
    out = []
    for stem in parity_records():
        if stem not in INVENTORY_RECORDS:
            text = input_bytes(f'doc/parity/{stem}.json').decode()
            out.append((stem, frozenset(re.findall(r'"((?:MAN|DEV)-[A-Z]\d\d)"', text))))
    return tuple(out)


def manual_rows(rules):
    defined = set()
    for doc in MANUAL_DOCS:
        defined |= set(re.findall(r'^\| *(MAN-[A-Z]\d\d)\b', input_bytes(doc).decode(), re.M))
    require(len(defined) == EXPECTED['manRows'], 'MAN denominator drift: %d' % len(defined))
    local = ROOT / DEVELOPER_DOC
    if local.exists():
        require(set(re.findall(r'\bDEV-[A-Z]\d\d\b', local.read_text())) == set(DEV_ROWS), 'DEV denominator drift')
    ids = sorted(defined) + DEV_ROWS
    require(set(rules['manualRows']) == set(ids), 'MAN/DEV assignment drift: %s' %
            sorted(set(rules['manualRows']) ^ set(ids)))
    cited = defaultdict(set)
    for stem, found in record_citations():
        for row in found & set(ids):
            cited[row].add(stem)
    rows = []
    for row in ids:
        r = rules['manualRows'][row]
        require(r['disposition'] in ROW_DISPOSITIONS, 'Unknown row disposition: ' + row)
        steps = r.get('steps', [])
        require(all(s in rules['steps'] for s in steps), 'Unknown step for ' + row)
        require((r['disposition'] == 'p9-residue') <= bool(steps), 'Residue row without a step: ' + row)
        if r['disposition'] == 'closed-by-slices':
            require(cited[row] or r.get('owner'), 'Closed row without an owning record: ' + row)
        rows.append({k: v for k, v in dict(id=row, disposition=r['disposition'], steps=steps or None,
                                           owner=r.get('owner'), records=sorted(cited[row]) or None).items()
                     if v is not None})
    return rows


def text_rows(source, rules, actions):
    entries = source['translationEntries']
    by_key = {(strip(t['path']), t['key']): i for i, t in enumerate(entries)}
    by_line = defaultdict(list)
    for i, t in enumerate(entries):
        if 'line' in t:
            by_line[(strip(t['path']), t['line'])].append(i)
    covered = defaultdict(set)
    for name, file in rules['localizationReviews'].items():
        for r in read(file)['sourceStrings']:
            if 'sourceText' in r:
                hits = [by_key.get((strip(r['sourceText']['path']), r['sourceText']['key']))]
            elif 'key' in r:
                hits = [by_key.get((r['source'], r['key']))]
            elif r.get('line') is None:
                continue  # plugin.xml catalog wording, outside the source-literal inventory
            else:
                line = by_line.get((r['source'], r['line']), [])
                hits = [i for i in line if entries[i]['originalText'] == r['ja']] or line
            hits = [i for i in hits if i is not None]
            require(hits, f'{name} localization row not in the text inventory: {r.get("id", r.get("key"))}')
            for i in hits:
                covered[i].add(name)
    steps_by_path = defaultdict(Counter)
    for a in actions:
        if a.get('step'):
            steps_by_path[a['id'].split(':', 3)[2]][a['step']] += 1
    groups = defaultdict(list)
    for i, t in enumerate(entries):
        path = strip(t['path'])
        if t['scope'] != 'in-scope':
            key = (path, t['scope'], None, None, None)
        elif covered[i]:
            key = (path, 'slice-reviewed', None, None, ','.join(sorted(covered[i])))
        else:
            rule = next((r for r in rules['textRules'] if path.startswith(r['match']['path'])), None)
            consumer = rule['step'] if rule else (steps_by_path[path].most_common(1)[0][0]
                                                    if steps_by_path[path] else None)
            key = (path, 'p9-residue', 'P9-15', consumer, None)
        groups[key].append(t['key'])
    rows = []
    for (path, disposition, step, consumer, reviews), keys in sorted(groups.items(), key=lambda x: (x[0][0], x[0][1])):
        rows.append({k: v for k, v in dict(path=path, disposition=disposition, step=step, consumer=consumer,
                                           reviews=reviews.split(',') if reviews else None, count=len(keys),
                                           keys=keys).items() if v is not None})
    return rows


def decode(raw):
    for encoding in ('utf-8-sig', 'cp932'):
        try:
            return raw.decode(encoding)
        except UnicodeDecodeError:
            pass
    raise ValueError('Undecodable source')


def observations(rules, ledger, source_root, revision):
    out = []
    for obs in rules['observations']:
        excerpts = []
        for e in obs['excerpts']:
            entry = ledger.get(e['path'])
            require(entry, 'Excerpt outside the pinned ledger: ' + e['path'])
            if source_root is not None:
                raw = git('show', f'{revision}:trunk/{e["path"]}', cwd=source_root)
                require(sha(raw) == entry['sha256'], 'Pinned source drift: ' + e['path'])
                lines = decode(raw).splitlines()
                require(e['line'] <= len(lines) and e['contains'] in lines[e['line'] - 1],
                        f'Pinned excerpt drift: {e["path"]}:{e["line"]}')
            excerpts.append(dict(e, sha256=entry['sha256'], gitBlob=entry['gitBlob']))
        require(obs.get('absence', []) == OBSERVATION_ABSENCE.get(obs['id'], []), 'Absence claim drift: ' + obs['id'])
        out.append(dict(obs, excerpts=excerpts, absence=OBSERVATION_ABSENCE.get(obs['id'])))
    return [{k: v for k, v in o.items() if v is not None} for o in out]


def whole_tree_absence(source_root, revision, ledger):
    hits = {k: set() for k in ABSENCE_PATTERNS}
    for path in ledger:
        if not path.endswith('.cs'):
            continue
        text = decode(git('show', f'{revision}:trunk/{path}', cwd=source_root))
        for line in text.splitlines():
            code = line.split('//', 1)[0]
            for key, pattern in ABSENCE_PATTERNS.items():
                if re.search(pattern, code):
                    hits[key].add(path)
    return {k: sorted(v) for k, v in hits.items()}


def build(source_root=None, rules=None):
    rules = rules if rules is not None else read(RULES)
    source = read('exav-action-review.json')
    baseline = read('exav-baseline.json')
    authority = {k: baseline[k] for k in ('sourceId', 'revision', 'subtree', 'engineVersion', 'pluginFamily')}
    require(source['source']['revision'] == authority['revision'], 'Action review revision drift')
    require((len(source['actions']), len(source['workflows']), len(source['consumerRoutes']), len(source['findings']),
             len(source['translationEntries'])) == tuple(EXPECTED[k] for k in
                                                         ('actions', 'workflows', 'routes', 'findings', 'texts')),
            'Source action/workflow/route/finding/text denominator drift')
    ledger = {strip(r['baselinePath']): r for r in read('exav-ledger.json')['fileInventory']}
    overlays = overlay_rows(rules)
    review_paths = review_index(rules)
    actions = classify_actions(source, rules, overlays, review_paths)
    if source_root is not None:
        for path, digest in sorted({(strip(a['path']), a['sourceSha256']) for a in source['actions']}):
            raw = git('show', f'{authority["revision"]}:trunk/{path}', cwd=source_root)
            require(sha(raw) == digest, 'Action source drift: ' + path)
        require(whole_tree_absence(source_root, authority['revision'], ledger) == EXPECTED_ABSENCE,
                'Whole-tree absence evidence changed')
    rows = manual_rows(rules)
    texts = text_rows(source, rules, actions)
    decisions = {d['id']: d for d in rules['decisions']}
    require(len(decisions) == len(rules['decisions']), 'Duplicate decision')
    obs_ids = {o['id'] for o in rules['observations']}
    for d in decisions.values():
        require(d['status'] in DECISION_STATUSES and d['authority'] and d['sourceBehavior'] and d['disposition'],
                'Incomplete decision: ' + d['id'])
        require(set(d['observations']) <= obs_ids and set(d['steps']) <= set(rules['steps']),
                'Unbound decision: ' + d['id'])
    for q in rules['ownerQuestions']:
        require(q['decision'] in decisions and q['comparison'] and
                (q['status'] == 'answered') == bool(q['answer'] and q['answeredOn']), 'Owner question drift: ' + q['id'])
    for f in rules['findings']:
        require(f['observation'] is None or f['observation'] in obs_ids, 'Unbound finding: ' + f['id'])
    for basis in {a['basis'] for a in actions}:
        if basis.startswith('P9-D'):
            require(basis in decisions, 'Unknown decision basis: ' + basis)
    exav_findings = {f['id']: f['workflow'] for f in source['findings']}
    for family in rules['selectorFamilies']:
        require(family['control'] and family['source'].split()[0] in ledger and input_bytes(family['component']),
                'Selector family drift: ' + family['id'])
    # Every workflow and consumer route is accounted for by its actions or an explicit P0 disposition.
    by_workflow = defaultdict(Counter)
    for a in actions:
        by_workflow[a['workflow']][a['disposition']] += 1
    workflows = []
    for name, w in sorted(source['workflows'].items()):
        workflows.append(dict(id=name, route=w['route'], destination=w['destination'], phases=w['phases'],
                              actions=dict(sorted(by_workflow[name].items())) or None,
                              findings=sorted(k for k, v in exav_findings.items() if v == name) or None))
    workflows = [{k: v for k, v in w.items() if v is not None} for w in workflows]
    routes = sorted({w['route'] for w in source['workflows'].values()})
    require(set(routes) == set(source['consumerRoutes']), 'Consumer route drift')
    steps = {}
    for step, title in rules['steps'].items():
        acts = [a for a in actions if a.get('step') == step]
        steps[step] = {k: v for k, v in dict(
            title=title,
            residueActions=sum(a['disposition'] == 'p9-residue' for a in acts) or None,
            closureActions=sum(a['disposition'] == 'p9-closure' for a in acts) or None,
            adaptationActions=sum(a['disposition'] == 'adaptation' for a in acts) or None,
            texts=sum(t['count'] for t in texts if t.get('step') == step) or None,
            consumerTexts=sum(t['count'] for t in texts if t.get('consumer') == step) or None,
            rows=[r['id'] for r in rows if step in r.get('steps', [])] or None,
            decisions=[d for d in decisions if step in decisions[d]['steps']] or None,
            selectorFamilies=[f['id'] for f in rules['selectorFamilies']] if step == 'P9-10' else None,
        ).items() if v is not None}
    counts = dict(
        actions=len(actions),
        actionDispositions=dict(sorted(Counter(a['disposition'] for a in actions).items())),
        residue=sum(a['disposition'] in STEP_DISPOSITIONS or a['disposition'] == 'adaptation' for a in actions),
        workflows=len(workflows), routes=len(routes), exavFindings=len(exav_findings),
        rows=len(rows), rowDispositions=dict(sorted(Counter(r['disposition'] for r in rows).items())),
        texts=sum(t['count'] for t in texts),
        textDispositions=dict(sorted(Counter(t['disposition'] for t in texts for _ in range(t['count'])).items())),
        decisions=len(decisions), ownerQuestions=len(rules['ownerQuestions']),
        openOwnerQuestions=sum(q['status'] != 'answered' for q in rules['ownerQuestions']),
        observations=len(rules['observations']), findings=len(rules['findings']))
    require(counts['texts'] == EXPECTED['texts'] and counts['rows'] == EXPECTED['manRows'] + EXPECTED['devRows'],
            'Output denominator drift')
    inputs = sorted({RULES, 'exav-action-review.json', 'exav-baseline.json', 'exav-ledger.json',
                     *rules['reviews'].values(), *rules['overlays'].values(), *rules['localizationReviews'].values()})
    return dict(
        schemaVersion=1, slice='P9-01', status=rules['status'], runtimeStatus=rules['runtimeStatus'],
        reviewedOn=rules['reviewedOn'], authority=authority, policy=rules['policy'],
        inputs=[dict(path='doc/parity/' + p, sha256=sha(input_bytes('doc/parity/' + p))) for p in inputs]
        + [dict(path=d, sha256=sha(input_bytes(d))) for d in MANUAL_DOCS],
        counts=counts, steps=steps, decisions=rules['decisions'], ownerQuestions=rules['ownerQuestions'],
        findings=rules['findings'], observations=observations(rules, ledger, source_root, authority['revision']),
        wholeTreeAbsence=EXPECTED_ABSENCE, selectorFamilies=rules['selectorFamilies'], workflows=workflows,
        actions=actions, rows=rows, texts=texts)


def render(review):
    return json.dumps(review, ensure_ascii=False, indent=1, sort_keys=False) + '\n'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Regenerate and compare (also the default)')
    parser.add_argument('--write', action='store_true', help='Rewrite the generated review')
    parser.add_argument('--source-root', type=Path, help='Explicit archive Git repository')
    args = parser.parse_args()
    review = build(args.source_root)
    text = render(review)
    target = PARITY / OUTPUT
    if args.write:
        target.write_text(text)
    else:
        require(target.exists() and target.read_text() == text, 'Generated workflow review drift; rerun with --write')
    print('P9-01 workflow contract:', json.dumps(review['counts'], sort_keys=True))


if __name__ == '__main__':
    main()
