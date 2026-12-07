"""P9-02 oracle and evidence-integrity regressions, not workflow runtime tests."""
import ast
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('workflow_fixtures', ROOT / 'scripts/workflow-fixtures.py')
wf = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(wf)


class WorkflowFixtureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.fixture = json.loads(wf.FIXTURES.read_text())

    def setUp(self):
        self.doc = deepcopy(self.fixture)
        self.matrix = wf.MATRIX_SHA256

    def tearDown(self):
        wf.MATRIX_SHA256 = self.matrix

    def validate(self, matrix=True):
        # Re-sign the outer checksum (and optionally the reviewed matrix) to test semantics beyond it.
        if not matrix:
            wf.MATRIX_SHA256 = wf.digest(wf.matrix(self.doc))
        self.doc['sha256'] = wf.digest({k: v for k, v in self.doc.items() if k != 'sha256'})
        return wf.validate(self.doc)

    def case(self, family, cid):
        return next(c for c in self.doc['groups'][family]['cases'] if c['id'] == cid)

    def excerpt(self, eid):
        return next(e for e in self.doc['sourceExcerpts'] if e['id'] == eid)

    def edit_excerpt(self, eid, old, new):
        e = self.excerpt(eid)
        hits = [k for k, line in enumerate(e['lines']) if old in line]
        self.assertTrue(hits, old)
        e['lines'][hits[0]] = e['lines'][hits[0]].replace(old, new)

    def assertRejects(self, message, matrix=True):
        with self.assertRaisesRegex(ValueError, message):
            self.validate(matrix)

    def test_committed_fixtures_validate(self):
        result = wf.validate(deepcopy(self.fixture))
        self.assertEqual((result['cases'], result['families'], result['openOwnerQuestions']), (141, 12, 0))
        self.assertFalse(result['runtimeAcceptance'])

    def test_outer_digest_and_matrix_are_pinned(self):
        self.doc['groups']['clockMenu']['acceptance'] += ' '
        with self.assertRaisesRegex(ValueError, 'Fixture digest drift'):
            wf.validate(self.doc)
        self.assertRejects('Reviewed input/mapping matrix drift')

    def test_literal_expectation_is_checked(self):
        self.case('clockMenu', 'clock-fast')['expected']['source']['intervalMs'] = 60
        self.assertRejects('Expectation mismatch: clockMenu/clock-fast')

    def test_clock_interval_is_parsed_from_source(self):
        self.edit_excerpt('clock.handler', 'timer.Interval=50;', 'timer.Interval=60;')
        self.assertRejects('Expectation mismatch: clockMenu/clock-fast', matrix=False)

    def test_fast_predicate_is_evaluated_from_source(self):
        self.edit_excerpt('clock.handler', 'if((i%60*24)==0)', 'if((i%(60*24))==0)')
        self.assertRejects('Expectation mismatch: fastMode/fast-61-iterations', matrix=False)

    def test_day_bounds_and_repaint_minutes_are_parsed(self):
        self.edit_excerpt('time.fields', '6<=h && h<18', '7<=h && h<18')
        self.assertRejects('Expectation mismatch: appearanceState/align-0600', matrix=False)

    def test_repeat_limits_are_parsed(self):
        self.edit_excerpt('construction.sound', '"construction.wav"),5,200)', '"construction.wav"),3,200)')
        self.assertRejects('Expectation mismatch: repeatableEffects/construction-burst', matrix=False)

    def test_drag_margin_is_parsed(self):
        self.edit_excerpt('map.size', 'Math.Max(value.X-16,0)', 'Math.Max(value.X-0,0)')
        self.assertRejects('Scroll margin asymmetry', matrix=False)

    def test_menu_text_is_parsed_from_designer(self):
        self.edit_excerpt('designer', '"終了(&Q)"', '"終了(&X)"')
        self.assertRejects('Expectation mismatch: menus/', matrix=False)

    def test_plugin_insert_index_drives_admissible_orders(self):
        self.edit_excerpt('menu:plugins/org.kohsuke.freetrain.rail.signal/src/MenuContributionImpl.cs',
                          'MenuItems.Add(5,item)', 'MenuItems.Add(6,item)')
        self.assertRejects('Expectation mismatch: menus/', matrix=False)

    def test_source_result_carries_no_adaptation(self):
        c = self.case('statusClock', 'status-start')
        c['expected']['adapted'] = deepcopy(c['expected']['source'])
        self.assertRejects('Classification/output shape drift')

    def test_plan_adaptation_requires_decision(self):
        self.case('clockMenu', 'clock-fastest').pop('decisions')
        self.assertRejects('Plan adaptation without decision', matrix=False)

    def test_unknown_decision_is_rejected(self):
        self.case('clockMenu', 'clock-fastest')['decisions'] = ['P9-D999']
        self.assertRejects('Unbound case reference', matrix=False)

    def test_findings_are_reciprocal(self):
        self.doc['findings'][0]['fixtures'] = []
        self.assertRejects('Nonreciprocal finding', matrix=False)

    def test_answered_owner_question_needs_answer_and_decision(self):
        self.doc['ownerQuestions'][0].pop('answer')
        self.assertRejects('Unbound owner question', matrix=False)
        self.doc['ownerQuestions'][0].update(answer='A', decision='P9-D999')
        self.assertRejects('Unbound owner question', matrix=False)

    def test_framework_basis_is_pinned(self):
        self.doc['framework'][0]['value'] = 50
        self.assertRejects('Framework basis drift', matrix=False)

    def test_sources_bind_to_the_ledger(self):
        self.doc['sources'][0]['sha256'] = '0' * 64
        self.assertRejects('Source binding drift', matrix=False)

    def test_step_coverage_count_is_checked(self):
        self.doc['stepCoverage'][0]['actions'] += 1
        self.assertRejects('Step coverage drift', matrix=False)

    def test_p9_02_row_needs_coverage(self):
        self.doc['rowCoverage'] = [r for r in self.doc['rowCoverage'] if r['row'] != 'DEV-A04']
        self.assertRejects('P9-02 row without coverage', matrix=False)

    def test_every_p9_02_decision_has_a_fixture(self):
        for g in self.doc['groups'].values():
            for c in g['cases']:
                if 'P9-D016' in c.get('decisions', []):
                    c['decisions'].remove('P9-D016')
        self.assertRejects('P9-02 decision without a fixture', matrix=False)

    def test_option_owner_follows_p9_01_control_binding(self):
        self.case('options', 'opt-hide-trees')['owner'] = 'P9-14'
        self.assertRejects('Option owner drift', matrix=False)

    def test_whole_tree_record_is_pinned(self):
        self.doc['wholeTreeClaims']['shortcuts'] = []
        self.assertRejects('Whole-tree claim record drift', matrix=False)

    def test_oracle_imports_only_the_standard_library(self):
        tree = ast.parse((ROOT / 'scripts/workflow-fixtures.py').read_text())
        modules = {a.name.split('.')[0] for n in ast.walk(tree) if isinstance(n, ast.Import) for a in n.names}
        modules |= {n.module.split('.')[0] for n in ast.walk(tree) if isinstance(n, ast.ImportFrom)}
        self.assertLessEqual(modules, {'argparse', 'collections', 'copy', 'fractions', 'functools', 'hashlib', 'itertools',
                                       'json', 'math', 'pathlib', 're', 'subprocess'})


if __name__ == '__main__':
    unittest.main()
