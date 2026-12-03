"""P8-01 evidence corruption/coverage tests, not economy runtime acceptance."""
import importlib.util
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_review', ROOT / 'scripts/review-economy.py')
economy = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(economy)


class EconomyReviewTests(unittest.TestCase):
    def setUp(self):
        self.review = economy.read('economy-review.json')
        self.locale = economy.read('economy-localization-review.json')

    def validate(self):
        # Re-sign mutations so tests exercise semantic completeness, not just hashing.
        for doc in (self.review, self.locale):
            doc['reviewSha256'] = economy.digest({k: v for k, v in doc.items() if k != 'reviewSha256'})
        return economy.validate(self.review, self.locale)

    def decision(self, id):
        return next(r for r in self.review['decisions'] if r['id'] == id)

    def test_checked_contract(self):
        result = self.validate()
        self.assertEqual((result['contributions'], result['controls'], result['decisions'], result['corrections']),
                         (13, 325, 32, 8))
        self.assertEqual((result['sources'], result['dataRecords'], result['streams'], result['callbacks']),
                         (79, 122, 6, 15))

    def test_source_and_declaration_denominators(self):
        self.review['sourceReviews'].pop()
        with self.assertRaisesRegex(ValueError, 'Source denominator drift'):
            self.validate()
        self.setUp()
        self.review['contributions'].pop()
        with self.assertRaisesRegex(ValueError, 'Contribution denominator'):
            self.validate()
        self.setUp()
        self.review['actions'].pop()
        with self.assertRaisesRegex(ValueError, 'Control/action denominator'):
            self.validate()

    def test_quirk_cannot_become_a_correction(self):
        row = self.decision('ECON-D018')  # ungated stock trading is a deliberate retain
        row['status'] = 'owner-directed-correction'
        row['exavDiscrepancy'] = 'guess'
        row['codeComment'] = 'ExAV guess'
        with self.assertRaisesRegex(ValueError, 'Source quirk silently reclassified'):
            self.validate()

    def test_correction_requires_discrepancy_and_code_comment(self):
        del self.decision('ECON-D012')['codeComment']
        with self.assertRaisesRegex(ValueError, 'Correction without recorded ExAV discrepancy/code comment'):
            self.validate()
        self.setUp()
        self.decision('ECON-D001')['exavDiscrepancy'] = 'not a correction'
        with self.assertRaisesRegex(ValueError, 'Correction without recorded ExAV discrepancy/code comment'):
            self.validate()

    def test_owner_policy_cannot_be_dropped(self):
        self.review['ownerPolicy']['decidedBy'] = 'agent'
        with self.assertRaisesRegex(ValueError, 'Owner policy drift'):
            self.validate()
        self.setUp()
        self.review['policies']['semanticCorrections'] = 'none-newly-authorized'
        with self.assertRaisesRegex(ValueError, 'Unapproved semantic/runtime policy'):
            self.validate()

    def test_decisions_and_dependencies_have_reciprocal_owners(self):
        self.decision('ECON-D010')['operations'] = ['bank']
        with self.assertRaisesRegex(ValueError, 'Nonreciprocal decision'):
            self.validate()
        self.setUp()
        self.review['dependencies'][0]['owner'] = ''
        with self.assertRaisesRegex(ValueError, 'Dependency ownership drift'):
            self.validate()

    def test_shared_option_controls_keep_their_owner(self):
        row = next(r for r in self.review['actions'] if r['operation'] == 'options-boundary' and
                   r['sourceAction']['workflow'] == 'options')
        boundary = next(o for o in self.review['operations'] if o['id'] == 'bankruptcy')
        row.update(operation='bankruptcy', owner=boundary['owner'], controlContract=boundary['controls'])
        with self.assertRaisesRegex(ValueError, 'Shared option control assigned to the wrong owner'):
            self.validate()

    def test_declaration_xml_is_source_bound(self):
        self.review['contributions'][0]['declarationXml'] = '<contribution type="menu" />'
        with self.assertRaisesRegex(ValueError, 'Declaration XML drift'):
            self.validate()

    def test_resources_and_data_records(self):
        self.review['resources'].pop()
        with self.assertRaisesRegex(ValueError, 'Resource denominator drift'):
            self.validate()
        self.setUp()
        self.review['dataRecords'].pop(0)
        with self.assertRaisesRegex(ValueError, 'Data record denominator drift'):
            self.validate()
        self.setUp()
        row = next(r for r in self.review['dataRecords'] if r['file'].endswith('sample.xml'))
        row['disposition'] = 'bundled-data-loaded-in-manifest-order'
        with self.assertRaisesRegex(ValueError, 'Sample data promoted into bundled scope'):
            self.validate()

    def test_streams_and_callbacks(self):
        next(r for r in self.review['streams'] if r['id'] == 'stadium')['id'] = 'stadium-static'
        with self.assertRaisesRegex(ValueError, 'Random stream scope drift'):
            self.validate()
        self.setUp()
        next(r for r in self.review['callbacks'] if r['id'] == 'bank-status')['state'] = True
        with self.assertRaisesRegex(ValueError, 'Callback inventory drift'):
            self.validate()

    def test_inherited_scenarios_are_not_rewritten(self):
        self.review['scenarioBindings'][3]['expectedSha256'] = 'corrected'
        with self.assertRaisesRegex(ValueError, 'Scenario expectation drift'):
            self.validate()
        self.setUp()
        self.review['differenceBindings'][0]['decision'] = 'ECON-D099'
        with self.assertRaisesRegex(ValueError, 'Scenario difference drift'):
            self.validate()

    def test_published_bindings_and_register_are_reciprocal(self):
        next(o for o in self.review['operations'] if o['id'] == 'bank')['requirements'].append('MAN-A99')
        with self.assertRaisesRegex(ValueError, 'Missing reciprocal MAN/DEV/action binding: bank'):
            self.validate()

    def test_literal_donors_and_catalog_scope(self):
        row = next(r for r in self.locale['sourceStrings'] if r['sourceText'].get('englishDonor'))
        row['sourceText']['englishDonor']['originalText'] = 'guessed translation'
        with self.assertRaisesRegex(ValueError, 'Text/donor provenance drift'):
            self.validate()
        self.setUp()
        self.locale['catalogStrings'].pop()
        with self.assertRaisesRegex(ValueError, 'Catalog/donor scope drift'):
            self.validate()

    def test_specification_never_credits_shipped_text_or_gameplay(self):
        self.locale['sourceStrings'][0]['status'] = 'shipped'
        with self.assertRaisesRegex(ValueError, 'Unclassified/overclaimed translation'):
            self.validate()
        self.setUp()
        self.review['runtimeStatus'] = 'implemented'
        with self.assertRaisesRegex(ValueError, 'Overclaimed specification'):
            self.validate()

    def test_followups_and_meaning_decisions_cannot_be_dropped(self):
        self.review['followUps'][0]['owner'] = ''
        with self.assertRaisesRegex(ValueError, 'Follow-up ownership drift'):
            self.validate()
        self.setUp()
        self.locale['meaningDecisions'].pop()
        with self.assertRaisesRegex(ValueError, 'Meaning decision drift'):
            self.validate()


if __name__ == '__main__':
    unittest.main()
