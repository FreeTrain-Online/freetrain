"""P8-11 owner-decided bank trace record (ECON-D035/D036) integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_bank_decisions', ROOT / 'scripts/economy-bank-decisions.py')
decisions = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(decisions)


class EconomyBankDecisionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(decisions.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = decisions.oracle.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def trace(self, doc, id):
        return next(t for t in doc['traces'] if t['id'] == id)

    def test_checked_record(self):
        self.assertEqual(decisions.validate(deepcopy(self.record)), dict(traces=11, differing=4, decisions=2))

    def test_settled_answers(self):
        full = self.trace(self.record, 'bank-loan-partial-then-full')['decided']
        self.assertEqual([e['totalDebt'] for e in full if e['event'] == 'repay'], [600000, 0])   # ECON-D035
        self.assertNotIn('loanDue', [e['event'] for e in full])                                # ECON-D036
        payout = self.trace(self.record, 'bank-deposit-double-payout')['decided']
        self.assertEqual([b for e in payout for b in e['bookings'] if b[0] == 'earn'], [['earn', 100000]])
        renewal = self.trace(self.record, 'bank-deposit-orphan-renewal')['decided']
        self.assertEqual([e['event'] for e in renewal], ['deposit', 'cancelNow'])
        two = self.trace(self.record, 'bank-two-loans-remainder')['decided']
        self.assertEqual(two[2]['totalDebt'], 1599999)

    def test_rejects_rehashed_wrong_literal_and_unbound_question(self):
        doc = deepcopy(self.record)
        self.trace(doc, 'bank-loan-full-cycle')['decided'][0]['cash'] += 1
        with self.assertRaisesRegex(ValueError, 'Decided trace mismatch'):
            decisions.validate(self.sign(doc))
        doc = deepcopy(self.record)
        self.trace(doc, 'bank-loan-full-cycle')['ownerQuestions'] = ['ECON-Q001']
        with self.assertRaisesRegex(ValueError, 'Owner question binding drift'):
            decisions.validate(self.sign(doc))
        doc = deepcopy(self.record)
        doc['decisions'][0]['codeComment'] = ''
        with self.assertRaisesRegex(ValueError, 'Unbound decision'):
            decisions.validate(self.sign(doc))
        doc = deepcopy(self.record)
        doc['traces'][0]['decided'] = []
        with self.assertRaisesRegex(ValueError, 'Record digest drift'):
            decisions.validate(doc)

    def test_decisions_never_apply_to_source_traces(self):
        case = json.loads(decisions.oracle.FIXTURES.read_text())['groups']['bankTraces']['cases'][0]
        with self.assertRaisesRegex(ValueError, 'adapted trace only'):
            decisions.oracle.bank_trace(case['input'], False, True)


if __name__ == '__main__':
    unittest.main()
