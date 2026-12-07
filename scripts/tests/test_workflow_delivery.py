"""P9-03 workflow delivery must reject unbound actions, order drift and fixture drift."""
import copy
import importlib.util
from pathlib import Path
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('workflow_delivery', Path(__file__).resolve().parents[1] / 'reconcile-workflow-delivery.py')
delivery = importlib.util.module_from_spec(spec)
spec.loader.exec_module(delivery)
READ = delivery.read
CACHE = {}


def cached(path):
    if path not in CACHE:
        CACHE[path] = READ(path)
    return copy.deepcopy(CACHE[path])


class WorkflowDeliveryTests(unittest.TestCase):
    def setUp(self):
        self.overrides = {}

    def read(self, path):
        return copy.deepcopy(self.overrides[path]) if path in self.overrides else cached(path)

    def build(self, **patches):
        with mock.patch.object(delivery, 'read', self.read), mock.patch.multiple(delivery, **patches) if patches else mock.patch.object(delivery, 'ROOT', delivery.ROOT):
            return delivery.build()

    def menus(self, mutate):
        fixtures = cached(delivery.FIXTURES)
        mutate({c['id']: c for c in fixtures['groups']['menus']['cases']})
        self.overrides[delivery.FIXTURES] = fixtures

    def test_record_is_current(self):
        record = self.build()
        slice_ = record['slices']['P9-03']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['adaptation']), (87, 9))
        self.assertEqual(len(slice_['actions']), 96)
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 96)

    def test_unbound_action_is_rejected(self):
        rules = [r for r in delivery.RULES if r[1] != 'quit']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-03 action.*menuQuit'):
            self.build(RULES=rules)

    def test_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(RULES=delivery.RULES + [(r'^nothing$', 'quit')])

    def test_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-03']['residueActions'] = 86
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'denominators changed'):
            self.build()

    def test_rail_order_outside_admissible_choice_is_rejected(self):
        order = copy.deepcopy(delivery.MENU_ORDER)
        rail = order['rail']
        rail[-1], rail[-2] = rail[-2], rail[-1]
        with self.assertRaisesRegex(ValueError, 'Rail order'):
            self.build(MENU_ORDER=order)

    def test_view_order_drift_is_rejected(self):
        order = copy.deepcopy(delivery.MENU_ORDER)
        order['view'][0], order['view'][1] = order['view'][1], order['view'][0]
        with self.assertRaisesRegex(ValueError, 'View order'):
            self.build(MENU_ORDER=order)

    def test_relocated_item_in_two_menus_is_rejected(self):
        order = copy.deepcopy(delivery.MENU_ORDER)
        order['view'].insert(9, 'core/world/development/DevelopConfigurePlugin.cs')
        with self.assertRaisesRegex(ValueError, 'Relocated item not exactly once'):
            self.build(MENU_ORDER=order)

    def test_undispositioned_source_item_is_rejected(self):
        not_shown = dict(delivery.NOT_SHOWN)
        del not_shown['menuItem_About']
        with self.assertRaisesRegex(ValueError, 'neither shown nor dispositioned: menuItem_About'):
            self.build(NOT_SHOWN=not_shown)

    def test_unknown_menu_source_is_rejected(self):
        order = copy.deepcopy(delivery.MENU_ORDER)
        order['settings'].append('menuItem_missing')
        with self.assertRaisesRegex(ValueError, 'not in the P9-02 fixtures: menuItem_missing'):
            self.build(MENU_ORDER=order)

    def test_changed_fixture_text_breaks_toolbar_equivalence(self):
        def mutate(cases):
            for pair in cases['equivalence']['expected']['source']['pairs']:
                if pair['toolbar'] == 'tbSlope':
                    pair['menu'] = ['鉄道(&R)', '線路工事(&R)...']
        self.menus(mutate)
        with self.assertRaisesRegex(ValueError, 'Toolbar menu equivalent differs.*tbSlope'):
            self.build()

    def test_new_fixture_shortcut_is_rejected(self):
        self.menus(lambda cases: cases['shortcuts']['expected']['source']['shortcuts'].append({'keys': 'CtrlS', 'item': 'MenuItem_File_Save'}))
        with self.assertRaisesRegex(ValueError, 'Fixture shortcuts changed'):
            self.build()

    def test_missing_witness_is_rejected(self):
        destinations = dict(delivery.DESTINATIONS)
        destinations['quit'] = (destinations['quit'][0], ['web/tests/browser/missing.spec.ts'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for quit'):
            self.build(DESTINATIONS=destinations)


if __name__ == '__main__':
    unittest.main()
