"""P10-05: legacy identity index (D2) and the contribution-resolution record."""
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('legacy_identity_review', SCRIPTS / 'review-legacy-identity.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)


def suites(**generators):
    empty = dict(plugins={}, ids={}, generators={})
    result = {s: dict(empty) for s in review.SUITE_ORDER}
    for suite, rows in generators.items():
        result[suite] = dict(plugins={}, ids={}, generators=rows)
    return result


class GeneratedForm(unittest.TestCase):
    def test_parse_follows_load_sprites(self):
        self.assertEqual(review.GENERATED.match('{P}-00-0:1').groups(), ('{P}-00', '0', '1'))
        for explicit in ('{P}-2,0', '{P}-f0', '{P}-01:0', '{P}-0:1234567890', '{P}-a0'):
            self.assertIsNone(review.GENERATED.match(explicit), explicit)

    def test_matches_are_within_the_recipe_in_suite_order(self):
        s = suites(extra={'{P}': {('x', 1, 3)}}, v2={'{P}': {('y', 2, 2)}})
        self.assertEqual(review.generated_matches('{P}-0:1', s), (dict(parent='{P}', color=0, sprite=1), ['v2', 'extra']))
        self.assertEqual(review.generated_matches('{P}-0:2', s)[1], ['extra'])
        self.assertEqual(review.generated_matches('{P}-1:2', s)[1], [])
        self.assertEqual(review.generated_matches('{P}-1:1', s, ['bundled', 'extra'])[1], [])
        self.assertEqual(review.generated_matches('{P}', s), (None, []))

    def test_tiers_count_distinct_ids(self):
        s = suites(v2={'{P}': {('y', 1, 2)}})
        s['bundled'] = dict(plugins={}, ids={'{B}': {'system'}}, generators={})
        s['v2']['ids'] = {'{X}': {'y'}}
        ids = ['{B}', '{X}', '{P}-0:1', '{P}-0:2', '{U}']
        self.assertEqual(review.tiers(ids, s, ['bundled']), dict(exact=1, generated=0, defaultBell=0, omitted=4))
        self.assertEqual(review.tiers(ids, s, ['bundled', 'v2']), dict(exact=2, generated=1, defaultBell=0, omitted=2))


class Recipes(unittest.TestCase):
    def test_declaration_recipe(self):
        node = lambda *tags: dict(children=[dict(tag=t) for t in tags])
        self.assertEqual(review.recipe(node('name', 'sprite', 'sprite')), (1, 2))
        self.assertEqual(review.recipe(node('spriteType', 'colorVariation', 'pictures', 'height')), (2, 1))

    def test_v2_generators_are_complete_rectangles(self):
        _, _, generators, source = review.v2_suite()
        self.assertEqual(source['revision'], 'c8ec62e47a7f5089b666e57072164a0e14934466')
        self.assertEqual(sum(c * s for rows in generators.values() for _, c, s in rows), 23273)


class Index(unittest.TestCase):
    def test_shipped_index_and_record_are_current(self):
        index_text, record, notes = review.build(mock.Mock(v1_root=None, source_root=None, check=True))
        self.assertEqual(review.INDEX.read_text(encoding='utf-8'), index_text)
        self.assertEqual(review.read(review.RECORD), record)
        self.assertIn('v1: --v1-root not given; V1 rows carried over from the committed index', notes)

    def test_index_rows_point_at_plugins(self):
        index = json.loads(review.INDEX.read_text(encoding='utf-8'))
        plugins = index['plugins']
        self.assertEqual([s['id'] for s in index['suites']], review.SUITE_ORDER)
        self.assertTrue(all(0 <= i < len(plugins) for owners in index['ids'].values() for i in owners))
        self.assertTrue(all(0 <= r[0] < len(plugins) and r[1] >= 1 and r[2] >= 0
                            for rows in index['generators'].values() for r in rows))
        bell = index['ids'][review.DEFAULT_BELL]
        self.assertEqual([plugins[i][:2] for i in bell], [['bundled', 'system']])

    def test_record_states_the_findings_and_sample_evidence(self):
        record = review.read(review.RECORD)
        self.assertEqual([f['id'] for f in record['findings']], [f'RESOLVE-F0{i}' for i in range(1, 7)])
        self.assertEqual(record['explicitAliases'], [])
        self.assertEqual(record['overlaps']['v1OnlyExplicit'], 0)
        self.assertEqual(len(record['generatedIdRule']['sourcePins']), len(review.ARCHIVE_TREES))
        buildings = next(s for s in record['samples'] if s['label'] == 'exav-2.1.1.12-buildings')
        self.assertEqual(buildings['baseOnly'], dict(exact=11, generated=0, defaultBell=0, omitted=7))
        self.assertEqual(buildings['withV2'], dict(exact=11, generated=7, defaultBell=0, omitted=0))

    def test_drift_is_reported(self):
        record = review.read(review.RECORD)
        record['suites'][1]['explicitIds'] += 1
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'record.json'
            path.write_text(review.dump(record), encoding='utf-8')
            with mock.patch.object(review, 'RECORD', path), mock.patch.object(sys, 'argv', ['x', '--check']):
                with self.assertRaisesRegex(ValueError, 'Resolution record drift'):
                    review.main()

    def test_v1_file_set_must_match_the_pin(self):
        args = mock.Mock(v1_root='unused', source_root=None, check=True)
        pinned = next(s['source'] for s in review.read(review.RECORD)['suites'] if s['id'] == 'v1')
        changed = dict(pinned, fileSetSha256='0' * 64)
        with mock.patch.object(review, 'v1_suite', return_value=({}, {}, {}, changed)):
            with self.assertRaisesRegex(ValueError, 'V1 file set differs'):
                review.build(args)


if __name__ == '__main__':
    unittest.main()
