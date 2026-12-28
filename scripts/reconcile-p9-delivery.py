#!/usr/bin/env python3
"""Reconcile P9-18 workflow delivery without rewriting the P9-01 review or the slice records.

The P9-01 review (doc/parity/workflow-review.json), the P9-02 fixtures, the P9-03..14 delivery
record (doc/parity/workflow-delivery.json) and the P9-15 localization overlay are generated
records with their own checks. This script joins them with the P9-16/17 browser witnesses and
the P9-HELP manual site into one phase record: every source action, MAN/DEV row, option, text
candidate, effect sound, menu icon and manual chapter is bound to runtime and help witnesses or
to a decision, and every item still open names its owner.

It imports no production code and runs nothing. A binding names files that must exist; it never
claims a witness ran. Fresh execution is recorded in doc/parity/p9-delivery-results.json.
"""
import argparse
import hashlib
import json
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'doc/parity/p9-delivery.json'

REVIEW = 'doc/parity/workflow-review.json'
FIXTURES = 'doc/parity/workflow-fixtures.json'
DELIVERY = 'doc/parity/workflow-delivery.json'
# The original FreeTrain sources, which the delivery record links to.
FREETRAIN_SE = 'https://github.com/rdmark/FreeTrainSE/blob/master/FreeTrain/'
OVERLAY = 'doc/parity/localization-overlay.json'
CONTENT = 'web/manual/src/content.ts'
DEEP_LINKS = 'web/src/lib/manual-site.ts'
EN = 'web/src/locales/en/app.json'
JA = 'web/src/locales/ja/app.json'
GLOSSARY = 'web/src/locales/glossary.json'


def read(path):
    return json.loads((ROOT / path).read_bytes())


def text(path):
    return (ROOT / path).read_text(encoding='utf-8')


def exists(path):
    # The signed delivery record retains paths from before documentation was moved.
    candidate = ROOT / path
    if not candidate.is_file() and candidate.parent == ROOT / 'doc':
        candidate = ROOT / 'doc/parity' / candidate.name.removeprefix('web-')
    return candidate.is_file()


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


# Earlier-phase records named by the P9-01 review's action evidence.
RECORDS = {name: f'doc/parity/{name}.json' for name in (
    'railway-review', 'terrain-review', 'train-review', 'station-review', 'station-delivery',
    'city-review', 'city-delivery', 'economy-review', 'economy-delivery')}

P9_ACTIONS = ('p9-residue', 'p9-closure', 'adaptation')
# Steps after P9-14 with no generated slice record of their own; P9-18 binds them here.
LATE_STEPS = ('P9-15', 'P9-16', 'P9-17', 'P9-HELP')
# Owners outside P9: a row whose only remaining owners are these is closed for P9.
LATER = ('P10', 'P11', 'UX3', 'P9-HELP-05')

HELP_FILES = ['web/manual/src/content.ts', 'web/manual/src/Manual.svelte', 'web/manual/src/main.ts',
              'web/manual/vite.config.ts', 'web/manual/README.md', 'web/src/ManualDialog.svelte',
              'web/src/lib/manual-site.ts', 'web/tests/browser/manual.spec.ts',
              '.github/workflows/manual-pages.yml', 'doc/web-parity-manual-site.md']
WITNESSES = {
    'P9-15': ['scripts/reconcile-localization.py', OVERLAY, GLOSSARY, 'web/scripts/check-locales.ts',
              'web/tests/browser/localization-closure.spec.ts', 'doc/web-parity-workflow-localization.md'],
    'P9-16': ['web/tests/browser/menus.spec.ts', 'web/src/App.svelte', 'web/src/lib/game-ui.ts'],
    'P9-17': ['web/tests/browser/workflow-lifecycle.spec.ts', 'web/tests/remote-client.test.ts',
              'tests/FreeTrain.Online.Tests/PlaybackRateTests.cs'],
    'P9-HELP': HELP_FILES,
}

