#!/usr/bin/env python3
"""BGM: verify the bundled recordings and render optional OPNA recordings.

The bundled set now uses FluidR3 GM for map.mid, OPNA for S_JUTAKU.mid, and MuseScore
General for TOSHI.mid. The MIDI files stay the source. The chosen SoundFont recordings
are canonical in the plugin directory and linked from web/public/assets/bgm/. The
OPNA renderer remains available for AdditionalPluginSet recordings.

  python3 scripts/render-bgm.py --check
      Standard library only. Checks MIDI files, selected plugin recordings, served files,
      provenance, browser links, and web/src/lib/bgm.ts pins.

  python3 scripts/render-bgm.py --render --libopnmidi PATH --additional-plugin-set DIR --output-dir DIR
      Render the AdditionalPluginSet OPNA tracks. Needs:
      - a libOPNMIDI checkout at PATH, at commit LIBOPNMIDI_COMMIT (other commits are refused
        unless --any-commit), built with cmake (done here into DIR/build);
      - cmake and a C++14 compiler; ffmpeg with libopus.
      --core ymfm is the fast fallback. Encoder output can differ between ffmpeg/libopus versions.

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
import json
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = 'content/bundled-v2/source/trunk/plugins/org.kohsuke.freetrain.music/'
OUT = ROOT / 'web/public/assets/bgm'
STOCK_PLUGIN = ROOT / SOURCE
STOCK_SOUNDFONTS = STOCK_PLUGIN / 'soundfont-recordings.json'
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
ADDITIONAL_PLUGIN = 'plugins/jp.ne.seikyou.Go-Ro.BGM'
# Periods integrate each MIDI tempo map to the latest End-of-Track, then
# round once at 48 kHz. The renderer's last channel event can be earlier.
ADDITIONAL_TRACKS = (
    (('{445_FT-bgm-C000-0000-4C8B212Dharu}', '445_FT.mid', 47785,
      '3de29f6624b45b1ba1ccf46eecb51bf57267f48a2d66820378a96a7aac5e0ed5', 0, 480, 159750,
      'VALLEY TRAIN'), 9518745),
    (('{473_FT-bgm-C000-0000-4C8B212Dharu}', '473_FT.mid', 53613,
      '09e524a9630c3ba8a9c567834ca58196ee251d3627df0c2ec50819b947ecd60d', 0, 480, 140620,
      '摩天楼'), 10166754),
)
PIN = re.compile(r"(?m)^  \{ id: '(?P<id>[^']+)', url: '(?P<url>[^']+)', bytes: (?P<bytes>\d+), sha256: '(?P<sha>[0-9a-f]{64})',"
                 r" periodFrames: (?P<period>\d+), marginFrames: (?P<margin>\d+), sourceSha256: '(?P<src>[0-9a-f]{64})' \},$")


def opus_name(midi):
    return midi.rsplit('.', 1)[0] + '.opus'


def period_frames(uspq, division, ticks):
    # Same arithmetic as render.cpp: llround(ticks * uspq / 1e6 / division * RATE).
    return int(ticks * (uspq / 1e6) / division * RATE + 0.5)


def midi_loop_timing(raw):
    """Integrate a format 0/1 MIDI tempo map through the latest End-of-Track."""
    header, size, format_number, tracks, division = struct.unpack_from('>4sIHHH', raw)
    if header != b'MThd' or size != 6 or format_number not in (0, 1) or not 0 < division < 32768:
        raise ValueError('Expected format 0/1 MIDI with ticks per quarter')
    offset, end_tick = 8 + size, 0
    tempos = {}
    for _ in range(tracks):
        chunk, length = struct.unpack_from('>4sI', raw, offset)
        if chunk != b'MTrk' or offset + 8 + length > len(raw):
            raise ValueError('Invalid MIDI track')
        data = iter(raw[offset + 8:offset + 8 + length])
        offset += 8 + length

        def quantity():
            value = 0
            for _ in range(4):
                byte = next(data)
                value = (value << 7) | (byte & 127)
                if byte < 128:
                    return value
            raise ValueError('Invalid MIDI variable length quantity')

        tick, running = 0, None
        while True:
            tick += quantity()
            event = next(data)
            if event == 255:
                kind = next(data)
                payload = bytes(next(data) for _ in range(quantity()))
                if kind == 47:
                    if payload or next(data, None) is not None:
                        raise ValueError('Invalid MIDI End-of-Track')
                    end_tick = max(end_tick, tick)
                    break
                if kind == 81:
                    tempo = int.from_bytes(payload, 'big')
                    if len(payload) != 3 or not tempo:
                        raise ValueError('Invalid MIDI tempo')
                    # The last event at a tick controls the following interval.
                    tempos[tick] = tempo
            elif event in (240, 247):
                for _ in range(quantity()):
                    next(data)
            else:
                if 128 <= event < 240:
                    running = event
                    next(data)
                if running is None or event >= 240:
                    raise ValueError('Invalid MIDI channel event')
                if running >> 4 not in (12, 13):
                    next(data)
    numerator, previous, tempo = 0, 0, 500000
    for tick, new_tempo in sorted(tempos.items()):
        numerator += (tick - previous) * tempo
        previous, tempo = tick, new_tempo
    numerator += (end_tick - previous) * tempo
    denominator = division * 1000000
    return division, end_tick, (numerator * RATE + denominator // 2) // denominator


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
        served = OUT / name
        if not served.is_symlink() or served.resolve() != (STOCK_PLUGIN / name).resolve():
            raise SystemExit('BGM browser path must link to the canonical recording: ' + name)
        opus = served.read_bytes()
        if len(opus) != int(pin['bytes']) or hashlib.sha256(opus).hexdigest() != pin['sha']:
            raise SystemExit('BGM drift: ' + str((OUT / name).relative_to(ROOT)))
        if opus[:4] != b'OggS' or b'OpusHead' not in opus[:64]:
            raise SystemExit('Not Ogg Opus: ' + name)
        print(f"{name}: {len(opus)} bytes sha256 {pin['sha']} period {pin['period']} frames, source {midi}")
    selected = json.loads(STOCK_SOUNDFONTS.read_text(encoding='utf-8'))
    expected_banks = {
        'map.mid': ('FluidR3_GM.sf2', '2ae766ab5c5deb6f7fffacd6316ec9f3699998cce821df3163e7b10a78a64066'),
        'TOSHI.mid': ('MuseScore_General.sf3', '5b85b6c2c61d10b2b91cddd41efcce7b25cd31c8271d511c73afafbef20b6fa3'),
    }
    if (selected.get('soundfontSettings') != {'renderer': 'FluidSynth 2.6.4', 'reverb': True,
                                               'chorus': True, 'renderGain': 0.2} or
            selected.get('sampleRate') != RATE or
            selected.get('opusBitrate') != OPUS_BITRATE or
            {row['source']: (row['bank'], row['bankSha256']) for row in selected['tracks']
             if row['source'] in expected_banks} != expected_banks):
        raise SystemExit('Bundled SoundFont provenance differs from the selected banks')
    if {row['source'] for row in selected['tracks']} != {track[1] for track in TRACKS}:
        raise SystemExit('Bundled recording provenance must cover all three tracks')
    for row in selected['tracks']:
        pin = pinned[row['id']]
        recording = STOCK_PLUGIN / row['recording']
        data = recording.read_bytes()
        if (row['recording'] != opus_name(row['source']) or
                row['sourceBytes'] != (STOCK_PLUGIN / row['source']).stat().st_size or
                row['sourceSha256'] != pin['src'] or row['periodFrames'] != int(pin['period']) or
                row['marginFrames'] != int(pin['margin']) or
                row['bytes'] != len(data) or row['sha256'] != hashlib.sha256(data).hexdigest() or
                data != (OUT / row['recording']).read_bytes()):
            raise SystemExit('Bundled recording drift: ' + row['recording'])
        if row['source'] == 'S_JUTAKU.mid' and (
                row['renderer'] != 'libOPNMIDI' or row['libopnmidiCommit'] != LIBOPNMIDI_COMMIT or
                row['core'] != CORES['lle'][1] or row['chips'] != CHIPS or
                row['bank'] != BANK or row['bankSha256'] != BANK_SHA256):
            raise SystemExit('Bundled OPNA provenance differs from the selected renderer and bank')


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


def render_track(renderer, bank, core, work, track, source=ROOT / SOURCE, output=OUT, loop_frames=None):
    cid, midi, size, digest, uspq, division, ticks, _ = track
    wav = work / (midi + '.wav')
    env = {'USPQ': str(uspq), 'DIV': str(division), 'PATH': '/usr/bin:/bin'}
    if loop_frames is not None:
        env['PERIOD_FRAMES'] = str(loop_frames)
    log = run(renderer, bank, CORES[core][0], CHIPS, RATE, 0 if loop_frames is not None else ticks,
              TAIL_S, source / midi, wav, env=env).stdout
    lufs, _ = loudness(wav)
    gain = TARGET_LUFS - lufs
    period = loop_frames if loop_frames is not None else period_frames(uspq, division, ticks)
    flac = work / (midi + '.flac')
    run('ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', wav, '-af', f'volume={gain:.2f}dB',
        '-c:a', 'flac', '-sample_fmt', 's32', '-bits_per_raw_sample', '24', flac)
    _, peak = loudness(flac)
    graph = (f'[0]asplit=3[x][y][z];[x]atrim=start_sample={period - MARGIN},asetpts=N/SR/TB[a];'
             f'[y]asetpts=N/SR/TB[b];[z]atrim=end_sample={MARGIN},asetpts=N/SR/TB[c];[a][b][c]concat=n=3:v=0:a=1[o]')
    opus = output / opus_name(midi)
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
    if not args.additional_plugin_set:
        raise SystemExit('Bundled SoundFont selections are committed in the music plugin; '
                         '--render is for --additional-plugin-set only')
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
    additional = args.additional_plugin_set
    source = additional.resolve() / ADDITIONAL_PLUGIN if additional else ROOT / SOURCE
    output = args.output_dir.resolve() if additional else OUT
    tracks = ADDITIONAL_TRACKS if additional else [(track, None) for track in TRACKS]
    if additional and output.is_relative_to(ROOT):
        raise SystemExit('AdditionalPluginSet audio output must be outside the FreeTrain repository')
    for (_, midi, size, digest, _, division, ticks, _), loop_frames in tracks:
        raw = (source / midi).read_bytes()
        if len(raw) != size or hashlib.sha256(raw).hexdigest() != digest:
            raise SystemExit('MIDI differs from pinned input: ' + str(source / midi))
        if loop_frames is not None and midi_loop_timing(raw) != (division, ticks, loop_frames):
            raise SystemExit('MIDI tempo map differs from pinned loop timing: ' + str(source / midi))
    print('building libOPNMIDI and the renderer in', work, flush=True)
    renderer = build(libopnmidi, work)
    output.mkdir(parents=True, exist_ok=True)
    print(f'rendering {len(tracks)} tracks with {CORES[args.core][1]}', flush=True)
    with concurrent.futures.ThreadPoolExecutor(len(tracks)) as pool:
        results = list(pool.map(lambda item: render_track(renderer, bank, args.core, work, item[0],
                                                        source, output, item[1]), tracks))
    versions = run('ffmpeg', '-version').stdout.splitlines()[0]
    if additional:
        provenance = dict(libopnmidiCommit=commit, core=CORES[args.core][1], bank=BANK, bankSha256=BANK_SHA256,
                          chips=CHIPS, sampleRate=RATE, tailSeconds=TAIL_S, opusBitrate=OPUS_BITRATE,
                          targetLufs=TARGET_LUFS, ffmpeg=versions.split(' Copyright')[0], tracks=[])
        for result in results:
            identity, midi, size, digest, _, division, ticks, title = result['track']
            provenance['tracks'].append(dict(id=identity, name=title, author='haru', source=midi, sourceBytes=size,
                sourceSha256=digest, endOfTrackTicks=ticks, ticksPerQuarter=division, recording=opus_name(midi),
                periodFrames=result['period'], marginFrames=MARGIN, sha256=result['sha'], bytes=result['bytes'],
                renderLog=result['log'], gainDb=round(result['gain'], 2), truePeakDb=result['peak']))
        (output / 'opna-recordings.json').write_text(json.dumps(provenance, ensure_ascii=False, indent=2) + '\n',
                                                    encoding='utf-8')
    else:
        write_pins(results)
        write_notice(results, args.core, versions.split(' Copyright')[0])
    for r in results:
        print(f"{opus_name(r['track'][1])}: {r['log']}\n  {r['bytes']} bytes sha256 {r['sha']}")
    if not additional:
        check()


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__.split('\n\n')[0])
    parser.add_argument('--check', action='store_true')
    parser.add_argument('--render', action='store_true')
    parser.add_argument('--libopnmidi')
    parser.add_argument('--core', choices=sorted(CORES), default='lle')
    parser.add_argument('--work')
    parser.add_argument('--any-commit', action='store_true')
    parser.add_argument('--additional-plugin-set', type=Path)
    parser.add_argument('--output-dir', type=Path, help='External destination for AdditionalPluginSet recordings')
    args = parser.parse_args(argv)
    if bool(args.additional_plugin_set) != bool(args.output_dir) or args.additional_plugin_set and not args.render:
        parser.error('--additional-plugin-set and --output-dir must be used together with --render')
    if args.render:
        if not args.libopnmidi:
            parser.error('--render needs --libopnmidi PATH')
        render(args)
    else:
        check()


if __name__ == '__main__':
    main(sys.argv[1:])
