#!/usr/bin/env python3
"""BGM: the three ExAV org.kohsuke.freetrain.music compositions as PC-98 OPNA recordings.

The browser plays pre-rendered Ogg Opus loops of the bundled General MIDI files, emulating the
NEC PC-98's YM2608 (OPNA) FM chip (owner decision 15 December 2026; doc/web-audio-policy.md).
The MIDI files stay the source; the Opus files under web/public/assets/bgm/ are committed and
pinned in web/src/lib/bgm.ts. libOPNMIDI is not vendored: re-rendering needs a checkout of it.

  python3 scripts/render-bgm.py --check
      Standard library only. Fails when a source MIDI file, a served Opus file or a pin in
      web/src/lib/bgm.ts drifts from the others. Run by CI-style checks; renders nothing.

  python3 scripts/render-bgm.py --render --libopnmidi PATH [--core lle|ymfm] [--work DIR]
      Re-render every track and rewrite the Opus files and the pins in bgm.ts. Needs:
      - a libOPNMIDI checkout at PATH, at commit LIBOPNMIDI_COMMIT (other commits are refused
        unless --any-commit), built with cmake (done here into DIR/build);
      - cmake and a C++14 compiler; ffmpeg with libopus.
      The default core, Nuked OPNA-LLE, renders about 10x slower than real time (roughly
      20 minutes for all three tracks, run in parallel). --core ymfm is the owner-approved
      fast fallback. Encoder output can differ between ffmpeg/libopus versions, so a re-render
      may change the Opus hashes; the pins and NOTICE.txt are rewritten to match.

Pipeline per track (each step is recorded in NOTICE.txt):
  1. scripts/bgm/render.cpp: render the MIDI once with the sequencer loop off, three emulated
     YM2608 chips, bank necopn_gm.wopn, 48 kHz float, plus a 6 s release tail; wrap everything
     past the loop period back onto the start, giving exactly one seamless loop period.
  2. Linear gain to -23 LUFS integrated (ffmpeg ebur128), no compression or limiting.
  3. Prepend the loop's last MARGIN frames and append its first MARGIN frames, then encode Ogg
     Opus 96 kbit/s VBR. The player loops [MARGIN, MARGIN + period) so codec edge effects are
     never heard.
"""
import argparse
import concurrent.futures
import hashlib
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = 'content/bundled-v2/source/trunk/plugins/org.kohsuke.freetrain.music/'
OUT = ROOT / 'web/public/assets/bgm'
MODULE = ROOT / 'web/src/lib/bgm.ts'
RENDERER = ROOT / 'scripts/bgm/render.cpp'

LIBOPNMIDI_COMMIT = 'a3bfab259e8a1af61279015f25792e9b5ae911cc'
BANK = 'fm_banks/necopn_gm.wopn'
BANK_SHA256 = '24506154ba52c833a31a4a64c5c115a5d2cf0692d65e369b5c39b594dedcdd59'
CORES = {'lle': (10, 'Nuked OPNA-LLE (YM2608)'), 'ymfm': (6, 'ymfm OPNA (YM2608)')}
CHIPS = 3
RATE = 48000
TAIL_S = 6
MARGIN = 4800  # frames, 100 ms
TARGET_LUFS = -23
OPUS_BITRATE = '96k'

