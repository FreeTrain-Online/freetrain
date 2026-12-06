"""P8-27 delivery closure must reject silent economy content, locale, data and registration drift."""
import copy
import importlib.util
from pathlib import Path
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('economy_delivery', Path(__file__).resolve().parents[1] / 'reconcile-economy-delivery.py')
delivery = importlib.util.module_from_spec(spec)
spec.loader.exec_module(delivery)
READ = delivery.read
TEXT = delivery.text
CACHE = {}
STOCK = delivery.CONTENT + 'stock-market-en.json'


def cached(path):
    if path not in CACHE:
        CACHE[path] = READ(path)
    return copy.deepcopy(CACHE[path])


class EconomyDeliveryTests(unittest.TestCase):
    def setUp(self):
        self.catalog = cached('src/FreeTrain.Online.Content/bundled-v2.json')
        self.en = cached('web/src/locales/en/app.json')
        self.ja = cached('web/src/locales/ja/app.json')
        self.overrides = {}
        self.texts = {}

    def read(self, path):
        return copy.deepcopy(self.overrides[path]) if path in self.overrides else cached(path)

    def text(self, path):
        return self.texts[path] if path in self.texts else TEXT(path)

    def reconcile(self):
        with mock.patch.object(delivery, 'read', self.read), mock.patch.object(delivery, 'text', self.text):
            return delivery.reconcile(self.catalog, self.en, self.ja)

    def override(self, path):
        self.overrides[path] = cached(path)
        return self.overrides[path]

    def test_current_evidence(self):
        self.assertEqual(self.reconcile(), cached('doc/parity/economy-delivery.json'))

    def test_unbound_contribution(self):
        review = self.override('doc/parity/economy-review.json')
        extra = copy.deepcopy(review['contributions'][0])
        extra['sourceContribution']['contributionId'] = '{00000000-0000-0000-0000-000000000000}'
        review['contributions'].append(extra)
        with self.assertRaisesRegex(AssertionError, 'Unbound economy contribution'):
            self.reconcile()

    def test_route_must_stay_runtime_closed(self):
        record = self.override('doc/parity/registered-contributions.json')
        next(r for r in record['routes'] if r['id'] == 'bank')['closure'] = 'owner-deferred'
        with self.assertRaisesRegex(AssertionError, 'not runtime-closed'):
            self.reconcile()

    def test_missing_bilingual_labels(self):
        for key in ('accountGenreSoccerTeam', 'bankbook', 'sharesHoldings', 'subsidiaryMarket', 'stadiumTask', 'accountSummary'):
            with self.subTest(key=key):
                self.setUp()
                del self.ja[key]
                with self.assertRaisesRegex(AssertionError, 'bilingual'):
                    self.reconcile()

    def test_missing_bilingual_panel_wording(self):
        for key in ('bankBorrow', 'sharesBuy', 'balanceSheet'):
            with self.subTest(key=key):
                self.setUp()
                self.en.pop(key, None)
                with self.assertRaisesRegex(AssertionError, 'bilingual|Missing'):
                    self.reconcile()

    def test_decision_missing_from_contract(self):
        for identity in ('ECON-D001', 'ECON-D033', 'ECON-D042', 'ECON-F006'):
            with self.subTest(identity=identity):
                self.setUp()
                self.texts['doc/web-parity-economy-contract.md'] = TEXT('doc/web-parity-economy-contract.md').replace(identity, 'ECON-X')
                with self.assertRaisesRegex(AssertionError, 'missing from the contract'):
                    self.reconcile()

    def test_stock_data_drift(self):
        self.catalog['stockMarket']['companies'].pop()
        with self.assertRaisesRegex(AssertionError, 'Stock data records drift'):
            self.reconcile()
        self.setUp()
        self.catalog['stockMarket']['businessTypes'].pop(0)
        with self.assertRaisesRegex(AssertionError, 'Stock data records drift'):
            self.reconcile()

    def test_inactive_sample_never_distributed(self):
        self.catalog['stockMarket']['dataFiles'].append({'path': 'trunk/plugins/x/sample.xml'})
        with self.assertRaisesRegex(AssertionError, 'sample.xml'):
            self.reconcile()

    def test_missing_clock_registration(self):
        for path in (delivery.SIM + 'EconomyScheduler.cs', delivery.SIM + 'BankCounter.cs', delivery.SIM + 'CityConstruction.cs'):
            with self.subTest(path=path):
                self.setUp()
                self.texts[path] = ''
                with self.assertRaisesRegex(AssertionError, 'no production registration'):
                    self.reconcile()

    def test_unreserved_random_stream(self):
        self.texts[delivery.SIM + 'RandomStreams.cs'] = TEXT(delivery.SIM + 'RandomStreams.cs').replace('"stock-tables"', '"x"')
        with self.assertRaisesRegex(AssertionError, 'not reserved'):
            self.reconcile()

    def test_stream_closure(self):
        self.override('doc/parity/economy-review.json')['streams'].pop()
        with self.assertRaisesRegex(AssertionError, 'Stream closure'):
            self.reconcile()

    def test_callback_closure(self):
        self.override('doc/parity/economy-review.json')['callbacks'].pop()
        with self.assertRaisesRegex(AssertionError, 'Callback closure'):
            self.reconcile()

    def test_desktop_resource_never_distributed(self):
        review = cached('doc/parity/economy-review.json')
        resx = next(r['path'] for r in review['resources'] if r['path'].endswith('.resx'))
        self.catalog['assets'].append({'path': 'trunk/' + resx, 'sourceSha256': 'x', 'status': 'x'})
        with self.assertRaisesRegex(AssertionError, 'Desktop resource'):
            self.reconcile()

    def test_converted_asset_hash_drift(self):
        asset = next(a for a in self.catalog['assets'] if a['path'].endswith('soccerStadium/stadium.bmp'))
        asset['sourceSha256'] = '0' * 64
        with self.assertRaisesRegex(AssertionError, 'Resource hash drift'):
            self.reconcile()

    def test_missing_reviewed_stock_text(self):
        entries = self.override(STOCK)['entries']
        entries['company/1801/name']['text'] = ' '
        with self.assertRaisesRegex(AssertionError, 'Missing reviewed EN stock text'):
            self.reconcile()

    def test_stock_text_source_drift(self):
        self.override(STOCK)['entries']['business/010/name']['originalTextSha256'] = '0' * 64
        with self.assertRaisesRegex(AssertionError, 'source drift'):
            self.reconcile()

    def test_missing_plugin_attribution(self):
        self.override(delivery.CONTENT + 'plugin-en.json')['entries'].pop('jp.co.tripod.chiname.financial.bank')
        with self.assertRaisesRegex(AssertionError, 'plugin attribution'):
            self.reconcile()

    def test_uncorrected_stadium_art_or_missing_sheet(self):
        city = self.override('doc/parity/city-delivery.json')
        next(r for r in city['geometryRecipes'] if r['id'] == delivery.STADIUM_RECIPE)['ready'] = 0
        with self.assertRaisesRegex(AssertionError, 'Stadium art'):
            self.reconcile()
        self.setUp()
        asset = next(a for a in self.catalog['assets'] if a['path'].endswith('soccerStadium/stadium_n.bmp'))
        asset['status'] = 'raw'
        with self.assertRaisesRegex(AssertionError, 'Stadium sheet'):
            self.reconcile()

    def test_menu_icon_must_stay_assigned(self):
        asset = next(a for a in self.catalog['assets'] if a['path'].endswith('SEC_icon.bmp'))
        asset['status'] = 'raw'
        with self.assertRaisesRegex(AssertionError, 'Menu icon'):
            self.reconcile()

    def test_missing_witness_file(self):
        with mock.patch.dict(delivery.BINDINGS, {'bank': delivery.BINDINGS['bank'] + ['tests/none.cs']}):
            with self.assertRaisesRegex(AssertionError, 'Missing witness binding'):
                self.reconcile()

    def test_operation_closure(self):
        self.override('doc/parity/economy-review.json')['operations'].pop()
        with self.assertRaisesRegex(AssertionError, 'Operation closure'):
            self.reconcile()

    def test_scenario_closure(self):
        self.override('doc/parity/economy-review.json')['scenarioBindings'].pop()
        with self.assertRaisesRegex(AssertionError, 'Scenario closure'):
            self.reconcile()

    def test_complete_closure_counts(self):
        result = self.reconcile()
        counts = tuple(len(result[k]) for k in ('operations', 'contributions', 'actions', 'decisions', 'dependencies', 'followUps',
                                                'dataRecords', 'callbacks', 'streams', 'sourceBookings', 'existingBookingCallers',
                                                'scenarios', 'differenceBindings', 'resources', 'sourceTexts', 'catalogTexts'))
        self.assertEqual(counts, (10, 13, 325, 43, 5, 5, 122, 15, 6, 13, 17, 5, 2, 24, 898, 141))
        for row in result['actions']:
            self.assertIn(row['operation'], result['bindings'])
        self.assertEqual({r['delivery'] for r in result['contributions']}, {'runtime-bound'})


