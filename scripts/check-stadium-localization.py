#!/usr/bin/env python3
"""P8-19 checks for the soccer stadium's EN/JA text.

Binds content/localization/exav-stable-bundled/stadium-en.json to the 40
presentation-classified stadium strings of P8-01's economy localization review
(OpponentTeam names, StadiumPropertyDialog labels, the ContributionImpl tool name and
description), and every non-opponent entry to its key in web/src/locales/{en,ja}/app.json:
English is the reviewed `text`; Japanese is the source text with only mnemonics,
trailing colons and half-width katakana normalized. English opponent names (ECON-T010)
consolidated from the historical English release are read back from this repository's
history (original FreeTrain 1f755ca). Read-only. --source-root also
re-reads each literal from the pinned original Git objects.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import unicodedata

ROOT = Path(__file__).resolve().parents[1]
OVERLAY = ROOT / 'content/localization/exav-stable-bundled/stadium-en.json'
REVIEW = ROOT / 'doc/parity/economy-localization-review.json'
LOCALES = {l: ROOT / f'web/src/locales/{l}/app.json' for l in ('en', 'ja')}
PLUGIN = 'trunk/plugins/org.kohsuke.freetrain.soccerStadium/'
CLASSIFICATIONS = {'fictional-proper-noun', 'dialog-presentation', 'message-composition'}
JAPANESE = re.compile(r'[぀-ヿ㐀-鿿＀-￯]')
TEAM = re.compile(r"[A-Z][A-Za-z']*( [A-Z][A-Za-z']*)*")
HISTORICAL = dict(revision='1f755ca6f291253b8cd5024ef53402b85d467170',
                  path='plugins/org.kohsuke.freetrain.soccerStadium/src/OpponentTeam.cs')
HISTORICAL_SHA256 = '9dca8d5bdd6c3e1a32b3af001ac2ed9f48f29525f0a88de21c04b692a7bb242f'
HISTORICAL_COUNT = 9
RECORD_PARTS = ('heading', 'wins', 'losses', 'draws')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def presented_japanese(original):
    """The dialog's Japanese as the browser presents it: no (&X)/& mnemonic, no
    trailing colon, NFKC (half-width katakana become full-width)."""
    text = re.sub(r'\(&[A-Za-z]\)', '', original).replace('&', '')
    return unicodedata.normalize('NFKC', text.rstrip(':'))


def historical_lines():
    blob = subprocess.check_output(['git', '-C', str(ROOT), 'show', f'{HISTORICAL["revision"]}:{HISTORICAL["path"]}'])
    require(sha(blob) == HISTORICAL_SHA256, 'Historical OpponentTeam.cs drift')
    return blob.decode('utf-8-sig').splitlines()


def check(source_root=None, overlay=None, locales=None, historical=None):
    overlay = overlay or json.loads(OVERLAY.read_text())
    locales = locales or {l: json.loads(p.read_text()) for l, p in LOCALES.items()}
    review = json.loads(REVIEW.read_text())
    require(overlay['schemaVersion'] == 1 and overlay['slice'] == 'P8-19' and overlay['packId'] == 'exav-stable-bundled' and
            overlay['sourceRevision'] == review['authority']['revision'] and overlay['sourceLocale'] == 'ja', 'Overlay identity')
    require([d['id'] for d in overlay['meaningDecisions']] == ['ECON-T010'] and
            all(d['owner'] and d['decision'] for d in overlay['meaningDecisions']), 'Meaning decision drift')
    rows = {(r['sourceText']['path'], r['sourceText']['key']): r for r in review['sourceStrings']
            if r['sourceText']['path'].startswith(PLUGIN) and r['classification'] == 'presentation-or-dynamic-wording'}
    require(len(rows) == 40, 'P8-01 stadium presentation strings changed')
    entries = overlay['entries']
    bound = [(e['sourcePath'], e['sourceKey']) for e in entries.values()]
    require(len(set(bound)) == len(bound) == 40 and set(bound) == rows.keys(), 'Coverage drift: ' + str(sorted(set(bound) ^ rows.keys())))
    record, opponents, consolidated = {}, [], 0
    historical = historical or historical_lines()
    for key, e in entries.items():
        t = rows[(e['sourcePath'], e['sourceKey'])]['sourceText']
        require(e['original'] == t['originalText'] and e['originalTextSha256'] == t['originalTextSha256'] == sha(e['original'].encode())
                and e['sourceSha256'] == t['sourceSha256'] and e['line'] == t['line'], 'P8-01 text drift: ' + key)
        require(e['classification'] in CLASSIFICATIONS and e['status'] == 'wording-reviewed' and e['owner'], 'Unclassified: ' + key)
        text = e['text']
        require(isinstance(text, str) and text.strip() and not JAPANESE.search(text), 'Missing/unreviewed English: ' + key)
        if e['classification'] == 'fictional-proper-noun':
            require(key == f'opponent/{e["opponent"]}' and e['sourceKey'].endswith(f':{e["opponent"] + 1}') and
                    e['sourcePath'].endswith('/OpponentTeam.cs') and TEAM.fullmatch(text), 'Opponent English name: ' + key)
            origin = e['englishOrigin']
            if origin != 'owner-parody':
                require(isinstance(origin, dict) and {k: origin.get(k) for k in HISTORICAL} == HISTORICAL and
                        isinstance(origin.get('line'), int) and 0 < origin['line'] <= len(historical) and
                        f'new OpponentTeam("{text}",' in historical[origin['line'] - 1] and
                        not historical[origin['line'] - 1].lstrip().startswith('//'), 'Historical English name: ' + key)
                consolidated += 1
            opponents.append((e['opponent'], text))
            continue
        app = e['appKey']
        require(locales['en'].get(app) == text and locales['ja'].get(app) == e['ja'], 'App wording drift: ' + key)
        if e['classification'] == 'message-composition':
            record[key.rsplit('/', 1)[1]] = e
        else:
            require(e['ja'] == presented_japanese(e['original']), 'Japanese is not the source text: ' + key)
    require(sorted(i for i, _ in opponents) == list(range(18)) and len({t for _, t in opponents}) == 18, 'Opponent table drift')
    require(consolidated == HISTORICAL_COUNT, 'Consolidated historical names: ' + str(consolidated))
    # labelwinlose: "今シーズン対戦成績　 "+Wins+"勝 "+Loses+"敗 "+Draws+"分" as one template.
    require(sorted(record) == sorted(RECORD_PARTS) and len({e['appKey'] for e in record.values()}) == 1, 'Season record parts')
    template = record['heading']['ja']
    require(re.sub(r'\{(wins|losses|draws)\}', '', template) == ''.join(record[p]['original'] for p in RECORD_PARTS) and
            [m for m in re.findall(r'\{(\w+)\}', template)] == ['wins', 'losses', 'draws'] and
            sorted(re.findall(r'\{(\w+)\}', record['heading']['text'])) == ['draws', 'losses', 'wins'], 'Season record template')
    archive = None
    if source_root:
        revision = overlay['sourceRevision']
        for key, e in entries.items():
            blob = subprocess.check_output(['git', '-C', str(source_root), 'show', f'{revision}:{e["sourcePath"]}'])
            require(sha(blob) == e['sourceSha256'], 'Archive drift: ' + e['sourcePath'])
            line = blob.decode('cp932').splitlines()[e['line'] - 1]
            require(json.dumps(e['original'], ensure_ascii=False) in line, 'Literal not on its source line: ' + key)
        archive = revision
    return dict(entries=len(entries), opponents=len(opponents), historical=consolidated, appKeys=len({e['appKey'] for e in entries.values() if 'appKey' in e}),
                archive=archive)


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
        print('Stadium localization error: ' + str(error), file=sys.stderr)
        sys.exit(1)
