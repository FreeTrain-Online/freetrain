#!/usr/bin/env python3
"""BGM delivery record: the three bundled ExAV bgm contributions as rendered recordings.

Owner decision OWNER-BGM-2026-12-15 reversed the BGM deferral (OWNER-AUDIO-2026-10-27). This record
binds each in-scope bgm contribution of the P0-03 review to its source MIDI file, its committed Ogg Opus
recording and loop region, and to the player, witnesses and owner acceptance. It supersedes the P6
station delivery record's deferred-P2-audio class for exactly these contributions; that record and the
P6 acceptance evidence pinning it are left unchanged. doc/parity/registered-contributions.json reads
this record after the station record (scripts/reconcile-registered-contributions.py).

  python3 scripts/reconcile-bgm-delivery.py --write   # regenerate doc/parity/bgm-delivery.json
  python3 scripts/reconcile-bgm-delivery.py --check   # fail when the record is stale or a binding drifts

Standard library only. Also runs scripts/render-bgm.py --check (sources, recordings and pins).
"""
import argparse
import contextlib
import hashlib
import importlib.util
import io
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/bgm-delivery.json'
ACTIONS = 'doc/parity/exav-action-review.json'
STATION = 'doc/parity/station-delivery.json'
CATALOG = 'web/public/content/bundled-v2/catalog.json'
SPEC = importlib.util.spec_from_file_location('render_bgm', ROOT / 'scripts/render-bgm.py')
render_bgm = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(render_bgm)

DECISION = {
    'id': 'OWNER-BGM-2026-12-15', 'decidedOn': '2026-12-15', 'decidedBy': 'project owner',
    'reverses': 'OWNER-AUDIO-2026-10-27',
    'decision': 'Background music returns to scope as pre-rendered recordings of the three bundled ExAV MIDI '
                'compositions, emulating the PC-98 YM2608 (OPNA) FM chip, played through Web Audio. Runtime MIDI '
                'synthesis stays removed. Core: Nuked OPNA-LLE, ymfm as the fallback. Commit the Ogg Opus '
                'recordings and the render script; keep the MIDI files; do not vendor libOPNMIDI or commit masters.',
}
PRODUCTION = ['web/src/lib/bgm.ts', 'web/src/MusicControls.svelte', 'web/src/App.svelte', 'web/src/lib/game-ui.ts',
              'web/src/LicenseDialog.svelte', 'web/public/assets/bgm/NOTICE.txt',
              'content/bundled-v2/source/trunk/plugins/org.kohsuke.freetrain.music/soundfont-recordings.json']
WITNESSES = ['web/tests/bgm.test.ts', 'web/tests/browser/music.spec.ts', 'scripts/render-bgm.py']
DOCS = ['doc/web-audio-policy.md']
# Hashed inputs: what the bindings below are derived from. Broad UI files (App.svelte, game-ui.ts) are
# cited above but not hashed, so unrelated UI work does not stale this record.
INPUTS = [ACTIONS, STATION, CATALOG, 'web/src/lib/bgm.ts', 'web/src/MusicControls.svelte', 'scripts/render-bgm.py',
          'scripts/bgm/render.cpp', 'web/public/assets/bgm/NOTICE.txt',
          'content/bundled-v2/source/trunk/plugins/org.kohsuke.freetrain.music/soundfont-recordings.json',
          'content/bundled-v2/source/trunk/plugins/org.kohsuke.freetrain.music/NOTICE.txt',
          'doc/notices/SoundFonts/NOTICE.txt', 'doc/notices/SoundFonts/MuseScore_General_License.md',
          'doc/notices/libOPNMIDI/NOTICE.txt']
