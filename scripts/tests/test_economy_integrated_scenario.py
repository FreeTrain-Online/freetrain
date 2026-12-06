"""P8-23 integrated economic scenario: record check, composed rules and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_integrated_scenario', ROOT / 'scripts/economy-integrated-scenario.py')
scenario = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(scenario)
o = scenario.oracle


class EconomyIntegratedScenarioTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(scenario.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = o.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def rejects(self, doc, message):
        with self.assertRaisesRegex(ValueError, message):
            scenario.validate(self.sign(doc))

    def milestone(self, name):
        return next(m['observed'] for m in self.record['milestones'] if m['name'] == name)

    def test_checked_record(self):
        result = scenario.validate(deepcopy(self.record))
        self.assertEqual(result, dict(entries=26, games=5, milestones=5, stockEvents=10, repricings=87))

    def test_fiscal_year_end_moves_every_genre_into_last_year(self):
        before, after = self.milestone('yearEnd')['report'], self.milestone('april')['report']
        for genre in scenario.registrations.GENRES:
            for side in ('sales', 'expenditures'):
                self.assertEqual(after[genre][side]['lastYear'], before[genre][side]['thisYear'])
                self.assertEqual(before[genre][side]['lastYear'], '0')
        # Only the 00:00 station and platform charges book after the rollover.
        self.assertEqual(after['RailService']['expenditures']['thisYear'], '18000')

    def test_balance_sheet_adds_up_and_cash_is_the_journal(self):
        for m in self.record['milestones']:
            s = m['observed']['balanceSheet']
            lines = ('cash', 'deposits', 'securities', 'subsidiaries', 'land', 'trains')
            self.assertEqual(int(s['assets']), sum(int(s[k]) for k in lines))
            self.assertEqual(int(s['net']), int(s['assets']) - int(s['liabilities']))
            self.assertEqual(s['cash'], m['observed']['cash'])
            self.assertEqual(int(s['deposits']), m['observed']['bank']['totalDeposit'])
            self.assertEqual(int(s['loans']), m['observed']['bank']['totalDebt'])

    def test_pre_start_fixtures_use_the_csharp_remainder(self):
        # Built Y1-01-03 16:15: the source schedules from the Friday after +60 days,
        # whose elapsed time from the 08:00 world start is negative.
        built = o.minute(self.record['inputs']['production']['stadium']['completedAt'])
        rnd = o.Stream({'stadium': [1, 10, 0, 17, 1, 14, 1, 10]})
        games = scenario.first_fixtures(built, rnd)
        self.assertEqual([g['at'] for g in games], ['Y1-03-06 14:00', 'Y1-03-13 19:00', 'Y1-03-20 14:00', 'Y1-03-27 14:00'])
        # Python's floored % would put every game one day later.
        self.assertNotEqual(scenario.cs_mod(-5, 3), -5 % 3)

    def test_valuation_is_the_current_one(self):
        # ECON-D010: structure + land + 10 x profit, recomputed rather than accumulated.
        self.assertEqual(scenario.valuation(1_500_000, 0), 1_500_000 + 10 * scenario.profit(1_500_000, 0))
        half = next(r for r in self.milestone('horizon')['subsidiaries'] if r[0] == 134)
        self.assertEqual(half[1], scenario.valuation(2_500_000, half[2]))

    def test_mutations_fail(self):
        doc = deepcopy(self.record); doc['entries'][9][3] += 1
        self.rejects(doc, 'Prediction mismatch: entries')
        doc = deepcopy(self.record); doc['milestones'][2]['observed']['report']['SoccerTeam']['sales']['thisYear'] = '1'
        self.rejects(doc, 'Prediction mismatch: milestones')
        doc = deepcopy(self.record); doc['games'][0][3] += 1
        self.rejects(doc, 'Prediction mismatch: games')
        doc = deepcopy(self.record); doc['stockEvents'].pop()
        self.rejects(doc, 'Prediction mismatch: stockEvents')

    def test_production_inputs_cannot_steer_the_model(self):
        # A repricing land value at a minute the model did not schedule is refused.
        doc = deepcopy(self.record)
        at, cid, land = doc['inputs']['production']['companies']['reprices'][0]
        doc['inputs']['production']['companies']['reprices'][0] = [o.text(o.minute(at) + 1), cid, land]
        self.rejects(doc, 'No production land value|did not predict')
        # A different completion minute moves every game.
        doc = deepcopy(self.record)
        doc['inputs']['production']['stadium']['completedAt'] = 'Y1-01-04 16:15'
        self.rejects(doc, 'Prediction mismatch|Split day without a milestone')
        # A P4-P7 day sum cannot carry an economy operation.
        doc = deepcopy(self.record)
        doc['inputs']['production']['bookings'].append([5, 0, 'stockBuy', 0, 1])
        self.rejects(doc, 'stockBuy')

    def test_commands_are_refused_where_the_source_refuses(self):
        doc = deepcopy(self.record)
        sell = next(a for a in doc['inputs']['actions'] if a['kind'] == 'stockSell')
        sell['at'] = 'Y1-04-02 10:30'   # Sunday: the market is closed (ECON-D038)
        doc['inputs']['actions'].sort(key=lambda a: o.minute(a['at']))
        self.rejects(doc, 'outside market hours')
        doc = deepcopy(self.record)
        buy = next(a for a in doc['inputs']['actions'] if a['kind'] == 'subsidiaryBuy')
        buy['id'] = '148'                # owned since completion; never listed
        self.rejects(doc, 'Only a listed company is bought')

    def test_digest_and_dependencies(self):
        doc = deepcopy(self.record); doc['coverage']['games'] = 4
        with self.assertRaisesRegex(ValueError, 'digest'):
            scenario.validate(doc)
        doc = deepcopy(self.record); doc['dependencies']['doc/parity/economy-review.json'] = '0' * 64
        self.rejects(doc, 'Dependency drift')
        doc = deepcopy(self.record); doc['slice'] = 'P8-24'
        self.rejects(doc, 'Overclaimed')


if __name__ == '__main__':
    unittest.main()