# (contribution id, source MIDI, MIDI bytes, MIDI sha256, microseconds per quarter, division,
#  loop period in ticks, note). One tempo per file. ExAV's DirectShow player rewinds the whole
#  file at EC_COMPLETE, i.e. at the last End-of-Track.
TRACKS = (
    ('{4DFF42D2-FD4A-4d45-A18A-F2882D936C73}', 'map.mid', 3100,
     'ec8835dc1ca6d561f3089bff3399ebd448db48a96d190ffe066e6faf76217fd3', 500000, 480, 23040,
     'End-of-Track at tick 23024 is 16 ticks before the 12th bar line; squared to 12 bars (adaptation)'),
    ('{32A3B9EB-8E86-4F4A-A314-891115B97A9F}', 'S_JUTAKU.mid', 20084,
     '4b242a0cbebcd84090e60045559b9b12c00b9b5545bb41cd54a01816713e8b09', 555556, 48, 10080,
     'loop at the last End-of-Track (tick 10080)'),
    ('{4435A2E7-8B1D-4342-BA93-F2750EF48C41}', 'TOSHI.mid', 22400,
     '918260dcf41baf840b159730207a7f89b03371e71cbc3a230f8e875f437f2002', 416667, 48, 13560,
     'loop at the last End-of-Track (tick 13560), keeping the silence after the final hit'),
)
PIN = re.compile(r"(?m)^  \{ id: '(?P<id>[^']+)', url: '(?P<url>[^']+)', bytes: (?P<bytes>\d+), sha256: '(?P<sha>[0-9a-f]{64})',"
                 r" periodFrames: (?P<period>\d+), marginFrames: (?P<margin>\d+), sourceSha256: '(?P<src>[0-9a-f]{64})' \},$")


def opus_name(midi):
    return midi.rsplit('.', 1)[0] + '.opus'


def period_frames(uspq, division, ticks):
    # Same arithmetic as render.cpp: llround(ticks * uspq / 1e6 / division * RATE).
    return int(ticks * (uspq / 1e6) / division * RATE + 0.5)


def pins():
    found = {m['id']: m for m in PIN.finditer(MODULE.read_text(encoding='utf-8'))}
    if set(found) != {t[0] for t in TRACKS}:
        raise SystemExit('bgm.ts does not pin exactly the three bundled tracks')
    return found


def check():
    pinned = pins()
    for cid, midi, size, digest, uspq, division, ticks, _ in TRACKS:
        data = (ROOT / SOURCE / midi).read_bytes()
        if len(data) != size or hashlib.sha256(data).hexdigest() != digest:
            raise SystemExit('Source MIDI changed: ' + SOURCE + midi)
        pin = pinned[cid]
        name = opus_name(midi)
        if pin['url'] != '/assets/bgm/' + name or pin['src'] != digest:
            raise SystemExit(f'bgm.ts pins the wrong file or source for {midi}')
        if int(pin['period']) != period_frames(uspq, division, ticks) or int(pin['margin']) != MARGIN:
            raise SystemExit(f'bgm.ts loop frames drift for {midi}')
        opus = (OUT / name).read_bytes()
        if len(opus) != int(pin['bytes']) or hashlib.sha256(opus).hexdigest() != pin['sha']:
            raise SystemExit('BGM drift: ' + str((OUT / name).relative_to(ROOT)))
        if opus[:4] != b'OggS' or b'OpusHead' not in opus[:64]:
            raise SystemExit('Not Ogg Opus: ' + name)
        print(f"{name}: {len(opus)} bytes sha256 {pin['sha']} period {pin['period']} frames, source {midi}")


def run(*args, **kw):
    return subprocess.run([str(a) for a in args], check=True, capture_output=True, text=True, **kw)


def loudness(path):
    out = subprocess.run(['ffmpeg', '-hide_banner', '-nostats', '-i', str(path), '-af', 'ebur128=peak=true', '-f', 'null', '-'],
                         check=True, capture_output=True, text=True).stderr
    integrated = re.findall(r'^\s+I:\s+(-?[\d.]+) LUFS', out, re.M)
    peak = re.findall(r'^\s+Peak:\s+(-?[\d.]+) dBFS', out, re.M)
    return float(integrated[-1]), float(peak[-1])


def build(libopnmidi, work):
    build_dir = work / 'build'
    run('cmake', '-S', libopnmidi, '-B', build_dir, '-DCMAKE_BUILD_TYPE=Release', '-DlibOPNMIDI_SHARED=OFF',
        '-DlibOPNMIDI_STATIC=ON', '-DUSE_NUKED_OPNA_LLE_EMULATOR=ON', '-DWITH_MIDIPLAY=OFF')
    run('cmake', '--build', build_dir, '--target', 'OPNMIDI_static', '-j', '8')
    library = next(build_dir.rglob('libOPNMIDI.a'))
    renderer = work / 'render'
    run('c++', '-std=c++14', '-O2', '-I', libopnmidi / 'include', RENDERER, library, '-o', renderer)
    return renderer


