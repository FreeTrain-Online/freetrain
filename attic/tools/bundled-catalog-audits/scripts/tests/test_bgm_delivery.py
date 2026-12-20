"""BGM delivery record (OWNER-BGM-2026-12-15): currency and binding regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import struct
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('reconcile_bgm_delivery', ROOT / 'scripts/reconcile-bgm-delivery.py')
rbd = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(rbd)


class BgmDeliveryTests(unittest.TestCase):
    def test_tempo_map_uses_last_event_at_tick_and_latest_end_of_track(self):
        tempo = bytes.fromhex('00 ff 51 03 07 a1 20 81 70 ff 51 03 09 27 c0'
                              ' 00 ff 51 03 0f 42 40 81 70 ff 2f 00')
        notes = bytes.fromhex('00 90 3c 64 83 60 3c 00 81 70 ff 2f 00')
        midi = struct.pack('>4sIHHH', b'MThd', 6, 1, 2, 480)
        for track in (tempo, notes):
            midi += struct.pack('>4sI', b'MTrk', len(track)) + track
        self.assertEqual((480, 720, 60000), rbd.render_bgm.midi_loop_timing(midi))

    def test_record_is_current(self):
        built = rbd.build()
        self.assertEqual(rbd.render(built), rbd.RECORD.read_text(encoding='utf-8'))
        self.assertEqual([c['name'] for c in built['contributions']], ['開拓', '新興住宅地', '都市'])
        self.assertEqual({c['delivery'] for c in built['contributions']}, {'runtime-bound'})
        self.assertEqual([c['recording']['periodFrames'] for c in built['contributions']], [1152000, 5600004, 5650005])
        self.assertEqual([s['status'] for s in built['steps']], ['delivered'] * 6)
        self.assertEqual(built['acceptance']['browsers'], ['Chrome', 'Firefox', 'Safari'])
        self.assertFalse(built['rendering']['vendored'])

    def test_supersession_requires_the_station_deferral(self):
        original = rbd.read
        def read(path):
            doc = original(path)
            if path == rbd.STATION:
                doc = deepcopy(doc)
                for c in doc['contributions']:
                    if c['type'] == 'bgm':
                        c['delivery'] = 'runtime-bound'
            return doc
        with mock.patch.object(rbd, 'read', read), self.assertRaises(SystemExit) as caught:
            rbd.build()
        self.assertIn('no longer classifies', str(caught.exception))

    def test_recording_drift_is_rejected(self):
        with mock.patch.object(rbd.render_bgm, 'MARGIN', 4801), self.assertRaises(SystemExit) as caught:
            rbd.build()
        self.assertIn('loop frames drift', str(caught.exception))


if __name__ == '__main__':
    unittest.main()