# The three Help actions P9-01 assigned to P9-HELP (P9-D011).
HELP_ACTIONS = {
    'exav-883cf7d-trunk:command:core/framework/MainWindow.cs:menuItem_onlineHelp',
    'exav-883cf7d-trunk:surface:core/framework/MainWindow.cs:control:this.menuItem_help = new System.Windows.Forms.MenuItem(:1',
    'exav-883cf7d-trunk:surface:core/framework/MainWindow.cs:control:this.menuItem_onlineHelp = new System.Windows.Forms.MenuItem(:1',
}

# Rows whose remaining owners include a late step: the witness that closes that step's part.
# Help parts name manual sections (chapter, section), checked in both languages.
LATE_ROWS = {
    'MAN-A16': {'P9-17': 'Owner, Operator and Observer journeys on one committed fleet world: authority, drafts across '
                         'world replacement, cold rejoin, reconnect backoff and checkpoint restart (workflow-lifecycle.spec.ts).'},
    'MAN-A21': {'P9-HELP': [('saves', 'save'), ('troubleshooting', 'problems')]},
    'MAN-A22': {'P9-HELP': [('trains', 'groups'), ('interface', 'controls'), ('worlds', 'terrain'),
                            ('stations', 'diagnose'), ('interface', 'time'), ('saves', 'save')]},
    'MAN-E13': {'P9-HELP': [('saves', 'save'), ('troubleshooting', 'problems')]},
    'MAN-E16': {'P9-HELP': [('interface', 'time'), ('city', 'reports')]},
    'MAN-E17': {'P9-HELP': [('trains', 'buy'), ('railway', 'roads'), ('city', 'reports')]},
    'MAN-M07': {'P9-HELP': [('troubleshooting', 'report')]},
    'MAN-O10': {'P9-HELP': [('saves', 'save'), ('troubleshooting', 'problems')]},
    'MAN-O12': {'P9-HELP': [('troubleshooting', 'terms'), ('interface', 'time')]},
    'MAN-O14': {'P9-HELP': [('troubleshooting', 'terms'), ('troubleshooting', 'report')]},
    'MAN-W12': {'P9-HELP': [('troubleshooting', 'report'), ('troubleshooting', 'problems'), ('saves', 'save')]},
    'DEV-P23': {'P9-HELP': [('troubleshooting', 'problems'), ('troubleshooting', 'report')]},
    'DEV-A08': {'P9-HELP': [('troubleshooting', 'terms'), ('troubleshooting', 'report')]},
}
# Parts a late step leaves open, with the owner that takes them.
LATE_REMAINING = {
    'MAN-A21': ['P10'], 'MAN-A22': ['P9-HELP-05', 'P11'], 'MAN-E13': ['P10'], 'MAN-O10': ['P10'],
    'DEV-A08': ['P10', 'P11'],
}

# Glossary decisions that promise a manual explanation: the section and the EN/JA wording it needs.
MANUAL_TERMS = {'bus': (('city', 'reports'), 'Bus', '「バス」')}

OPEN_ITEMS = [
    {'item': 'P9-HELP-05: refresh the save/import/recovery chapters and accept every chapter against P10 behavior',
     'owner': 'P10 (P9-HELP-05)'},
    {'item': 'Historical import, MRU and additional recovery paths (MAN-A21, MAN-E13, MAN-M01, MAN-O10)', 'owner': 'P10'},
    {'item': 'Operator and authoring documents for stable ids, pack errors and compatibility limits (DEV-A08)',
     'owner': 'P10/P11'},
    {'item': 'Real devices and other browser engines (P9-16/P9-17 exit criteria)', 'owner': 'UX3'},
    {'item': 'UI performance budgets and Fastest (8×) beyond the P9-04 empirical gate', 'owner': 'P11'},
    {'item': 'Weather overlay', 'owner': 'STRETCH-WEATHER'},
    {'item': 'Legacy WAV/BMP effect and icon sources', 'owner': 'POST-ASSETS'},
]

