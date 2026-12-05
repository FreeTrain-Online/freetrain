"""P8-14 seeded stock-economy year traces: record check and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_stock_traces', ROOT / 'scripts/economy-stock-traces.py')
traces = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(traces)


class EconomyStockTraceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(traces.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = traces.oracle.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def test_checked_record(self):
        self.assertEqual(traces.validate(deepcopy(self.record)), dict(traces=2, days=792, updates=6320, events=799))

    def test_generator_matches_the_seeded_vector(self):
        # System.Random(0).Next() and the documented first samples of the frozen algorithm.
        self.assertEqual(traces.Generator(0).sample(), 1559595546)
        self.assertEqual(self.record['generatorCheck']['seed0First'], 1559595546)
        # Large derived seeds wrap in Int32 instead of overflowing the table.
        g = traces.Generator(2**31 - 1)
        self.assertTrue(all(0 <= g.sample() < traces.MODULUS for _ in range(200)))

    def test_traces_span_a_year_across_april_from_world_start(self):
        for t in self.record['traces']:
            self.assertEqual(t['createdAt'], 'Y1-04-01 08:00')
            self.assertEqual(t['days'][0]['day'], 'Y1-04-01')
            self.assertIn('Y2-04-01 01:00', [m['at'] for m in t['months']])
            self.assertEqual(len(t['days']), 396)
            # Six-hourly major (01/07/13/19) and minor (04/10/16/22) updates.
            self.assertEqual(t['days'][0]['updates'], 5)
            self.assertTrue(all(d['updates'] == 8 for d in t['days'][1:-1]))
            self.assertGreater(sum(len(d['events']) for d in t['days']), 300)

    def test_a_short_run_reproduces_the_record_prefix(self):
        t = self.record['traces'][0]
        start = traces.oracle.minute(t['createdAt'])
        short = traces.trace(t['seed'], start, start + 10 * traces.DAY - 8 * 60 - 1)   # through Y1-04-10 23:59
        self.assertEqual(short['creation'], t['creation'])
        self.assertEqual(short['days'], t['days'][:10])

    def test_rejects_rehashed_drift_and_scope_tampering(self):
        doc = deepcopy(self.record)
        doc['traces'][0]['days'][3]['digest'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'Record digest drift'):
            traces.validate(doc)
        doc = deepcopy(self.record); doc['status'] = 'source-trace'
        with self.assertRaisesRegex(ValueError, 'Overclaimed record scope'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['fixturesSha256'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'P8-02 fixture hash drift'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['generatorCheck']['seed0First'] += 1
        with self.assertRaisesRegex(ValueError, 'Generator vector drift'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['traces'] = doc['traces'][:1]
        with self.assertRaisesRegex(ValueError, 'Seed coverage drift'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['traces'][1]['until'] = 'Y2-03-31 08:00'
        with self.assertRaisesRegex(ValueError, 'does not span a year across April'):
            traces.validate(self.sign(doc))

    def test_rejects_a_rehashed_wrong_literal(self):
        doc = deepcopy(self.record)
        doc['traces'][0]['months'][2]['prices'][5] += 1
        with self.assertRaisesRegex(ValueError, 'Trace mismatch: seed 0 months'):
            traces.validate(self.sign(doc))


if __name__ == '__main__':
    unittest.main()
