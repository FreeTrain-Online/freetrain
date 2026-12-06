"""P8-25 bank-timer prediction: record check, rules and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_bank_timers', ROOT / 'scripts/economy-bank-timers.py')
timers = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(timers)
o = timers.oracle


class EconomyBankTimersTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(timers.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = o.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def rejects(self, doc, message):
        with self.assertRaisesRegex(ValueError, message):
            timers.validate(self.sign(doc))

    def test_checked_record(self):
        self.assertEqual(timers.validate(deepcopy(self.record)), dict(events=3, kinds=['DepositDue', 'LoanDue', 'LoanWarning']))

    def test_loan_due_pays_principal_and_recalculates_totals(self):
        warning, due, deposit = self.record['events']
        self.assertEqual(warning['bookings'], [])
        self.assertEqual(warning['bank']['totalDebt'], 1_000_000)
        # A term under a year earns no interest (integer years); the closed loan leaves the total.
        self.assertEqual(due['bookings'], [['bankLoanDue', 0, 1_000_000]])
        self.assertEqual((due['bank']['loans'], due['bank']['totalDebt']), ([], 0))
        # ECON-D011: the deposit total is recalculated from the amount due (one whole year at 0.25%).
        self.assertEqual(due['bank']['totalDeposit'], 500_000 + 1_250)

    def test_deposit_due_renews_by_compounding_without_booking_or_recalculation(self):
        _, due, renewal = self.record['events']
        self.assertEqual(renewal['bookings'], [])
        self.assertEqual(renewal['bank']['totalDeposit'], due['bank']['totalDeposit'])
        [[ident, principal, start, end, renew]] = renewal['bank']['deposits']
        self.assertEqual((principal, start, renew), (501_250, renewal['at'], True))
        self.assertEqual(o.minute(end) - o.minute(start), self.record['inputs']['deposit']['termMinutes'])

    def test_a_whole_year_loan_earns_interest_and_a_closed_loan_takes_its_fixed_interest_out(self):
        i = deepcopy(self.record['inputs']); i['loan']['termMinutes'] = 2 * o.YEAR; i['untilMinute'] = i['builtMinute'] + 2 * o.YEAR + 1
        i['until'] = o.text(i['untilMinute'])
        due = next(e for e in timers.predict(i) if e['kind'] == 'LoanDue')
        self.assertEqual(due['bookings'], [['bankLoanDue', 0, 1_000_000 + int(1_000_000 * (0.045 + 2 / 200) * 2)]])

    def test_rejections(self):
        doc = deepcopy(self.record); doc['slice'] = 'P8-26'; self.rejects(doc, 'Overclaimed')
        doc = deepcopy(self.record); doc['events'][1]['bookings'][0][2] += 1; self.rejects(doc, 'prediction drift')
        doc = deepcopy(self.record); doc['events'].pop(0); self.rejects(doc, 'prediction drift')
        doc = deepcopy(self.record); doc['inputs']['loan']['termMinutes'] = 10; self.rejects(doc, 'exceed the warning lead')
        doc = deepcopy(self.record); doc['inputs']['until'] = 'Y1-01-01 00:00'; self.rejects(doc, 'Input minute drift')
        doc = deepcopy(self.record); doc['sha256'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'digest drift'):
            timers.validate(doc)


if __name__ == '__main__':
    unittest.main()