# Items P9-18 left open that P9-19 closes: its four P9-19 items, and BGM, which BGM-01–06 delivered (doc/parity/parity-p9-acceptance.md).
CLOSED_BY_P9_19 = [
    {'item': 'BGM playback (BGM-01–06)',
     'resolution': 'Delivered by BGM-01–06 under OWNER-BGM-2026-12-15, which reverses OWNER-AUDIO-2026-10-27; the owner listened '
                   'in Chrome, Firefox and Safari (BGM-05). doc/parity/bgm-delivery.json binds it.'},
    {'item': 'Owner look at the bank and securities menu icons (P9-D018)',
     'resolution': 'The owner approved the look as shown on 16 December 2026 (OWNER-MENU-ICONS-2026-12-16); ownerReview is '
                   'recorded in the P9-03 delivery record.'},
    {'item': 'P9-16 automated accessibility check per panel family',
     'resolution': 'localization-closure.spec.ts checks every surface (18 menu panels, the inspector, 17 task cards, the catalog '
                   'from a task and from View, the manual, About, Credits, License and Installed plugins) in EN and JA at 1280 '
                   'and 360 px: named controls, dialogs, images and regions, resolvable ARIA and label references, unique ids, '
                   'no positive tabindex and focus inside a modal dialog. Its first run found the category-tree toggle naming '
                   'a closed region in aria-controls (P9-19-F006, fixed in CatalogTree.svelte); EN and JA then pass.'},
    {'item': 'P9-15 observation: at 360 px, View → Building catalog toggled the catalog closed after the 1280 px pass',
     'resolution': 'Not reproduced at the reviewed base: localization-closure.spec.ts opens the catalog from View → Building '
                   'catalog at 1280 and then 360 px, in EN and JA, after the tasks have opened and closed it, and it shows '
                   'each time; a second choice closes it. The spec now keeps that path.'},
    {'item': 'P9-14 recorded failure: train-information colour-template checkpoint expects day pixels at night',
     'resolution': 'Test assumption, not a product fault: the fixture clock is at 01:40 and Day and night follows the clock by '
                   'default since P9-05, so the map draws night shades. The test now pins Always day; night shades keep their '
                   'own test.'},
]

FINDINGS = [
    {'id': 'P9-18-F001', 'status': 'fixed',
     'finding': 'The P9-15 glossary decision for Bus/バス says the manual explains the RoadService account category, '
                'but no manual chapter did. City and economy → Read the accounts now says road construction is booked '
                'under Bus and that there are no buses, in EN and JA; MANUAL_TERMS checks it.'},
    {'id': 'P9-18-F002', 'status': 'fixed', 'firstBad': '9f494f4c',
     'finding': 'check-project-boundaries.py had failed since the Scenarios library joined the solution, which stopped '
                'check-web-prototype.sh at its first step. The allowlist now has Scenarios → Content, Persistence and '
                'Server → Scenarios, matching the project references.'},
    {'id': 'P9-18-F003', 'status': 'fixed', 'firstBad': 'after P9-15',
     'finding': 'The P9-15 overlay pinned the live EN/JA locale files and counted their messages, so two later messages '
                'made reconcile-localization.py --check fail with no change in any classification. Following the P7-33 '
                'policy it now pins only the review and glossary; the bound EN/JA texts it embeds still re-prove closure.'},
    {'id': 'P9-18-F004', 'status': 'fixed', 'firstBad': 'P9-05',
     'finding': 'test_inventory_parity still required the historical night registry id that P9-05 replaced with the '
                'day-night choice (OWNER-APPEARANCE-2026-12-06); P9-15 recorded the failure. The test now relocates '
                'night to day-night, as it already relocates controller to fleet.'},
]