STEPS = [
    {'id': 'BGM-01', 'status': 'delivered', 'evidence': 'Prototype renders through Neko Project II Kai, ymfm and Nuked '
     'OPNA-LLE; owner listening chose Nuked OPNA-LLE with ymfm as the fallback.'},
    {'id': 'BGM-02', 'status': 'delivered', 'evidence': 'scripts/render-bgm.py --check verifies the MIDI sources, '
     'canonical plugin recordings, browser links, pins and recording provenance.'},
    {'id': 'BGM-03', 'status': 'delivered', 'evidence': 'The client binds the catalog bgm contributions to recordings of '
     'the exact prepared MIDI bytes. Music & sound shows localized titles and composer names. NOTICE.txt carries the '
     'composer and rendering credits, and License includes OPNA and SoundFont bank notices.'},
    {'id': 'BGM-04', 'status': 'delivered', 'evidence': 'Game → Settings → Music & sound (owner direction 15 December 2026): '
     'None, Ambient and Choose track over the three tracks, volume, local persistence, gesture gating, gapless loop, '
     'hidden/not-live pause, failure and retry, EN/JA.'},
    {'id': 'BGM-05', 'status': 'delivered', 'evidence': 'Unit and focused Chromium witnesses pass; owner listening '
     'acceptance on Chrome, Firefox and Safari.'},
    {'id': 'BGM-06', 'status': 'delivered', 'evidence': 'Manual settings and sharing sections (EN/JA), audio policy with '
     're-render steps, README.web.md.'},
]
ADAPTATIONS = [
    {'id': 'BGM-A01', 'topic': 'Recordings instead of MIDI playback',
     'source': 'DirectShow plays the MIDI file through the system synthesizer.',
     'port': 'Offline renders: FluidR3 GM for 開拓, OPNA for 新興住宅地, and MuseScore General for 都市, served as Ogg Opus.'},
    {'id': 'BGM-A02', 'topic': 'Loop period',
     'source': 'At EC_COMPLETE the player rewinds the whole file, i.e. at the last End-of-Track.',
     'port': 'One period per recording, looped gaplessly with loopStart/loopEnd inside 100 ms margins; 開拓 is squared '
             'to its 12 bars (End-of-Track 16 ticks early); release tails are wrapped onto the loop start.'},
    {'id': 'BGM-A03', 'topic': 'Where the choice is kept',
     'source': 'World.save writes currentBGM into each world save; a new world starts silent.',
     'port': 'Kept per player and browser (freetrain-online.music.v1), default silence, so one player in a shared '
             'world never changes another player\'s music.'},
    {'id': 'BGM-A04', 'topic': 'Volume', 'source': 'No BGM volume control.',
     'port': 'A local volume slider (default 70 %) balances music against the effects.'},
    {'id': 'BGM-A05', 'topic': 'Browser audio rules', 'source': 'Playback starts when chosen.',
     'port': 'A remembered track starts at the first click or key press; music pauses while the tab is hidden or '
             'the game view is not live and resumes where it stopped.'},
    {'id': 'BGM-A06', 'topic': 'Ambient and one panel (owner direction 15 December 2026)',
     'source': '設定 → 音楽 lists なし and one checked item per track; 設定 → 効果音 is a separate submenu.',
     'port': 'One Music & sound panel holds both. Music is None, Ambient or Choose track (a drop-down with the '
             'composer below). Ambient, a port addition after SimCity 2000, loops a random piece for 2, 3 or 4 '
             'minutes, finishes the current loop period and fades out over its last two seconds. The next piece '
             'differs from the last and starts 150–210 s after the previous start, or at least 30 s after it ends, '
             'whichever is later; silence counts only while the music could be heard.'},
]
ACCEPTANCE = {
    'date': '2026-12-15', 'by': 'project owner', 'browsers': ['Chrome', 'Firefox', 'Safari'],
    'result': 'Sound effects and BGM play simultaneously; the BGM loops without interruption.',
}


def read(path):
    return json.loads((ROOT / path).read_text(encoding='utf-8'))


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


