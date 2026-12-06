"""P8-20 stadium passenger service: record check, model arithmetic and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_stadium_service', ROOT / 'scripts/economy-stadium-service.py')
service = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(service)
o = service.oracle


class EconomyStadiumServiceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(service.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = o.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def test_checked_record(self):
        self.assertEqual(service.validate(deepcopy(self.record)), dict(games=2, rows=921, stops=291, fares=145))

    def test_boarding_keeps_single_intermediates_and_the_packed_cap(self):
        # 8,292 waiting x amenity 100 x 0.01f x 0.3f = 2,487, capped at the packed 594.
        self.assertEqual(service.boarded(8292, 100, 594), 594)
        # The pre-rise departure of game 2: 9 waiting board 2 (2.7 truncated).
        self.assertEqual(service.boarded(9, 100, 594), 2)
        self.assertEqual(service.boarded(10, 100, 594), 3)
        self.assertEqual(service.boarded(0, 100, 594), 0)
        # Single, not double: 0.01f x 0.3f carries its rounding into the product.
        self.assertEqual(service.f32(service.f32(100.0 * service.ONE_PERCENT) * service.BOARDING), service.f32(0.3 * service.f32(1.0)))

    def test_hourly_and_daily_station_timers(self):
        s = service.Station(); s.gone, s.loaded, s.unloaded = 594, 1188, 594
        s.hour()
        self.assertEqual((s.gone, s.loaded, s.unloaded), (475, 1187, 593))
        log = service.Log(); log.today = 32
        friday = o.minute('Y1-04-14 00:00'); saturday = o.minute('Y1-04-15 00:00')
        self.assertEqual((o.wday(friday), o.wday(saturday)), (5, 6))
        log.day(friday)
        self.assertEqual((log.today, log.yesterday, log.week, log.last), (0, 32, 2.0, 0.0))
        log.today = 32; log.day(saturday)
        self.assertEqual((log.yesterday, log.week, log.last), (32, 0.0, (4.0 / 7.0) ** 5.0))

    def test_both_games_board_the_crowd_and_book_the_fares(self):
        packed, fare = self.record['inputs']['stock']['packed'], self.record['inputs']['stock']['fare']
        for g in self.record['games']:
            self.assertEqual(g['base'], g['audience'] // 3)
            crowd = [d for d in g['departures'] if d['boarded'] == packed]
            self.assertTrue(crowd)
            self.assertTrue(all(d['demand'] == g['base'] for d in crowd))
            for f in g['crowdFares']:
                self.assertEqual(f['revenue'], f['passengers'] * fare * f['distance'] * 2)
        b = [f for g in self.record['games'] for f in g['crowdFares'] if f['station'] == 'B']
        self.assertEqual({(f['passengers'], f['distance'], f['revenue']) for f in b}, {(594, 24, 11_404_800)})
        # Outside the windows the stadium supplies its resting 10 to A only.
        start = self.record['start']
        self.assertEqual((start['A'][6], start['B'][6]), (10, 0))

    def test_development_reads_the_rotated_logs(self):
        rows = [r for r in self.record['rows'] if r.get('plans')]
        for r in rows:
            for key, strength, budget in r['plans']:
                imports, exports, trains = (log[2] for log in r['logs'][key])
                self.assertEqual(strength, (imports + exports * 0.1) * 0.2)
                self.assertEqual(budget, int(trains))
        week = next(r for r in rows if r['at'] == 'Y1-04-15 00:00')
        self.assertGreater(week['plans'][0][1], 2.0)  # game 1's crowd is in last week's logs

    def test_rejects_rehashed_drift_and_scope_tampering(self):
        doc = deepcopy(self.record); doc['rows'][40]['A'][3] += 1
        with self.assertRaisesRegex(ValueError, 'Record digest drift'):
            service.validate(doc)
        with self.assertRaisesRegex(ValueError, 'Prediction mismatch: rows'):
            service.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['status'] = 'source-trace'
        with self.assertRaisesRegex(ValueError, 'Overclaimed record scope'):
            service.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['stadiumTracesSha256'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'P8-18 trace record drift'):
            service.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['games'][1]['crowdFares'][0]['revenue'] += 1
        with self.assertRaisesRegex(ValueError, 'Prediction mismatch: games'):
            service.validate(self.sign(doc))

    def test_rejects_inputs_outside_the_model(self):
        doc = deepcopy(self.record); doc['inputs']['stations']['B'] = [24, 28, 2]
        with self.assertRaisesRegex(ValueError, 'exactly station A'):
            service.validate(self.sign(doc))
        doc = deepcopy(self.record); stop = doc['inputs']['stops'][10]
        stop['depart'] = stop['depart'][:-2] + '00'
        with self.assertRaisesRegex(ValueError, 'whole hour'):
            service.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['inputs']['stops'][11]['arrive'] = doc['inputs']['stops'][10]['arrive']
        with self.assertRaisesRegex(ValueError, 'Stops overlap'):
            service.validate(self.sign(doc))


if __name__ == '__main__':
    unittest.main()