def manual_chapters(source):
    """Chapters and section ids per locale, read from the manual's content.ts."""
    en_start = source.index('  en: [')
    ja_start = source.index('  ja: [')
    result = {}
    for locale, body in (('en', source[en_start:ja_start]), ('ja', source[ja_start:])):
        chapters = []
        for match in re.finditer(r"\{ id: '([a-z0-9-]+)', title: '((?:[^'\\]|\\.)*)', (intro|body):", body):
            if match.group(3) == 'intro':
                chapters.append({'id': match.group(1), 'title': match.group(2), 'sections': [],
                                 'start': match.start()})
            else:
                assert chapters, f'Manual section before a chapter: {match.group(1)}'
                chapters[-1]['sections'].append(match.group(1))
        for index, chapter in enumerate(chapters):
            end = chapters[index + 1]['start'] if index + 1 < len(chapters) else len(body)
            chapter['text'] = body[chapter.pop('start'):end]
        result[locale] = chapters
    return result


def section_text(chapter_text, section):
    start = chapter_text.index(f"{{ id: '{section}',")
    following = chapter_text.find('{ id: ', start + 1)
    return chapter_text[start:following if following >= 0 else len(chapter_text)]


def manual(chapters):
    en, ja = chapters['en'], chapters['ja']
    assert [c['id'] for c in en] == [c['id'] for c in ja], 'Manual chapters differ between EN and JA'
    ids = {c['id'] for c in en}
    for left, right in zip(en, ja):
        assert left['sections'] == right['sections'], f"Manual sections differ between EN and JA: {left['id']}"
        assert left['sections'], f"Manual chapter has no sections: {left['id']}"
    for locale in ('en', 'ja'):
        for chapter in chapters[locale]:
            assert exists(f"web/manual/{locale}/{chapter['id']}.html"), f"Manual page missing: {locale}/{chapter['id']}"
            for link in re.findall(r"links: \[([^\]]*)\]", chapter['text']):
                for target in re.findall(r"'([a-z0-9-]+)'", link):
                    assert target in ids, f"Manual link to unknown chapter: {chapter['id']} → {target}"
    source = text(CONTENT)
    shots = sorted(set(re.findall(r"file: '([^']+)'", source)))
    for shot in shots:
        assert exists(f'web/manual/public/screenshots/{shot}'), f'Manual screenshot missing: {shot}'
    sections = {(c['id'], s) for c in en for s in c['sections']}
    links = sorted(set(re.findall(r"'([a-z0-9-]+)\.html#([a-z0-9-]+)'", text(DEEP_LINKS))))
    for chapter, section in links:
        assert (chapter, section) in sections, f'In-game deep link to unknown manual section: {chapter}#{section}'
    return {
        'chapters': [{'id': c['id'], 'en': c['title'], 'ja': j['title'], 'sections': c['sections']} for c, j in zip(en, ja)],
        'pages': {locale: [f"web/manual/{locale}/{c['id']}.html" for c in en] for locale in ('en', 'ja')},
        'screenshots': shots,
        'deepLinks': [f'{c}.html#{s}' for c, s in links],
    }


def help_section(chapters, chapter, section):
    for locale in ('en', 'ja'):
        match = next((c for c in chapters[locale] if c['id'] == chapter), None)
        assert match and section in match['sections'], f'Help witness missing: {locale} {chapter}#{section}'
    return f'{chapter}#{section}'


def actions(review, delivery):
    bound = {}
    for step, record in delivery['slices'].items():
        for action in record['actions']:
            assert action['id'] not in bound, f"Action bound twice: {action['id']}"
            bound[action['id']] = step
    by_id = {a['id']: a for a in review['actions']}
    for action_id in bound:
        assert action_id in by_id, f'Delivery binds an action the review does not list: {action_id}'
        assert by_id[action_id]['disposition'] in P9_ACTIONS, f'Delivery binds a non-P9 action: {action_id}'
    help_bound = []
    per_step = Counter()
    others = Counter()
    for action in review['actions']:
        if action['disposition'] in P9_ACTIONS:
            if action['id'] in HELP_ACTIONS:
                assert action.get('step') == 'P9-HELP' and action['id'] not in bound, f"Help action rebound: {action['id']}"
                help_bound.append({'id': action['id'], 'destination': action['destination'], 'decision': action['basis'],
                                   'witnesses': ['web/src/ManualDialog.svelte', 'web/src/lib/manual-site.ts',
                                                 'web/tests/browser/manual.spec.ts']})
                per_step['P9-HELP'] += 1
                continue
            assert action['id'] in bound, f"Unbound P9 action: {action['id']}"
            if action['disposition'] == 'p9-residue':
                assert action.get('step') == bound[action['id']], (
                    f"Residue action bound outside its step: {action['id']} ({action.get('step')} → {bound[action['id']]})")
            per_step[bound[action['id']]] += 1
        else:
            evidence = action.get('evidence') or []
            for name in evidence:
                assert name in RECORDS and exists(RECORDS[name]), f'Unresolved action evidence: {name}'
            assert evidence or action.get('basis'), f"Action has neither evidence nor decision: {action['id']}"
            others[action['disposition']] += 1
    assert set(HELP_ACTIONS) == {a['id'] for a in help_bound}, 'P9-HELP action set changed'
    return {
        'total': len(review['actions']),
        'p9': sum(per_step.values()),
        'boundBySlice': dict(sorted(per_step.items())),
        'earlierOrDecided': dict(sorted(others.items())),
        'evidenceRecords': {name: RECORDS[name] for name in sorted(RECORDS)},
        'helpActions': help_bound,
    }


