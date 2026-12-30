#!/usr/bin/env python3
"""BGM: verify the bundled recordings and render optional OPNA recordings.

The bundled set uses FluidR3 GM for map.mid, OPNA for S_JUTAKU.mid, and MuseScore
General for TOSHI.mid. The MIDI files stay the source. The chosen recordings are
declared in the plugin manifest and stored in the plugin directory. The OPNA
renderer remains available for AdditionalPluginSet recordings.

  python3 tools/assets/render-bgm.py --check
      Standard library only. Checks the plugin manifest, selected recordings and MIDI provenance.

  python3 tools/assets/render-bgm.py --render --libopnmidi PATH --additional-plugin-set DIR --output-dir DIR
      Render the AdditionalPluginSet OPNA tracks. Needs:
      - a libOPNMIDI checkout at PATH, at commit LIBOPNMIDI_COMMIT (other commits are refused
        unless --any-commit), built with cmake (done here into DIR/build);
      - cmake and a C++14 compiler; ffmpeg with libopus.
      --core ymfm is the fast fallback. Encoder output can differ between ffmpeg/libopus versions.

OPNA rendering pipeline (provenance is written to opna-recordings.json):
  1. tools/assets/bgm/render.cpp: render the MIDI once with the sequencer loop off, three emulated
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
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]
SOURCE = 'plugins/org.kohsuke.freetrain.music/'
STOCK_PLUGIN = ROOT / SOURCE
STOCK_SOUNDFONTS = STOCK_PLUGIN / 'recordings.json'
RENDERER = Path(__file__).with_name('bgm') / 'render.cpp'

LIBOPNMIDI_COMMIT = 'a3bfab259e8a1af61279015f25792e9b5ae911cc'
LIBOPNMIDI_VERSION = '1.6.3'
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


def opna_provenance(commit, core):
    renderer = {'renderer': 'libOPNMIDI'}
    if commit == LIBOPNMIDI_COMMIT:
        renderer['rendererVersion'] = LIBOPNMIDI_VERSION
    return {**renderer, 'bank': BANK, 'bankSha256': BANK_SHA256,
            'rendererSettings': {'core': CORES[core][1], 'chips': CHIPS, 'libopnmidiCommit': commit}}


def check():
    selected = json.loads(STOCK_SOUNDFONTS.read_text(encoding='utf-8'))
    soundfont_renderer = {
        'renderer': 'FluidSynth', 'rendererVersion': '2.6.4',
        'rendererSettings': {'reverb': True, 'chorus': True, 'renderGain': 0.2},
    }
    expected_banks = {
        'map.mid': ('FluidR3_GM.sf2', '2ae766ab5c5deb6f7fffacd6316ec9f3699998cce821df3163e7b10a78a64066'),
        'TOSHI.mid': ('MuseScore_General.sf3', '5b85b6c2c61d10b2b91cddd41efcce7b25cd31c8271d511c73afafbef20b6fa3'),
    }
    if (selected.get('sampleRate') != RATE or selected.get('tailSeconds') != TAIL_S or
            selected.get('opusBitrate') != OPUS_BITRATE or selected.get('targetLufs') != TARGET_LUFS):
        raise SystemExit('Bundled audio metadata differs from the selected render settings')
    expected_renderers = {
        midi: {**soundfont_renderer, 'bank': bank, 'bankSha256': digest}
        for midi, (bank, digest) in expected_banks.items()
    }
    expected_renderers['S_JUTAKU.mid'] = opna_provenance(LIBOPNMIDI_COMMIT, 'lle')
    manifest = ElementTree.parse(STOCK_PLUGIN / 'plugin.xml')
    contributions = manifest.findall("./contribution[@type='bgm']")
    hrefs = {contribution.attrib['id']: contribution.find('href') for contribution in contributions}
    tracks = {row['id']: row for row in selected['tracks']}
    if (len(contributions) != len(TRACKS) or len(selected['tracks']) != len(TRACKS) or
            set(hrefs) != {track[0] for track in TRACKS} or set(tracks) != set(hrefs)):
        raise SystemExit('The manifest and recording provenance must cover all three bundled tracks')
    for cid, midi, size, digest, uspq, division, ticks, _ in TRACKS:
        href = hrefs[cid]
        row = tracks[cid]
        if any(row.get(field) != value for field, value in expected_renderers[midi].items()):
            raise SystemExit('Bundled renderer provenance differs for ' + midi)
        if href is None or href.text != row['recording'] or href.get('metadata') != STOCK_SOUNDFONTS.name:
            raise SystemExit('Plugin manifest differs from selected recording: ' + midi)
        source = (STOCK_PLUGIN / midi).read_bytes()
        if (row['source'] != midi or row['sourceBytes'] != size or row['sourceSha256'] != digest or
                len(source) != size or hashlib.sha256(source).hexdigest() != digest):
            raise SystemExit('Source MIDI drift: ' + midi)
        data = (STOCK_PLUGIN / row['recording']).read_bytes()
        if (row['periodFrames'] != period_frames(uspq, division, ticks) or row['marginFrames'] != MARGIN or
                row['bytes'] != len(data) or row['sha256'] != hashlib.sha256(data).hexdigest() or
                data[:4] != b'OggS' or b'OpusHead' not in data[:64]):
            raise SystemExit('Bundled recording drift: ' + row['recording'])
        print(f"{row['recording']}: {len(data)} bytes sha256 {row['sha256']} period {row['periodFrames']} frames, source {midi}")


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


def render_track(renderer, bank, core, work, track, source, output, loop_frames):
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
    source = args.additional_plugin_set.resolve() / ADDITIONAL_PLUGIN
    output = args.output_dir.resolve()
    tracks = ADDITIONAL_TRACKS
    if output.is_relative_to(ROOT):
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
    provenance = dict(sampleRate=RATE, tailSeconds=TAIL_S, opusBitrate=OPUS_BITRATE,
                      targetLufs=TARGET_LUFS, ffmpeg=versions.split(' Copyright')[0], tracks=[])
    track_renderer = opna_provenance(commit, args.core)
    for result in results:
        identity, midi, size, digest, _, division, ticks, title = result['track']
        provenance['tracks'].append(dict(id=identity, name=title, author='haru', source=midi, sourceBytes=size,
            sourceSha256=digest, **track_renderer, endOfTrackTicks=ticks, ticksPerQuarter=division, recording=opus_name(midi),
            periodFrames=result['period'], marginFrames=MARGIN, sha256=result['sha'], bytes=result['bytes'],
            renderLog=result['log'], gainDb=round(result['gain'], 2), truePeakDb=result['peak']))
    (output / 'opna-recordings.json').write_text(json.dumps(provenance, ensure_ascii=False, indent=2) + '\n',
                                                encoding='utf-8')
    for r in results:
        print(f"{opus_name(r['track'][1])}: {r['log']}\n  {r['bytes']} bytes sha256 {r['sha']}")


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