def build():
    with contextlib.redirect_stdout(io.StringIO()):
        render_bgm.check()
    pins = render_bgm.pins()
    actions = read(ACTIONS)
    reviewed = {c['contributionId']: c for c in actions['contributions'] if c['contributionType'] == 'bgm' and c['scope'] == 'in-scope'}
    tracks = {t[0]: t for t in render_bgm.TRACKS}
    if set(reviewed) != set(tracks):
        raise SystemExit('bgm-delivery: in-scope bgm contributions differ from the rendered tracks')
    station = {c['coverageId']: c['delivery'] for c in read(STATION)['contributions']}
    catalog = {c['id']: c for c in read(CATALOG)['contributions'] if c['type'] == 'bgm'}
    selected = {row['source']: row for row in json.loads(render_bgm.STOCK_SOUNDFONTS.read_text())['tracks']}
    contributions = []
    for cid, midi, size, digest, uspq, division, ticks, note in render_bgm.TRACKS:
        c, pin = reviewed[cid], pins[cid]
        if station.get(c['coverageId']) != 'deferred-P2-audio':
            raise SystemExit(f'bgm-delivery: {STATION} no longer classifies {cid} as deferred-P2-audio')
        declaration = {n['tag']: n['text'] for n in catalog[cid]['declaration']['children']}
        if declaration.get('href') != midi:
            raise SystemExit(f'bgm-delivery: catalog href for {cid} is not {midi}')
        name = render_bgm.opus_name(midi)
        contributions.append({
            'id': cid, 'coverageId': c['coverageId'], 'type': 'bgm', 'name': declaration['name'],
            'author': declaration['author'], 'delivery': 'runtime-bound',
            'supersedes': {'record': STATION, 'delivery': 'deferred-P2-audio'},
            'source': {'path': render_bgm.SOURCE + midi, 'bytes': size, 'sha256': digest},
            'recording': {'path': 'web/public/assets/bgm/' + name,
                          'canonicalPath': str((render_bgm.STOCK_PLUGIN / name).relative_to(ROOT)),
                          'bank': selected[midi]['bank'],
                          'url': pin['url'], 'bytes': int(pin['bytes']),
                          'sha256': pin['sha'], 'sampleRate': render_bgm.RATE, 'periodFrames': int(pin['period']),
                          'marginFrames': int(pin['margin']), 'loopTicks': ticks},
            'loop': note,
        })
    rendering = {'selectedBanks': {'map.mid': 'FluidR3 GM', 'S_JUTAKU.mid': 'necopn_gm OPNA',
                                   'TOSHI.mid': 'MuseScore General'}, 'sampleRate': render_bgm.RATE,
                 'loudnessLufs': render_bgm.TARGET_LUFS, 'opusBitrate': render_bgm.OPUS_BITRATE,
                 'marginFrames': render_bgm.MARGIN, 'vendored': False}
    for path in PRODUCTION + WITNESSES + DOCS:
        if not (ROOT / path).is_file():
            raise SystemExit('bgm-delivery: missing ' + path)
    return {
        'schemaVersion': 1, 'slice': 'BGM', 'status': 'delivered', 'deliveredOn': '2026-12-15',
        'decision': DECISION, 'authority': read('doc/parity/registered-contributions.json')['authority'],
        'currentSelection': {'selectedOn': '2026-12-18', 'map.mid': 'FluidR3 GM',
                             'S_JUTAKU.mid': 'OPNA retained', 'TOSHI.mid': 'MuseScore General'},
        'inputs': [{'path': p, 'sha256': sha(p)} for p in INPUTS],
        'rendering': rendering, 'contributions': contributions, 'steps': STEPS, 'adaptations': ADAPTATIONS,
        'acceptance': ACCEPTANCE, 'production': PRODUCTION, 'witnesses': WITNESSES, 'docs': DOCS,
        'excluded': 'User-file music (ファイルから選択) and the A4 memorial BGM stay excluded (P9-D015, OWNER-EXCLUSIONS-P0).',
    }


def render(record):
    return json.dumps(record, ensure_ascii=False, indent=1) + '\n'


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--write', action='store_true')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args(argv)
    current = render(build())
    if args.write:
        RECORD.write_text(current, encoding='utf-8')
        print('wrote', RECORD.relative_to(ROOT))
    elif not RECORD.exists() or RECORD.read_text(encoding='utf-8') != current:
        raise SystemExit(f'{RECORD.relative_to(ROOT)} is stale; run --write')
    else:
        print(f'{RECORD.relative_to(ROOT)} is current: 3 bgm contributions delivered')


if __name__ == '__main__':
    main(sys.argv[1:])