def rows(review, delivery, overlay, chapters):
    latest = {}
    for step, record in delivery['slices'].items():
        for row in record['rows']:
            latest[row['id']] = {'step': step, **row}
    for row in overlay['rows']:
        latest[row['id']] = {'step': 'P9-15', **row}
    result = []
    dispositions = Counter()
    for row in review['rows']:
        dispositions[row['disposition']] += 1
        if row['disposition'] != 'p9-residue':
            continue
        last = latest.get(row['id'])
        remaining = list(last['remaining']) if last else [s for s in row['steps'] if s in LATE_STEPS]
        if last is None:
            assert remaining, f"Residue row with no slice record and no late step: {row['id']}"
        closed_by = sorted({s for s, r in delivery['slices'].items() for x in r['rows'] if x['id'] == row['id']})
        witnesses = {}
        for owner in [r for r in remaining if r in LATE_STEPS]:
            binding = LATE_ROWS.get(row['id'], {}).get(owner)
            assert binding, f"Row left to {owner} has no P9-18 binding: {row['id']}"
            witnesses[owner] = ([help_section(chapters, c, s) for c, s in binding]
                                if owner == 'P9-HELP' else binding)
            if owner == 'P9-15':
                assert row['id'] in {r['id'] for r in overlay['rows']}, f"P9-15 row not in the overlay: {row['id']}"
            closed_by.append(owner)
        remaining = [r for r in remaining if r not in LATE_STEPS] + LATE_REMAINING.get(row['id'], [])
        for owner in remaining:
            assert owner in LATER, f"Row {row['id']} still waits on a P9 step: {owner}"
        result.append({'id': row['id'], 'status': 'closed' if not remaining else 'closed-for-P9',
                       'closedBy': sorted(set(closed_by)), 'remaining': sorted(set(remaining)), 'helpWitnesses': witnesses})
    extra = set(LATE_ROWS) - {r['id'] for r in result}
    assert not extra, f'P9-18 binds rows that are not residue: {sorted(extra)}'
    return dict(sorted(dispositions.items())), result


def texts(review, overlay, en, ja):
    residue = {(t['path'], key) for t in review['texts'] if t['disposition'] == 'p9-residue' for key in t['keys']}
    classified = {(t['path'], t['key']): t for t in overlay['texts']}
    assert residue == set(classified), (
        f'P9-15 overlay does not classify exactly the residue texts: {len(residue - set(classified))} missing, '
        f'{len(set(classified) - residue)} extra')
    keys = sorted({k for t in overlay['texts'] if t['class'] == 'presentation' for k in t['keys']})
    for key in keys:
        assert en.get(key) and ja.get(key), f'Presentation text bound to a missing EN/JA message: {key}'
    counts = Counter()
    for group in review['texts']:
        counts[group['disposition']] += group['count']
    assert sum(counts.values()) == review['counts']['texts'], 'Text candidate total changed'
    return {'candidates': sum(counts.values()), 'byDisposition': dict(sorted(counts.items())),
            'residueByClass': dict(sorted(Counter(t['class'] for t in overlay['texts']).items())),
            'boundLocaleKeys': len(keys)}


