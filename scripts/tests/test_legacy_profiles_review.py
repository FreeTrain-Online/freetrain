"""P10-03: profile table generator (layout variants, enum declarations, adapter rules)."""
import copy
import importlib.util
import json
from pathlib import Path
import sys
import unittest
from unittest import mock

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('legacy_profiles_review', SCRIPTS / 'review-legacy-profiles.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)


def m(name, kind='p', info=8):
    return [name, kind, info] if kind in ('p', 'p[]', 'class') else [name, kind]


class EnumDeclarations(unittest.TestCase):
    def test_values_follow_csharp_rules(self):
        text = 'namespace a {\n  // enum Phase { Old }\n  enum Phase : byte { A, B = 5, C, /* D, */ E = 1 }\n}'
        parsed = review.parse_enum(text, 'Phase')
        self.assertEqual(parsed['members'], [['A', 0], ['B', 5], ['C', 6], ['E', 1]])
        self.assertEqual(parsed['underlying'], 2)
        self.assertFalse(parsed['flags'])
        self.assertEqual(parsed['lines'], [3, 3])

    def test_commented_duplicate_declarations_are_ignored(self):
        # AdvancedStationHandler.cs keeps the pre-YZ_20080906 StationAction commented out.
        text = '//\tinternal enum StationAction {\n//\t\tpass,\n//\t}\n\tinternal enum StationAction {\n\t\tpass, // p\n\t\tstop\n\t}'
        self.assertEqual(review.parse_enum(text, 'StationAction')['members'], [['pass', 0], ['stop', 1]])

    def test_flags_and_ambiguity(self):
        self.assertTrue(review.parse_enum('[Flags]\npublic enum Dir { N = 8, E = 4 }', 'Dir')['flags'])
        with self.assertRaisesRegex(ValueError, '2 live declarations'):
            review.parse_enum('enum State { A }\nclass X { enum State { B } }', 'State')


class Layouts(unittest.TestCase):
    def test_variable_pattern(self):
        pattern = review.VARIABLE_LAYOUTS['System.DelegateSerializationHolder']
        entry = ['Delegate', 'class', 'System.DelegateSerializationHolder+DelegateEntry']
        self.assertTrue(review.fits_variable(pattern, [entry, ['target0', 'class', 'X'], ['method0', 'class', 'Y']]))
        self.assertTrue(review.fits_variable(pattern, [entry] + [[f'{n}{i}', 'class', 'Z'] for i in range(3) for n in ('target', 'method')]))
        self.assertFalse(review.fits_variable(pattern, [entry, ['target1', 'class', 'X'], ['method1', 'class', 'Y']]))
        self.assertFalse(review.fits_variable(pattern, [entry, ['target0', 'class', 'X']]))

    def test_runtime_class_names_merge_to_star(self):
        a = [m('owner', 'class', 'freetrain.world.rail.Station'), m('n')]
        b = [m('owner', 'class', 'freetrain.world.structs.Commercial'), m('n')]
        self.assertEqual(review.merge_members(a, b), [['owner', 'class', '*'], m('n')])
        with self.assertRaises(ValueError):
            review.merge_members(a, [m('owner', 'class', 'X'), m('n', 'p', 9)])

    def test_differences_name_every_edit(self):
        old = [m('a'), m('lastweek', 'p', 6), m('treePrice', 'p', 8), m('type', 'class', 'T'), m('type', 'class', 'T')]
        new = [m('a'), m('treePrice', 'p', 9), m('lastweekperday', 'p', 6), m('type', 'class', 'T')]
        self.assertEqual(sorted(review.differences(old, new)),
                         [('lastweek', 'drop'), ('lastweekperday', 'added'), ('treePrice', 'widen'), ('type', 'drop')])
        with self.assertRaisesRegex(ValueError, 'unreviewed kind change'):
            review.differences([m('a', 'p', 9)], [m('a', 'p', 8)])

    def test_every_variant_needs_a_reviewed_rule(self):
        layouts = {'T': dict(assembly='A', variants=[
            dict(profiles=['exav-0.4'], evidence='sample', members=[m('a')]),
            dict(profiles=[review.STABLE], evidence='sample', members=[m('a'), m('b')])])}
        with mock.patch.dict(review.ADAPTER_RULES, {}, clear=True):
            with self.assertRaisesRegex(ValueError, 'Unreviewed layout difference'):
                review.review_variants(layouts)
            review.ADAPTER_RULES['T'] = [('b', 'default')]
            self.assertEqual(review.review_variants(layouts)[0]['rules'], [dict(member='b', rule='default')])
            review.ADAPTER_RULES['T'] = [('c', 'default')]
            with self.assertRaisesRegex(ValueError, 'Adapter rule drift'):
                review.review_variants(layouts)
            review.ADAPTER_RULES['T'] = [('b', 'default')]
            review.ADAPTER_RULES['U'] = [('x', 'drop')]
            with self.assertRaisesRegex(ValueError, 'without a variant'):
                review.review_variants(layouts)

    def test_source_derived_variants_extend_the_04_layout(self):
        per_profile = {p: {} for p in review.PROFILES}

        def base(rule):
            # An inserted member follows its anchor; a replaced one (P10-07a SearchPlan) is the 0.4 Int32 member.
            return [m(rule['after'], 'p', 1)] if 'after' in rule else [m(rule['replace'][0], 'p', 8)]
        per_profile['exav-0.4'] = {name: ('FreeTrain.Core', base(rule)) for name, rule in review.SOURCE_DERIVED.items()}
        layouts = review.combine(per_profile)
        for name, rule in review.SOURCE_DERIVED.items():
            derived = layouts[name]['variants'][-1]
            self.assertEqual(derived['evidence'], 'source-derived')
            self.assertEqual(derived['profiles'], [review.STABLE])
            expected = [m(rule['after'], 'p', 1), rule['member']] if 'after' in rule else [list(rule['replace'])]
            self.assertEqual(derived['members'], expected)


class CommittedTable(unittest.TestCase):
    def setUp(self):
        self.runtime = json.loads(review.RUNTIME.read_text(encoding='utf-8'))
        self.record = json.loads(review.RECORD.read_text(encoding='utf-8'))

    def test_check_passes_and_runtime_hash_is_recorded(self):
        text, record, _ = review.build(mock.Mock(source_root=None, check=True))
        self.assertEqual(text, review.RUNTIME.read_text(encoding='utf-8'))
        self.assertEqual(record, self.record)
        self.assertEqual(record['runtimeTable']['sha256'], review.sha(text.encode('utf-8')))

    def test_absent_historical_samples_come_from_the_committed_table(self):
        absent = {sha: (label, 'tmp/absent-' + label) if label in ('exav-0.4', 'exav-0.6.2') else (label, path)
                  for sha, (label, path) in review.KNOWN_SAMPLES.items()}
        with mock.patch.object(review, 'KNOWN_SAMPLES', absent):
            text, record, notes = review.build(mock.Mock(source_root=None, check=True))
        self.assertEqual(text, review.RUNTIME.read_text(encoding='utf-8'))
        self.assertEqual(record, self.record)
        self.assertTrue(any('exav-0.4 sample absent' in n for n in notes))

    def test_profiles_adapters_and_root_types(self):
        self.assertEqual([p['id'] for p in self.runtime['profiles']], ['exav-0.4', 'exav-0.6', 'exav-2.1.1.12'])
        profiles = {p['id']: p for p in self.record['profiles']}
        # 13 reviewed in P10-03, plus SearchPlan (P10-07a FIXTURE-F03: finalPrice Int32 in 0.4, Int64 in stable).
        self.assertEqual(len(profiles['exav-0.4']['signatureTypes']), 14)
        self.assertEqual(profiles['exav-0.6']['signatureTypes'],
                         ['freetrain.finance.stock.Economy', 'freetrain.world.rail.Train', 'freetrain.world.terrain.MountainVoxel'])
        self.assertEqual(set(self.runtime['adapterRules']), set(review.ADAPTER_RULES))
        self.assertEqual(len(self.runtime['rootTypes']['otherObjectsValues']), 8)
        self.assertEqual(set(self.runtime['enums']), set(review.ENUMS))
        self.assertEqual(self.runtime['enums']['freetrain.world.rail.Train+State']['underlying'], 2)
        derived = [n for n, e in self.runtime['layouts'].items() if any(v['evidence'] == 'source-derived' for v in e['variants'])]
        self.assertEqual(sorted(derived), sorted(review.SOURCE_DERIVED))

    def test_compact_dump_round_trips(self):
        value = copy.deepcopy(self.runtime['layouts']['freetrain.world.rail.Station'])
        self.assertEqual(json.loads(review.dump(value)), value)
        self.assertIn('["type", "class", "freetrain.framework.plugin.Contribution+ReferenceImpl"]', review.dump(value))


if __name__ == '__main__':
    unittest.main()