class PreparationDistributionTests(unittest.TestCase):
    """The clean image runs bundled and optional preparation from copied scripts only (found in P8-27:
    content_stock_market.py, imported since P8-13, was missing from the image and the server project)."""
    PREPARATION = ('prepare-bundled-content.py', 'prepare-optional-content.py')

    def imported(self):
        import re
        found = set()
        for name in self.PREPARATION:
            body = TEXT('scripts/' + name)
            found |= {m for m in re.findall(r'^\s*(?:from|import)\s+(content_\w+)', body, re.M)}
        return found | {'prepare-bundled-content', 'prepare-optional-content'}

    def test_dockerfile_copies_every_imported_script_in_both_stages(self):
        dockerfile = TEXT('deploy/Dockerfile')
        copies = [l for l in dockerfile.splitlines() if l.startswith('COPY scripts/prepare-')]
        self.assertEqual(len(copies), 2)
        for line in copies:
            for module in self.imported() - {'prepare-optional-content'} if 'optional' not in line else self.imported():
                self.assertIn('scripts/' + module + '.py', line, module)

    def test_server_project_publishes_every_imported_script(self):
        project = TEXT('src/FreeTrain.Online.Server/FreeTrain.Online.Server.csproj')
        for module in self.imported():
            self.assertIn('../../scripts/' + module + '.py', project, module)


if __name__ == '__main__':
    unittest.main()