def options(delivery):
    slice_ = delivery['slices']['P9-14']
    storage = {s['key']: s['file'] for s in slice_['storage']}
    scopes = Counter()
    for option in slice_['options']:
        scopes[option['scope']] += 1
        assert option['scope'] in ('local', 'world-rule', 'native-only', 'retired'), f"Unknown option scope: {option['field']}"
        if option['scope'] == 'local':
            assert option['key'] in storage, f"Local option without an inventoried storage key: {option['field']}"
            assert exists(storage[option['key']]), f"Storage writer missing: {option['key']}"
            assert any(f"'{option['key']}'" in text(p.relative_to(ROOT)) for p in sorted((ROOT / 'web/src').rglob('*.ts'))), (
                f"Storage key not defined in the client: {option['key']}")
        if option['scope'] == 'world-rule':
            assert option['owner'], f"World rule without an owner: {option['field']}"
    return {'fields': len(slice_['options']), 'byScope': dict(sorted(scopes.items())), 'storageKeys': len(storage)}


def sounds(delivery):
    result = []
    for sound in delivery['slices']['P9-09']['files']:
        assert exists(sound['served']), f"Effect sound missing: {sound['effect']}"
        assert sound['source'].startswith(FREETRAIN_SE), f"Effect source is not in FreeTrain SE: {sound['effect']}"
        assert sha(sound['served']) == sound['sourceSha256'], f"Served effect differs from its source: {sound['effect']}"
        result.append({'effect': sound['effect'], 'served': sound['served'], 'sha256': sha(sound['served'])})
    return result


def icons(delivery):
    result = []
    for icon in delivery['slices']['P9-03']['icons']:
        assert exists(icon['file']), f"Menu icon missing: {icon['file']}"
        assert icon['source'].startswith(FREETRAIN_SE), f"Menu icon source is not in FreeTrain SE: {icon['file']}"
        assert icon['ownerReview'].startswith('approved'), f"Menu icon look not approved: {icon['file']}"
        result.append({'file': icon['file'], 'kept': icon['kept'], 'ownerReview': icon['ownerReview']})
    return result


def glossary_help(glossary, chapters):
    result = []
    terms = {t['id']: t for t in glossary['terms']}
    for term, ((chapter, section), en_form, ja_form) in MANUAL_TERMS.items():
        assert term in terms, f'Glossary term missing: {term}'
        for locale, form in (('en', en_form), ('ja', ja_form)):
            body = next(c['text'] for c in chapters[locale] if c['id'] == chapter)
            assert form in section_text(body, section), f'Manual does not explain {term} in {locale} {chapter}#{section}'
        result.append({'term': term, 'section': f'{chapter}#{section}'})
    promised = {t['id'] for t in glossary['terms'] if 'manual' in t['decision'].lower()}
    assert promised <= set(MANUAL_TERMS), f'Glossary terms promise a manual explanation: {sorted(promised - set(MANUAL_TERMS))}'
    return result


def distribution(chapters):
    dockerfile = text('deploy/Dockerfile')
    assert 'COPY --from=frontend /source/web/dist/ wwwroot/' in dockerfile, 'Image no longer serves web/dist'
    assert 'manual/dist' not in dockerfile, 'Image copies the manual artifact'
    assert 'manual/' not in text('web/vite.config.ts'), 'Game build includes manual sources'
    site = text('web/manual/vite.config.ts')
    assert "outDir: resolve(root, 'dist')" in site, 'Manual build output is not web/manual/dist'
    pages = re.search(r"const pages = \[([^\]]*)\]", site)
    assert pages and re.findall(r"'([a-z0-9-]+)'", pages.group(1)) == [c['id'] for c in chapters['en']], (
        'Manual build entry points differ from the chapters')
    assert 'path: web/manual/dist' in text('.github/workflows/manual-pages.yml'), 'Pages workflow does not publish the manual'
    return {'game': 'web/dist, served from the image as wwwroot', 'manual': 'web/manual/dist, published by manual-pages.yml',
            'imageExcludesManual': True}


