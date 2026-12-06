"""P8-18 seeded multi-season stadium traces: record check and integrity regressions."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_stadium_traces', ROOT / 'scripts/economy-stadium-traces.py')
traces = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(traces)
o = traces.oracle


class EconomyStadiumTraceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(traces.RECORD.read_text())

    def sign(self, doc):
        doc['sha256'] = o.digest({k: v for k, v in doc.items() if k != 'sha256'})
        return doc

    def test_checked_record(self):
        self.assertEqual(traces.validate(deepcopy(self.record)), dict(traces=3, minutes=1052, games=317, events=1435))

    def test_stream_seed_and_unit_draw(self):
        self.assertEqual(self.record['generatorCheck']['stadiumSeed0'], traces.stock.stream_seed(0, 'stadium'))
        a, b = traces.Draws(0), traces.stock.Generator(traces.stock.stream_seed(0, 'stadium'))
        self.assertEqual(a.unit('stadium'), b.sample() * (1.0 / traces.stock.MODULUS))
        with self.assertRaisesRegex(ValueError, 'only the stadium stream'):
            a.int('stock-economy', 2)

    def test_the_model_reproduces_both_p802_season_traces_with_their_literal_draws(self):
        # The same queue, run on P8-02's controlled draws, gives the oracle's events.
        fixtures = json.loads(o.FIXTURES.read_text())
        for case in fixtures['groups']['stadiumSeason']['cases']:
            i = case['input']; rnd = o.Stream({'stadium': i['draws']})
            m = traces.Season(rnd, o.minute(i['builtAt'])); until = o.minute(i['until']); seen = []
            while m.queue and m.queue[0][0] <= until:
                t, _, kind, gid = traces.heapq.heappop(m.queue); e = m.step(t, kind, gid)
                if e['event'] in ('game', 'decay', 'newYear'): seen.append((o.text(t), e['event']))
            rnd.finish()
            self.assertEqual(seen, [(e['at'], e['event']) for e in case['expected']['events'][1:]], case['id'])

    def test_traces_cover_two_seasons_and_the_awkward_paths(self):
        c = self.record['coverage']
        self.assertTrue(all(c['branches'].values()) and all(c['results'].values()))
        self.assertGreater(c['capped'], 0)
        self.assertGreater(c['sharedGameMinutes'], 0)
        self.assertGreater(c['fixtureDivergence'], 0)
        self.assertGreater(c['strengthFloor'], 0)
        for t in self.record['traces']:
            events = traces.events(t)
            self.assertGreaterEqual(sum(e['event'] == 'newYear' for e in events), 2)
            # Population phases: entering audience/3 at the game, then outgoing, then rest.
            g = next(e for e in events if e['event'] == 'game')
            self.assertEqual(g['population'], [10, g['audience'] // 3])
        invested = [t for t in self.record['traces'] if 'investments' in t]
        self.assertEqual(len(invested), 1)
        self.assertEqual(max(e['strength'] for e in traces.events(invested[0]) if e['event'] == 'reinforce'), 100)

    def test_a_short_run_reproduces_the_record_prefix(self):
        t = self.record['traces'][0]
        built = o.minute(t['builtAt'])
        short = traces.trace(t['seed'], built, built + 60 * o.DAY)
        self.assertEqual(short['built'], t['built'])
        self.assertEqual(short['minutes'], t['minutes'][:len(short['minutes'])])

    def test_rejects_rehashed_drift_and_scope_tampering(self):
        doc = deepcopy(self.record)
        doc['traces'][0]['minutes'][3]['digest'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'Record digest drift'):
            traces.validate(doc)
        doc = deepcopy(self.record); doc['status'] = 'source-trace'
        with self.assertRaisesRegex(ValueError, 'Overclaimed record scope'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['fixturesSha256'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'P8-02 fixture hash drift'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['traces'] = doc['traces'][:2]
        with self.assertRaisesRegex(ValueError, 'Seed coverage drift'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['traces'][0]['until'] = 'Y2-01-01 00:00'
        with self.assertRaisesRegex(ValueError, 'two seasons'):
            traces.validate(self.sign(doc))

    def test_rejects_a_rehashed_wrong_literal(self):
        doc = deepcopy(self.record)
        game = next(e for e in traces.events(doc['traces'][1]) if e['event'] == 'game')
        game['audience'] += 1
        with self.assertRaisesRegex(ValueError, 'Trace mismatch: seed 35 minutes'):
            traces.validate(self.sign(doc))
        doc = deepcopy(self.record); doc['p802December'][4]['sourceFixtures'] = doc['p802December'][4]['fixtures']
        with self.assertRaisesRegex(ValueError, 'P8-02 December fixture lists mismatch'):
            traces.validate(self.sign(doc))


if __name__ == '__main__':
    unittest.main()
