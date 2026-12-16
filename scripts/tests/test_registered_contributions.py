"""P8-22 registered-contribution closure: record check and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('reconcile_registered_contributions', ROOT / 'scripts/reconcile-registered-contributions.py')
rrc = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(rrc)
ARCHIVE = Path('/Users/dmark/dev/freetrain-exav-archive')


class RegisteredContributionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(rrc.RECORD.read_text(encoding='utf-8'))

    def fails(self, record, fragment):
        with self.assertRaises(SystemExit) as caught:
            rrc.validate(record)
        self.assertIn(fragment, str(caught.exception))

    def route(self, record, name):
        return next(r for r in record['routes'] if r['id'] == name)

    def test_checked_record(self):
        result = rrc.validate(deepcopy(self.record))
        self.assertEqual(result['contributions'], 483)
        # STRETCH-ROAD-CARS: the DummyCar menu moves from empty-extension to runtime.
        self.assertEqual(result['byClosure'], {'empty-extension': 3, 'owner-excluded': 2,
                                               'owner-removed': 1, 'runtime': 358, 'support': 119})
        self.assertEqual(result['byBinding']['doc/parity/bgm-delivery.json'], 3)

    def test_exceptions_name_their_owner_decisions(self):
        exceptions = [r for r in self.record['routes'] if r['closure'] not in rrc.IMPLEMENTED]
        self.assertEqual(sorted(r['id'] for r in exceptions),
                         ['dummy-copy', 'excluded-debug', 'external-music', 'manual', 'profile', 'undo-redo'])
        self.assertEqual(self.route(self.record, 'manual')['owner'], 'OWNER-MANUAL-2026-11-07')
        record = deepcopy(self.record)
        del self.route(record, 'manual')['owner']
        self.fails(record, 'route manual: an exception must name its owner')
        record = deepcopy(self.record)
        self.route(record, 'excluded-debug')['owner'] = 'OWNER-NOBODY'
        self.fails(record, 'unknown owner decision OWNER-NOBODY')

    def test_the_manual_is_a_standalone_site_owned_by_p9_help(self):
        support = self.route(self.record, 'support')
        self.assertEqual(support['remaining'][0]['owner'], 'P9-HELP')
        decision = self.record['owners'][support['remaining'][0]['decision']]
        self.assertIn('stand-alone website', decision['decision'])
        self.assertIn('iframe', decision['decision'])

    def test_every_route_needs_a_closure(self):
        record = deepcopy(self.record)
        record['routes'] = [r for r in record['routes'] if r['id'] != 'bank']
        self.fails(record, "differ from the P0-03 consumer routes: ['bank']")

    def test_implementations_need_existing_files_and_registered_destinations(self):
        record = deepcopy(self.record)
        self.route(record, 'stocks')['production'].append('src/FreeTrain.Online.Simulation/Missing.cs')
        self.fails(record, 'missing production src/FreeTrain.Online.Simulation/Missing.cs')
        record = deepcopy(self.record)
        self.route(record, 'stocks')['destinations'].append('stockChart')
        self.fails(record, 'stockChart is not a registered browser entry')
        record = deepcopy(self.record)
        self.route(record, 'reports')['witnesses'] = []
        self.fails(record, 'an implementation needs production, witnesses and slices')

    def test_bgm_delivery_supersedes_the_station_deferral(self):
        music = self.route(self.record, 'music')
        self.assertIn('music', music['destinations'])
        self.assertIn('web/src/lib/bgm.ts', music['production'])
        self.assertEqual(self.record['owners']['OWNER-BGM-2026-12-15']['disposition'], 'runtime')
        self.assertEqual(self.record['owners']['OWNER-AUDIO-2026-10-27']['reversedBy'], 'OWNER-BGM-2026-12-15')
        self.assertFalse([o for o in self.record['overrides'] if o['type'] == 'bgm'])
        # A restored deferral contradicts the BGM record.
        record = deepcopy(self.record)
        record['overrides'].append({'type': 'bgm', 'closure': 'owner-deferred', 'owner': 'OWNER-AUDIO-2026-10-27'})
        self.fails(record, 'bgm-delivery.json delivers runtime but the closure is owner-deferred')

    def with_bgm_record(self, change):
        original = rrc.load
        def load(path):
            doc = original(path)
            if Path(path).name == 'bgm-delivery.json':
                doc = deepcopy(doc)
                for c in doc['contributions']:
                    change(c)
            return doc
        return mock.patch.object(rrc, 'load', load)

    def test_supersession_must_be_explicit_and_match(self):
        with self.with_bgm_record(lambda c: c.pop('supersedes')):
            self.fails(deepcopy(self.record), 'station-delivery.json delivers owner-deferred but the closure is runtime')
        with self.with_bgm_record(lambda c: c['supersedes'].update(delivery='runtime-bound')):
            self.fails(deepcopy(self.record), 'which that record does not deliver')
        with self.with_bgm_record(lambda c: c['supersedes'].update(record='doc/parity/missing-delivery.json')):
            self.fails(deepcopy(self.record), 'supersedes an unknown or later record')

    def test_settings_symbols_must_be_in_production(self):
        record = deepcopy(self.record)
        record['settings'][0]['symbol'] = 'OpenHour = 10'
        self.fails(record, "'OpenHour = 10' is not in its production file")

    def test_booking_rows_are_unique_and_never_free(self):
        record = deepcopy(self.record)
        record['bookings']['rows'][1]['operations'].append('normalRailBuild')
        self.fails(record, "an operation is in two booking rows: ['normalRailBuild']")
        record = deepcopy(self.record)
        record['bookings']['noBooking'][0]['operations'].append('trainSale')
        self.fails(record, "an operation is both booked and free: ['trainSale']")

    def test_operations_match_rows_and_calendar(self):
        rows = self.record['bookings']['rows']
        self.assertEqual(rrc.genre_of('station/83/day', rows), 'RailService')
        self.assertEqual(rrc.genre_of('trainSale', rows), 'RailService')
        self.assertEqual(rrc.genre_of('stationRemoval', rows), 'Subsidiaries')
        self.assertIsNone(rrc.genre_of('station/x/day', rows))
        self.assertEqual(rrc.date(0), (1, 1))
        self.assertEqual(rrc.date(90 * rrc.DAY + 480), (1, 4))  # GameTime.StartMinute: Y1-04-01 08:00
        self.assertEqual(rrc.date(rrc.YEAR - 1), (1, 12))
        self.assertEqual(rrc.fiscal(2, 3), 1)
        self.assertEqual(rrc.fiscal(2, 4), 2)

    def test_scenario_report_follows_source_genres(self):
        scenario = self.record['bookings']['scenario']
        save = json.loads((ROOT / scenario['save']).read_text())
        self.assertEqual(rrc.report(save, self.record['bookings']['rows']), scenario['report'])
        rail = scenario['report']['RailService']
        self.assertGreater(int(rail['sales']['thisYear']), 0)        # fares and the P5 resale
        self.assertGreater(int(scenario['report']['RoadService']['expenditures']['thisYear']), 0)
        self.assertGreater(int(scenario['report']['Subsidiaries']['expenditures']['thisYear']), 0)
        # A save that books a fare under the wrong genre fails, whatever the report says.
        sale = next(t for t in save['mixed']['accounts']['transactions'] if t['operation'] == 'trainSale')
        sale['genre'] = '{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}'
        with self.assertRaises(SystemExit) as caught:
            rrc.report(save, self.record['bookings']['rows'])
        self.assertIn('trainSale is saved under Others, its source genre is RailService', str(caught.exception))
        record = deepcopy(self.record)
        record['bookings']['scenario']['report']['RailService']['sales']['today'] = '1'
        self.fails(record, 'scenario report differs from the record')

    @unittest.skipUnless((ARCHIVE / '.git').exists(), 'pinned ExAV archive not available')
    def test_pinned_source_manifests_settings_and_booking_sites(self):
        result = rrc.validate(deepcopy(self.record), ARCHIVE)
        self.assertEqual(result['source'], {'manifests': 56, 'declared': 482, 'bookingSites': 43})
        record = deepcopy(self.record)
        row = next(r for r in record['bookings']['rows'] if r['id'] == 'road-build')
        row['genre'] = 'RailService'
        with self.assertRaises(SystemExit) as caught:
            rrc.check_source(record, rrc.load(rrc.ACTIONS), ARCHIVE)
        self.assertIn('source genre ROAD_SERVICE but row road-build says RailService', str(caught.exception))
        record = deepcopy(self.record)
        record['bookings']['unreachable'] = record['bookings']['unreachable'][:1]
        with self.assertRaises(SystemExit) as caught:
            rrc.check_source(record, rrc.load(rrc.ACTIONS), ARCHIVE)
        self.assertIn('TwoDimStructure.cs:75: booking call site is in no booking row', str(caught.exception))


if __name__ == '__main__':
    unittest.main()
