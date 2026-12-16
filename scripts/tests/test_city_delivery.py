"""P7-33 delivery closure must reject silent city content/art/locale drift."""
import copy
import importlib.util
from pathlib import Path
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('city_delivery', Path(__file__).resolve().parents[1] / 'reconcile-city-delivery.py')
delivery = importlib.util.module_from_spec(spec)
spec.loader.exec_module(delivery)
READ = delivery.read
CACHE = {}


def cached(path):
    if path not in CACHE:
        CACHE[path] = READ(path)
    return copy.deepcopy(CACHE[path])


class CityDeliveryTests(unittest.TestCase):
    def setUp(self):
        self.catalog = cached('src/FreeTrain.Online.Content/bundled-v2.json')
        self.profile = cached('web/src/generated/city-profile.json')
        self.en = cached('web/src/locales/en/app.json')
        self.ja = cached('web/src/locales/ja/app.json')
        self.overrides = {}

    def read(self, path):
        return copy.deepcopy(self.overrides[path]) if path in self.overrides else cached(path)

    def reconcile(self):
        with mock.patch.object(delivery, 'read', self.read):
            return delivery.reconcile(self.catalog, self.profile, self.en, self.ja)

    def override(self, path):
        self.overrides[path] = cached(path)
        return self.overrides[path]

    def test_current_evidence(self):
        self.assertEqual(self.reconcile(), cached('doc/parity/city-delivery.json'))

    def test_missing_registration_for_each_family(self):
        for group, index in (('structures', 0), ('structures', 70), ('structures', 125), ('ground', 30), ('roads', 1)):
            with self.subTest(group=group):
                self.setUp()
                self.profile[group].pop(index)
                with self.assertRaisesRegex(AssertionError, 'Unbound city contribution'):
                    self.reconcile()

    def test_missing_alpha_in_each_drawn_family(self):
        handlers = ('fixed-3d', 'variable-height', 'half-voxel', 'forest', 'fence', 'land-0d', 'road', 'rice', 'vinyl', 'creek')
        for handler in handlers:
            with self.subTest(handler=handler):
                self.setUp()
                used = {s['reference']['recipeId'] for s in self.profile['structures']} | \
                       {g['reference']['recipeId'] for g in self.profile['ground']} | {r['recipeId'] for r in self.profile['roads']}
                recipe = next(r for r in self.catalog['renderRecipes'] if r['handler'] == handler and r['id'] in used and
                              any(f['status'] == 'ready' for f in r.get('frames') or []))
                next(f for f in recipe['frames'] if f['status'] == 'ready')['masks'].pop('winter/night')
                with self.assertRaisesRegex(AssertionError, 'alpha'):
                    self.reconcile()

    def test_uncorrected_invalid_crop_is_fallback_art(self):
        for name in ('variable-city-art', 'static-ground-art'):
            with self.subTest(name=name):
                self.setUp()
                self.override(f'web/src/generated/{name}.json')['frames'].pop(0)
                with self.assertRaisesRegex(AssertionError, 'Fallback/missing art'):
                    self.reconcile()

    def test_correction_provenance_is_required(self):
        self.override('web/src/generated/variable-city-art.json')['frames'][0]['originalRectangle'][0] += 1
        with self.assertRaisesRegex(AssertionError, 'provenance'):
            self.reconcile()

    def test_missing_bilingual_feature_labels(self):
        for key in ('fenceShrubsBrick', 'treeGinkgo', 'forestMountain', 'roadSyoseiDescription', 'groundVinylY', 'cityHalfColor',
                    'landCredit', 'cityManualOnly'):
            with self.subTest(key=key):
                self.setUp()
                del self.ja[key]
                with self.assertRaisesRegex(AssertionError, 'bilingual'):
                    self.reconcile()

    def test_feature_label_table_drift(self):
        with mock.patch.object(delivery, 'text', lambda p: delivery.Path(delivery.ROOT / p).read_text(encoding='utf-8')
                               .replace("'8d':'fenceShrubsBrick',", '') if p.endswith('fence-edit.ts') else
                               (delivery.ROOT / p).read_text(encoding='utf-8')):
            with self.assertRaisesRegex(AssertionError, 'label map'):
                self.reconcile()

    def test_missing_reviewed_structure_text(self):
        english = self.override('content/localization/exav-stable-bundled/en.json')['entries']
        key = 'org.kohsuke.freetrain.structure.c477/{BC43CE38-601A-42c7-992A-6049CCD29B94}/name'
        english[key]['status'] = 'pending'
        with self.assertRaisesRegex(AssertionError, 'EN catalog text|Reviewed city wording'):
            self.reconcile()

    def test_missing_plugin_attribution(self):
        self.override('content/localization/exav-stable-bundled/plugin-en.json')['entries'].pop('org.kohsuke.freetrain.land.forest')
        with self.assertRaisesRegex(AssertionError, 'plugin attribution'):
            self.reconcile()

    def test_road_extension_instances_need_review(self):
        self.profile['roadExtensions'][0]['definitions'].append({'packId': 'x', 'contributionId': 'y', 'recipeId': 'z'})
        with self.assertRaisesRegex(AssertionError, 'Road extension'):
            self.reconcile()

    def test_desktop_resource_never_distributed(self):
        self.catalog['assets'].append({'path': 'trunk/core/controllers/land/LandController.resx', 'sourceSha256': 'x', 'status': 'x'})
        with self.assertRaisesRegex(AssertionError, 'Desktop resource'):
            self.reconcile()

    def test_complete_closure_counts(self):
        result = self.reconcile()
        counts = tuple(len(result[k]) for k in ('operations', 'contributions', 'geometryRecipes', 'actions', 'decisions',
                                                'dependencies', 'followUps', 'scenarios', 'acceptanceCompanions', 'resources',
                                                'sourceTexts', 'catalogTexts'))
        # P8-17: the stadium structure adds one geometry recipe and one runtime-bound declaration.
        self.assertEqual(counts, (16, 209, 201, 215, 26, 4, 4, 10, 7, 194, 776, 324))
        # STRETCH-ROAD-CARS: the DummyCar menu becomes runtime-bound.
        self.assertEqual(sum(x['delivery'] == 'runtime-bound' for x in result['contributions']), 200)
        self.assertEqual(sum(x['corrected'] for x in result['geometryRecipes']), 18)
        for row in result['actions']:
            self.assertIn(row['operation'], result['bindings'])


if __name__ == '__main__':
    unittest.main()
