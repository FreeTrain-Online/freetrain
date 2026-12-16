"""P9-18 delivery closure must reject unbound actions, rows, texts, options, sounds and manual drift."""
import copy
import importlib.util
import json
from pathlib import Path
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('p9_delivery', Path(__file__).resolve().parents[1] / 'reconcile-p9-delivery.py')
delivery = importlib.util.module_from_spec(spec)
spec.loader.exec_module(delivery)
READ, TEXT, EXISTS, SHA = delivery.read, delivery.text, delivery.exists, delivery.sha
CACHE = {}


def cached(path):
    if path not in CACHE:
        CACHE[path] = READ(path)
    return copy.deepcopy(CACHE[path])


class P9DeliveryTests(unittest.TestCase):
    def setUp(self):
        self.overrides = {}
        self.texts = {}
        self.missing = set()
        self.hashes = {}

    def read(self, path):
        return copy.deepcopy(self.overrides[path]) if path in self.overrides else cached(path)

    def text(self, path):
        return self.texts[str(path)] if str(path) in self.texts else TEXT(path)

    def exists(self, path):
        return path not in self.missing and EXISTS(path)

    def sha(self, path):
        return self.hashes.get(path) or SHA(path)

    def reconcile(self):
        with mock.patch.object(delivery, 'read', self.read), mock.patch.object(delivery, 'text', self.text), \
                mock.patch.object(delivery, 'exists', self.exists), mock.patch.object(delivery, 'sha', self.sha):
            return delivery.reconcile()

    def override(self, path):
        self.overrides[path] = cached(path)
        return self.overrides[path]

    def replace_text(self, path, old, new):
        source = TEXT(path)
        self.assertEqual(source.count(old), 1, old)
        self.texts[path] = source.replace(old, new)

    def test_record_is_current(self):
        self.assertEqual(delivery.render(self.reconcile()), delivery.OUTPUT.read_text(encoding='utf-8'))

    def test_every_p9_action_bound(self):
        record = self.reconcile()
        self.assertEqual(record['actions']['p9'], 336)
        self.assertEqual(sum(record['actions']['boundBySlice'].values()), 336)
        self.assertEqual(record['actions']['p9'] + sum(record['actions']['earlierOrDecided'].values()), 1406)

    def test_unbound_action(self):
        record = self.override(delivery.DELIVERY)
        record['slices']['P9-09']['actions'].pop()
        with self.assertRaisesRegex(AssertionError, 'Unbound P9 action'):
            self.reconcile()

    def test_action_bound_twice(self):
        record = self.override(delivery.DELIVERY)
        record['slices']['P9-14']['actions'].append(copy.deepcopy(record['slices']['P9-03']['actions'][0]))
        with self.assertRaisesRegex(AssertionError, 'Action bound twice'):
            self.reconcile()

    def test_residue_bound_outside_its_step(self):
        record = self.override(delivery.DELIVERY)
        moved = record['slices']['P9-04']['actions'].pop()
        record['slices']['P9-05']['actions'].append(moved)
        with self.assertRaisesRegex(AssertionError, 'bound outside its step'):
            self.reconcile()

    def test_unresolved_action_evidence(self):
        self.missing.add('doc/parity/train-review.json')
        with self.assertRaisesRegex(AssertionError, 'Unresolved action evidence: train-review'):
            self.reconcile()

    def test_row_left_to_a_p9_step(self):
        record = self.override(delivery.DELIVERY)
        row = next(r for r in record['slices']['P9-14']['rows'] if r['id'] == 'MAN-A15')
        row['remaining'] = ['P9-19']
        with self.assertRaisesRegex(AssertionError, 'still waits on a P9 step: P9-19'):
            self.reconcile()

    def test_help_row_without_binding(self):
        with mock.patch.dict(delivery.LATE_ROWS, {'MAN-E16': {}}):
            with self.assertRaisesRegex(AssertionError, 'no P9-18 binding: MAN-E16'):
                self.reconcile()

    def test_help_section_removed(self):
        self.replace_text(delivery.CONTENT, "{ id: 'diagnose', title: '列車が停車しないとき'", "{ id: 'diagnosis', title: '列車が停車しないとき'")
        with self.assertRaisesRegex(AssertionError, 'sections differ between EN and JA: stations'):
            self.reconcile()

    def test_deep_link_to_unknown_section(self):
        self.replace_text(delivery.DEEP_LINKS, "'saves.html#roles'", "'saves.html#session'")
        with self.assertRaisesRegex(AssertionError, 'unknown manual section: saves#session'):
            self.reconcile()

    def test_manual_page_missing(self):
        self.missing.add('web/manual/ja/city.html')
        with self.assertRaisesRegex(AssertionError, 'Manual page missing: ja/city'):
            self.reconcile()

    def test_manual_build_pages_drift(self):
        self.replace_text('web/manual/vite.config.ts', "'saves', 'troubleshooting'", "'saves'")
        with self.assertRaisesRegex(AssertionError, 'entry points differ'):
            self.reconcile()

    def test_bus_explanation_required(self):
        self.replace_text(delivery.CONTENT, '「バス」の区分', '道路の区分')
        with self.assertRaisesRegex(AssertionError, 'does not explain bus in ja city#reports'):
            self.reconcile()

    def test_glossary_promise_without_manual_binding(self):
        glossary = self.override(delivery.GLOSSARY)
        glossary['terms'][0]['decision'] += ' The manual explains it.'
        with self.assertRaisesRegex(AssertionError, 'promise a manual explanation'):
            self.reconcile()

    def test_unclassified_residue_text(self):
        overlay = self.override(delivery.OVERLAY)
        overlay['texts'].pop()
        with self.assertRaisesRegex(AssertionError, 'does not classify exactly the residue texts: 1 missing'):
            self.reconcile()

    def test_presentation_key_missing(self):
        english = self.override(delivery.EN)
        del english['emptyWorldHelp']
        with self.assertRaisesRegex(AssertionError, 'missing EN/JA message: emptyWorldHelp'):
            self.reconcile()

    def test_local_option_without_storage(self):
        record = self.override(delivery.DELIVERY)
        record['slices']['P9-14']['storage'] = [s for s in record['slices']['P9-14']['storage'] if s['key'] != 'freetrain-online.sound.v1']
        with self.assertRaisesRegex(AssertionError, 'without an inventoried storage key: enableSoundEffect'):
            self.reconcile()

    def test_served_sound_differs(self):
        self.hashes['web/public/assets/effects/train.wav'] = '0' * 64
        with self.assertRaisesRegex(AssertionError, 'Served effect differs from its source: train'):
            self.reconcile()

    def test_open_owner_question(self):
        review = self.override(delivery.REVIEW)
        review['ownerQuestions'][0]['status'] = 'open'
        with self.assertRaisesRegex(AssertionError, 'Owner question open'):
            self.reconcile()

    def test_image_must_not_ship_manual(self):
        self.replace_text('deploy/Dockerfile', 'COPY --from=frontend /source/web/dist/ wwwroot/',
                          'COPY --from=frontend /source/web/dist/ wwwroot/\nCOPY --from=frontend /source/web/manual/dist/ wwwroot/manual/')
        with self.assertRaisesRegex(AssertionError, 'Image copies the manual artifact'):
            self.reconcile()

    def test_witness_missing(self):
        self.missing.add('web/tests/browser/workflow-lifecycle.spec.ts')
        with self.assertRaisesRegex(AssertionError, 'P9-17 witness missing'):
            self.reconcile()

    def test_every_open_item_has_an_owner(self):
        record = self.reconcile()
        self.assertTrue(all(item['owner'] for item in record['openItems']))
        self.assertTrue(all(r['status'] in ('closed', 'closed-for-P9') for r in record['rows']['residue']))

    def test_menu_icon_needs_owner_approval(self):
        delivery_record = cached(delivery.DELIVERY)
        delivery_record['slices']['P9-03']['icons'][0]['ownerReview'] = 'requested'
        self.overrides[delivery.DELIVERY] = delivery_record
        with self.assertRaisesRegex(AssertionError, 'Menu icon look not approved'):
            self.reconcile()

    def test_p9_19_items_closed_with_a_resolution(self):
        record = self.reconcile()
        self.assertFalse(any('P9-19' in item['owner'] for item in record['openItems']))
        self.assertEqual(len(record['closedByP9_19']), 5)
        self.assertTrue(all(item['resolution'] for item in record['closedByP9_19']))


if __name__ == '__main__':
    unittest.main()