def decisions(review, delivery):
    for decision in review['decisions']:
        assert decision['disposition'], f"Decision without disposition: {decision['id']}"
    for question in review['ownerQuestions']:
        assert question['status'] == 'answered', f"Owner question open: {question['id']}"
    known = {d['id'] for d in review['decisions']}
    for step, record in delivery['slices'].items():
        for item in record.get('decisions') or []:
            ident = item['id'] if isinstance(item, dict) else item
            assert ident in known or ident.startswith('OWNER-'), f'{step} cites an unknown decision: {ident}'
    return {'decisions': len(review['decisions']), 'ownerQuestions': len(review['ownerQuestions']), 'openOwnerQuestions': 0}


def reconcile():
    review, delivery, overlay = read(REVIEW), read(DELIVERY), read(OVERLAY)
    assert {i['path']: i['sha256'] for i in delivery['inputs']}[REVIEW] == sha(REVIEW), 'Delivery record predates the review'
    assert {i['path']: i['sha256'] for i in overlay['inputs']}[REVIEW] == sha(REVIEW), 'Overlay predates the review'
    for step, files in WITNESSES.items():
        for path in files:
            assert exists(path), f'{step} witness missing: {path}'
    chapters = manual_chapters(text(CONTENT))
    manual_record = manual(chapters)
    row_dispositions, residue_rows = rows(review, delivery, overlay, chapters)
    action_record = actions(review, delivery)
    record = {
        'schemaVersion': 1,
        'step': 'P9-18',
        'title': 'Workflow content, localization and evidence reconciliation',
        'status': 'delivered',
        'deliveredOn': '2026-12-14',
        'scope': 'bundled browser/portable and clean distribution',
        'inputs': [{'path': p, 'sha256': sha(p)} for p in (REVIEW, FIXTURES, DELIVERY, OVERLAY)],
        'actions': action_record,
        'rows': {'total': len(review['rows']), 'byDisposition': row_dispositions, 'residue': residue_rows},
        'texts': texts(review, overlay, read(EN), read(JA)),
        'options': options(delivery),
        'sounds': sounds(delivery),
        'icons': icons(delivery),
        'manual': manual_record,
        'glossaryHelp': glossary_help(read(GLOSSARY), chapters),
        'decisions': decisions(review, delivery),
        'distribution': distribution(chapters),
        'witnesses': WITNESSES,
        'findings': FINDINGS,
        'openItems': OPEN_ITEMS,
        'closedByP9_19': CLOSED_BY_P9_19,
    }
    record['counts'] = {
        'actions': action_record['total'], 'p9Actions': action_record['p9'],
        'rows': len(review['rows']), 'residueRows': len(residue_rows),
        'residueRowsClosed': sum(r['status'] == 'closed' for r in residue_rows),
        'texts': record['texts']['candidates'], 'options': record['options']['fields'],
        'sounds': len(record['sounds']), 'icons': len(record['icons']),
        'chapters': len(record['manual']['chapters']),
        'sections': sum(len(c['sections']) for c in record['manual']['chapters']),
        'openItems': len(OPEN_ITEMS),
    }
    return record


def render(record):
    return json.dumps(record, ensure_ascii=False, indent=2) + '\n'


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='fail if the committed record differs')
    args = parser.parse_args(argv)
    current = render(reconcile())
    if args.check:
        if not OUTPUT.is_file() or OUTPUT.read_text(encoding='utf-8') != current:
            raise SystemExit(f'{OUTPUT.relative_to(ROOT)} is stale; run scripts/reconcile-p9-delivery.py')
        print(f'{OUTPUT.relative_to(ROOT)} is current')
        return
    OUTPUT.write_text(current, encoding='utf-8')
    print(f'wrote {OUTPUT.relative_to(ROOT)}')


if __name__ == '__main__':
    main()
