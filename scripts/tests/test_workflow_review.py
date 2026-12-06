"""P9-01 workflow contract coverage/corruption tests, not runtime acceptance."""
import copy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('review_workflows', ROOT / 'scripts/review-workflows.py')
workflows = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(workflows)


class WorkflowReviewTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.base = workflows.read(workflows.RULES)
        cls.review = workflows.build(rules=cls.base)

    def setUp(self):
        self.rules = copy.deepcopy(self.base)

    def build(self):
        return workflows.build(rules=self.rules)

    def rule(self, **match):
        return next(r for r in self.rules['actionRules'] if r['match'] == match)

    def test_committed_record_is_reproducible(self):
        committed = (workflows.PARITY / workflows.OUTPUT).read_text()
        self.assertEqual(workflows.render(self.review), committed)

    def test_denominators(self):
        counts = self.review['counts']
        self.assertEqual((counts['actions'], counts['workflows'], counts['routes'], counts['exavFindings']),
                         (1406, 87, 46, 15))
        self.assertEqual((counts['rows'], counts['texts']), (145, 3671))
        self.assertEqual(sum(counts['actionDispositions'].values()), 1406)
        self.assertEqual(len({a['id'] for a in self.review['actions']}), 1406)

    def test_every_in_scope_action_has_an_owner_or_step(self):
        for action in self.review['actions']:
            if action['disposition'] in ('p9-residue', 'p9-closure', 'adaptation'):
                self.assertIn(action['step'], self.review['steps'], action['id'])
            elif action['disposition'] in ('delivered', 'infrastructure'):
                self.assertTrue(action['owner'], action['id'])
            self.assertTrue(action.get('basis'), action['id'])

    def test_p9_overlay_rows_are_never_silently_delivered(self):
        options = [a for a in self.review['actions'] if a.get('owner') == 'P8-27 options boundary']
        self.assertEqual(len(options), 34)
        self.assertTrue(all(a['disposition'] == 'p9-closure' for a in options))
        self.rules['actionRules'].remove(self.rule(overlay='options-boundary'))
        with self.assertRaisesRegex(ValueError, 'Unassigned in-scope action'):
            self.build()

    def test_unassigned_and_dead_rules(self):
        self.rules['actionRules'].remove(self.rule(workflow='credits'))
        with self.assertRaisesRegex(ValueError, 'Unassigned in-scope action'):
            self.build()
        self.setUp()
        self.rules['actionRules'].append(dict(match=dict(workflow='no-such-workflow'), disposition='delivered',
                                              owner='x', destination='x', basis='x'))
        with self.assertRaisesRegex(ValueError, 'Rules that match nothing'):
            self.build()

    def test_delivered_rule_requires_the_owning_review(self):
        self.rule(workflow='rail')['review'] = 'economy'
        with self.assertRaisesRegex(ValueError, 'not in the economy review sources'):
            self.build()

    def test_step_dispositions(self):
        del self.rule(workflow='credits')['step']
        with self.assertRaisesRegex(ValueError, 'Step/disposition mismatch'):
            self.build()

    def test_manual_rows(self):
        del self.rules['manualRows']['MAN-W11']
        with self.assertRaisesRegex(ValueError, 'MAN/DEV assignment drift'):
            self.build()
        self.setUp()
        self.rules['manualRows']['MAN-D04'] = {'disposition': 'closed-by-slices'}
        with self.assertRaisesRegex(ValueError, 'Closed row without an owning record'):
            self.build()
        self.setUp()
        self.rules['manualRows']['MAN-A01'] = {'disposition': 'p9-residue'}
        with self.assertRaisesRegex(ValueError, 'Residue row without a step'):
            self.build()

    def test_decisions_and_owner_questions(self):
        self.rules['decisions'][0]['observations'] = ['P9-OBS-999']
        with self.assertRaisesRegex(ValueError, 'Unbound decision'):
            self.build()
        self.setUp()
        self.rules['ownerQuestions'][0]['answer'] = None
        with self.assertRaisesRegex(ValueError, 'Owner question drift'):
            self.build()

    def test_owner_decisions_recorded(self):
        decisions = {d['id']: d for d in self.review['decisions']}
        self.assertEqual(decisions['P9-D001']['authority'], 'OWNER-WEATHER-2026-12-06')
        self.assertEqual(decisions['P9-D002']['authority'], 'OWNER-MINIMAP-2026-12-06')
        self.assertEqual(decisions['P9-D003']['authority'], 'OWNER-APPEARANCE-2026-12-06')
        self.assertIn('8x', decisions['P9-D004']['disposition'])
        open_questions = [q['id'] for q in self.review['ownerQuestions'] if q['status'] != 'answered']
        self.assertEqual(open_questions, [])

    def test_text_candidates(self):
        texts = self.review['texts']
        self.assertEqual(sum(t['count'] for t in texts), 3671)
        residue = [t for t in texts if t['disposition'] == 'p9-residue']
        self.assertTrue(residue and all(t['step'] == 'P9-15' for t in residue))
        self.assertEqual(sum(t['count'] for t in texts if t['disposition'] == 'slice-reviewed'), 2408)

    def test_observations_are_pinned(self):
        for obs in self.review['observations']:
            for excerpt in obs['excerpts']:
                self.assertEqual(len(excerpt['sha256']), 64)
                self.assertEqual(len(excerpt['gitBlob']), 40)
        absence = {o['id']: o.get('absence') for o in self.review['observations']}
        self.assertEqual(absence['P9-OBS-002'],
                         ['previewMapWindowConstructed', 'previewFormConstructed', 'previewWorldBuilderReferences'])


if __name__ == '__main__':
    unittest.main()