def render_track(renderer, bank, core, work, track):
    cid, midi, size, digest, uspq, division, ticks, _ = track
    wav = work / (midi + '.wav')
    env = {'USPQ': str(uspq), 'DIV': str(division), 'PATH': '/usr/bin:/bin'}
    log = run(renderer, bank, CORES[core][0], CHIPS, RATE, ticks, TAIL_S, ROOT / SOURCE / midi, wav, env=env).stdout
    lufs, _ = loudness(wav)
    gain = TARGET_LUFS - lufs
    period = period_frames(uspq, division, ticks)
    flac = work / (midi + '.flac')
    run('ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', wav, '-af', f'volume={gain:.2f}dB',
        '-c:a', 'flac', '-sample_fmt', 's32', '-bits_per_raw_sample', '24', flac)
    _, peak = loudness(flac)
    graph = (f'[0]asplit=3[x][y][z];[x]atrim=start_sample={period - MARGIN},asetpts=N/SR/TB[a];'
             f'[y]asetpts=N/SR/TB[b];[z]atrim=end_sample={MARGIN},asetpts=N/SR/TB[c];[a][b][c]concat=n=3:v=0:a=1[o]')
    opus = OUT / opus_name(midi)
    run('ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', flac, '-filter_complex', graph, '-map', '[o]',
        '-c:a', 'libopus', '-b:a', OPUS_BITRATE, '-vbr', 'on', '-application', 'audio', '-map_metadata', '-1',
        '-fflags', '+bitexact', '-flags:a', '+bitexact', opus)
    data = opus.read_bytes()
    return {'track': track, 'log': log.strip(), 'lufs': lufs, 'gain': gain, 'peak': peak, 'period': period,
            'bytes': len(data), 'sha': hashlib.sha256(data).hexdigest()}


def write_pins(results):
    text = MODULE.read_text(encoding='utf-8')
    for r in results:
        cid, midi, _, digest, *_ = r['track']
        line = (f"  {{ id: '{cid}', url: '/assets/bgm/{opus_name(midi)}', bytes: {r['bytes']}, sha256: '{r['sha']}',"
                f" periodFrames: {r['period']}, marginFrames: {MARGIN}, sourceSha256: '{digest}' }},")
        text, n = re.subn(rf"(?m)^  \{{ id: '{re.escape(cid)}'.*$", lambda _: line, text)
        if n != 1:
            raise SystemExit('Cannot rewrite the bgm.ts pin for ' + midi)
    MODULE.write_text(text, encoding='utf-8')


