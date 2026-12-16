"""P10-02 reader cross-check record: canonical graph form, limits pin and budget table."""
import copy
import importlib.util
import json
from pathlib import Path
import sys
import unittest

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('legacy_reader_review', SCRIPTS / 'review-legacy-reader.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)
import parity_nrbf  # noqa: E402

FIXTURE = SCRIPTS.parent / 'tests/fixtures/legacy-reader/mono-graph.ftgd'


def record():
    return json.loads(review.RECORD.read_text(encoding='utf-8'))


class CanonicalForm(unittest.TestCase):
    def test_scalars_are_typed_and_unambiguous(self):
        self.assertEqual(review.scalar(None), '~')
        self.assertEqual(review.scalar(dict(ref=-3)), '@-3')
        self.assertEqual(review.scalar(4), 'i:4')
        self.assertEqual(review.scalar(1.5), 'd:000000000000f83f')
        self.assertEqual(review.scalar('nan'), 's:3:nan')
        # Length prefixes count UTF-8 bytes, so text needs no escaping.
        self.assertEqual(review.scalar('ア b'), 's:5:ア b')
        with self.assertRaises(ValueError):
            review.scalar(True)

    def test_type_info_forms(self):
        self.assertEqual(review.info(None), '~')
        self.assertEqual(review.info(8), 'p:8')
        self.assertEqual(review.info('System.Int32[,]'), 's:15:System.Int32[,]')
        self.assertEqual(review.info(dict(name='A', libraryId=2)), 'c:1:A:2')

    def test_graph_digest_sees_every_value(self):
        streams = parity_nrbf.Reader(FIXTURE.read_bytes()).streams()
        base = review.graph_summary(streams[1])
        changed = copy.deepcopy(streams[1])
        world = changed['nodes'][changed['rootId']]
        member = next(m for m in world['members'] if m['name'] == 'waterLevel')
        member['value'] = 5
        self.assertNotEqual(base['graphSha256'], review.graph_summary(changed)['graphSha256'])
        self.assertEqual(base['typeCounts'], review.graph_summary(changed)['typeCounts'])

    def test_fixture_measure_is_reproducible(self):
        raw = FIXTURE.read_bytes()
        first, second = review.measure(raw), review.measure(raw)
        self.assertEqual(first, second)
        self.assertEqual(first['objects'], sum(g['objects'] for g in first['graphs']))
        self.assertEqual(first['records'], sum(first['recordCounts'].values()))


class RecordIntegrity(unittest.TestCase):
    def test_committed_record_is_valid(self):
        review.validate(record())

    def test_limits_follow_the_review_reader(self):
        document = record()
        document['limits']['records'] += 1
        with self.assertRaisesRegex(ValueError, 'limits'):
            review.validate(document)

    def test_budget_table_is_derived(self):
        document = record()
        if not document['samples']:
            self.skipTest('no committed samples')
        document['budgets']['records']['maximumUse'] = 0.1
        with self.assertRaisesRegex(ValueError, 'Budget'):
            review.validate(document)

    def test_unreviewed_samples_are_refused(self):
        document = record()
        document['samples'].append(dict(document['samples'][0] if document['samples'] else {}, sampleSha256='0' * 64,
                                        graphs=[], objects=0, records=0, recordCounts={}))
        with self.assertRaisesRegex(ValueError, 'Unreviewed'):
            review.validate(document)


if __name__ == '__main__':
    unittest.main()
