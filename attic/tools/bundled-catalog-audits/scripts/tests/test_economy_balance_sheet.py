"""P8-21 computed balance sheet: record check, valuation arithmetic and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_balance_sheet', ROOT / 'scripts/economy-balance-sheet.py')
sheet = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(sheet)


class EconomyBalanceSheetTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(sheet.RECORD.read_text())
        cls.save = json.loads((ROOT / cls.record['paths']['open']).read_text())
        cls.prices = sheet.train_prices(json.loads(sheet.CATALOG.read_text()))

    def sign(self, doc):
        doc['sha256'] = sheet.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def test_checked_record(self):
        result = sheet.validate(deepcopy(self.record))
        self.assertEqual(result['points'], 2)
        self.assertEqual(result['net'], self.record['sheets']['open']['net'])

    def test_every_line_has_items_and_the_totals_add_up(self):
        s = self.record['sheets']['open']
        self.assertEqual({k: s[k]['count'] for k in sheet.LINES} | {'loans': s['loans']['count']},
                         dict(deposits=1, securities=2, subsidiaries=2, land=4, trains=2, loans=1))
        self.assertEqual(int(s['assets']), int(s['cash']) + sum(int(s[k]['amount']) for k in sheet.LINES))
        self.assertEqual(int(s['net']), int(s['assets']) - int(s['liabilities']))

    def test_storage_mapping_and_land_value(self):
        # 80 x 32 world: Center = 15. (14, 10) -> H 4, V 11; (31, 31) -> H 23, V 15.
        self.assertEqual(sheet.storage(14, 10, 32), (4, 11))
        self.assertEqual(sheet.storage(31, 31, 32), (23, 15))
        # Arithmetic shift floors a negative odd sum.
        self.assertEqual(sheet.storage(0, 0, 32), (-8, 15))
        heat = dict(verticalSize=1, q=[0.0] * 9)
        heat['q'][(0 + 1) * 3 + (0 + 1)] = 100.0  # CITY-D001 reads [h+1, v+1]
        # int(100 ** 0.3) = 3 (3.98 truncated before x10).
        self.assertEqual(sheet.land_value(heat, 0.30000001192092896, *self.cell_at(0, 0, 1), 1), 30)

    def cell_at(self, h, v, vertical):
        for x in range(-20, 20):
            for y in range(-20, 20):
                if sheet.storage(x, y, vertical) == (h, v):
                    return x, y
        raise AssertionError('no cell')

    def test_train_resale_ages_by_whole_years(self):
        save = deepcopy(self.save)
        t = save['mixed']['fleet']['trains'][0]
        price = self.prices[t['definition']['contributionId']] * len(t['cars'])
        base = int(sheet.sheet(save, self.prices)['trains']['amount'])
        self.assertEqual(base, price // 2 * 2)
        t['purchaseMinute'] = str(int(save['clock']['absoluteMinute']) - sheet.YEAR)
        self.assertEqual(int(sheet.sheet(save, self.prices)['trains']['amount']), price // 3 + price // 2)
        t['purchaseMinute'] = None
        self.assertEqual(int(sheet.sheet(save, self.prices)['trains']['amount']), price // 2)

    def test_bank_lines_are_the_running_totals_not_the_instrument_sums(self):
        save = deepcopy(self.save)
        bank = save['mixed']['economy']['bank']
        bank['totalDebt'] = '-7'
        s = sheet.sheet(save, self.prices)
        self.assertEqual((s['loans']['amount'], s['liabilities']), ('-7', '-7'))
        self.assertEqual(s['loans']['count'], len(bank['loans']))

    def test_unowned_subsidiaries_and_unheld_stocks_are_excluded(self):
        save = deepcopy(self.save)
        save['mixed']['economy']['subsidiaries']['ownedHalves'] = []
        self.assertEqual(sheet.sheet(save, self.prices)['subsidiaries']['count'], 1)
        for c in save['mixed']['economy']['stocks']['companies']:
            c['owned'] = 0
        self.assertEqual(sheet.sheet(save, self.prices)['securities'], dict(amount='0', count=0))

    def test_cash_replays_the_journal(self):
        save = deepcopy(self.save)
        save['mixed']['accounts']['transactions'][0]['cashAfter'] = '1'
        with self.assertRaisesRegex(ValueError, 'cash drift'):
            sheet.sheet(save, self.prices)

    def test_tampered_records_fail(self):
        doc = deepcopy(self.record)
        doc['sheets']['open']['land']['amount'] = str(int(doc['sheets']['open']['land']['amount']) + 1)
        with self.assertRaisesRegex(ValueError, 'Prediction mismatch: open'):
            sheet.validate(self.sign(doc))
        doc = deepcopy(self.record)
        doc['saves']['stepped'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'Save drift'):
            sheet.validate(self.sign(doc))
        doc = deepcopy(self.record)
        doc['decisions'] = ['ECON-D007']
        with self.assertRaisesRegex(ValueError, 'Decision drift'):
            sheet.validate(self.sign(doc))
        doc = deepcopy(self.record)
        doc['slice'] = 'P8-28'
        with self.assertRaisesRegex(ValueError, 'Overclaimed'):
            sheet.validate(doc)
        doc = deepcopy(self.record)
        doc['description'] += '.'
        with self.assertRaisesRegex(ValueError, 'digest'):
            sheet.validate(doc)


if __name__ == '__main__':
    unittest.main()