def write_notice(results, core, versions):
    lines = ['FreeTrain Online background music (BGM)', '',
             'Pre-rendered recordings of the three General MIDI compositions bundled with FreeTrain Ex AV',
             'stable 2.1.1.12/V2 (Git 883cf7d81cf4, trunk/plugins/org.kohsuke.freetrain.music/), played as',
             'seamless loops. Composers as declared in that plugin.xml:', '']
    for r in results:
        cid, midi, size, digest, uspq, division, ticks, note = r['track']
        lines += [f"{opus_name(midi)}: {midi} ({size} bytes, SHA-256 {digest}), contribution {cid}",
                  f"  {r['bytes']} bytes, SHA-256 {r['sha']}",
                  f"  loop period {r['period']} frames at {RATE} Hz ({ticks} ticks); {note}",
                  f"  loop region [{MARGIN}, {MARGIN + r['period']}) frames; source loudness {r['lufs']:.1f} LUFS,"
                  f" gain {r['gain']:+.2f} dB, true peak {r['peak']:.1f} dBTP"]
    lines += ['', 'Composers: 開拓 (map.mid) 後援者Ａさん; 新興住宅地 (S_JUTAKU.mid) and 都市 (TOSHI.mid) 915さん.',
              'FreeTrain copyright 2002 Kohsuke Kawaguchi et al., LGPL 2.1 or later; see ../COPYING.txt and the',
              'original source notices.', '',
              'Rendering: libOPNMIDI (https://github.com/Wohlstand/libOPNMIDI) commit ' + LIBOPNMIDI_COMMIT + ',',
              f'emulator {CORES[core][1]}, {CHIPS} chips, {RATE} Hz, through scripts/bgm/render.cpp. Drums are FM patches',
              'from the bank; the YM2608 rhythm unit and its internal ROM are never used. No libOPNMIDI code or',
              'bank data is included in the recordings or in this repository.',
              f'Instrument bank: {BANK} (SHA-256 {BANK_SHA256}), recreating NEC\'s NECOPN.DRV General MIDI',
              'driver for Windows 95/98 on the PC-98:', '',
              '  MIT License', '  Copyright (c) 2026 Vitaliy Novichkov, 馬頭猫', '',
              '  Permission is hereby granted, free of charge, to any person obtaining a copy of this software',
              '  and associated documentation files (the "Software"), to deal in the Software without',
              '  restriction, including without limitation the rights to use, copy, modify, merge, publish,',
              '  distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the',
              '  Software is furnished to do so, subject to the following conditions: The above copyright',
              '  notice and this permission notice shall be included in all copies or substantial portions of',
              '  the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR',
              '  IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A',
              '  PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE',
              '  LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR',
              '  OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS',
              '  IN THE SOFTWARE.', '',
              f'Mastering: linear gain to {TARGET_LUFS} LUFS integrated, no compression or limiting. Encoding: Ogg Opus',
              f'{OPUS_BITRATE}bit/s VBR with {MARGIN}-frame wrap-around margins ({versions}).',
              'Reproduce: python3 scripts/render-bgm.py --render --libopnmidi PATH   Check: python3 scripts/render-bgm.py --check']
    (OUT / 'NOTICE.txt').write_text('\n'.join(lines) + '\n', encoding='utf-8')


def render(args):
    libopnmidi = Path(args.libopnmidi).resolve()
    commit = run('git', '-C', libopnmidi, 'rev-parse', 'HEAD').stdout.strip()
    if commit != LIBOPNMIDI_COMMIT and not args.any_commit:
        raise SystemExit(f'libOPNMIDI is at {commit}, expected {LIBOPNMIDI_COMMIT} (use --any-commit to override)')
    bank = libopnmidi / BANK
    if hashlib.sha256(bank.read_bytes()).hexdigest() != BANK_SHA256:
        raise SystemExit('Unexpected instrument bank: ' + str(bank))
    for tool in ('cmake', 'c++', 'ffmpeg'):
        if not shutil.which(tool):
            raise SystemExit('Missing tool: ' + tool)
    work = Path(args.work) if args.work else Path(tempfile.mkdtemp(prefix='freetrain-bgm-'))
    work.mkdir(parents=True, exist_ok=True)
    print('building libOPNMIDI and the renderer in', work, flush=True)
    renderer = build(libopnmidi, work)
    OUT.mkdir(parents=True, exist_ok=True)
    print(f'rendering {len(TRACKS)} tracks with {CORES[args.core][1]} (the LLE core takes about 20 minutes)', flush=True)
    with concurrent.futures.ThreadPoolExecutor(len(TRACKS)) as pool:
        results = list(pool.map(lambda t: render_track(renderer, bank, args.core, work, t), TRACKS))
    versions = run('ffmpeg', '-version').stdout.splitlines()[0]
    write_pins(results)
    write_notice(results, args.core, versions.split(' Copyright')[0])
    for r in results:
        print(f"{opus_name(r['track'][1])}: {r['log']}\n  {r['bytes']} bytes sha256 {r['sha']}")
    check()


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--check', action='store_true')
    parser.add_argument('--render', action='store_true')
    parser.add_argument('--libopnmidi')
    parser.add_argument('--core', choices=sorted(CORES), default='lle')
    parser.add_argument('--work')
    parser.add_argument('--any-commit', action='store_true')
    args = parser.parse_args(argv)
    if args.render:
        if not args.libopnmidi:
            parser.error('--render needs --libopnmidi PATH')
        render(args)
    else:
        check()


if __name__ == '__main__':
    main(sys.argv[1:])
