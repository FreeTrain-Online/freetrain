"""P9-15 localization overlay must classify every text candidate and reject binding, glossary and denominator drift."""
import copy
import importlib.util
import json
from pathlib import Path
import unittest
from unittest import mock

spec = importlib.util.spec_from_file_location('localization', Path(__file__).resolve().parents[1] / 'reconcile-localization.py')
overlay = importlib.util.module_from_spec(spec)
spec.loader.exec_module(overlay)
READ = overlay.read
CACHE = {}


def cached(path):
    if path not in CACHE:
        CACHE[path] = READ(path)
    return copy.deepcopy(CACHE[path])


class LocalizationOverlayTests(unittest.TestCase):
    def setUp(self):
        self.overrides = {}

    def read(self, path):
        return copy.deepcopy(self.overrides[path]) if path in self.overrides else cached(path)

    def build(self, rules=None):
        with mock.patch.object(overlay, 'read', self.read), mock.patch.object(overlay, 'RULES', rules if rules is not None else overlay.RULES):
            return overlay.build()

    def rule(self, rule_id):
        return next(r for r in overlay.RULES if r['id'] == rule_id)

    def replace(self, rule_id, **changes):
        return [dict(r, **changes) if r['id'] == rule_id else r for r in overlay.RULES]

    def test_record_is_current(self):
        record = self.build()
        self.assertEqual(record['counts']['texts'], 809)
        self.assertEqual(sum(record['counts']['byClass'].values()), 809)
        self.assertEqual(len({(t['path'], t['key']) for t in record['texts']}), 809)
        stored = json.loads(overlay.OUTPUT.read_text(encoding='utf-8'))
        self.assertEqual(stored, record)
        for row in record['texts']:
            self.assertIn(row['class'], overlay.CLASSES)
            self.assertEqual(bool(row.get('keys')), row['class'] == 'presentation')

    def test_unclassified_candidate_is_rejected(self):
        rules = [r for r in overlay.RULES if r['id'] != 'P02']
        with self.assertRaisesRegex(ValueError, 'unclassified text candidates:\n  core/world/Direction.cs'):
            self.build(rules)

    def test_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing: X01'):
            self.build(overlay.RULES[:1] + [overlay.R('X01', 'inactive', r'^nothing$')] + overlay.RULES[1:])

    def test_missing_locale_message_is_rejected(self):
        en = cached(overlay.EN)
        del en['catalogMountainDescription']
        self.overrides[overlay.EN] = en
        with self.assertRaisesRegex(ValueError, 'P04: missing EN/JA message catalogMountainDescription'):
            self.build()

    def test_exact_binding_must_equal_the_source(self):
        ja = cached(overlay.JA)
        ja['headingNorth'] = '北方'
        self.overrides[overlay.JA] = ja
        with self.assertRaisesRegex(ValueError, "P02: headingNorth Japanese '北方' is not the source '北'"):
            self.build()

    def test_presentation_without_binding_is_rejected(self):
        rules = self.replace('P03', bind={'資産評価': 'balanceAssets'})
        with self.assertRaisesRegex(ValueError, "P03: no binding for '資金'"):
            self.build(rules)

    def test_japanese_text_cannot_be_technical(self):
        rules = [overlay.R('X02', 'technical', r'core/framework/BGMManager\.cs$', r'this\.Text =')] + overlay.RULES
        with self.assertRaisesRegex(ValueError, 'Japanese text classified technical: core/framework/BGMManager.cs'):
            self.build(rules)

    def test_denominator_change_is_rejected(self):
        review = cached(overlay.REVIEW)
        review['steps']['P9-15']['texts'] = 808
        self.overrides[overlay.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-15 denominator changed'):
            self.build()

    def test_glossary_drift_is_rejected(self):
        # A new label with the exact Japanese term must use the glossary English, even if no term lists its key.
        en, ja = cached(overlay.EN), cached(overlay.JA)
        en['walletFunds'], ja['walletFunds'] = 'Cash', '資金'
        self.overrides[overlay.EN], self.overrides[overlay.JA] = en, ja
        with self.assertRaisesRegex(ValueError, "Glossary funds: walletFunds reads 'Cash'"):
            self.build()

    def test_glossary_key_must_carry_the_term(self):
        glossary = cached(overlay.GLOSSARY)
        next(t for t in glossary['terms'] if t['id'] == 'bus')['keys'].append('accountGenreRail')
        self.overrides[overlay.GLOSSARY] = glossary
        with self.assertRaisesRegex(ValueError, 'Glossary bus: accountGenreRail does not carry the term'):
            self.build()

    def test_duplicate_glossary_term_is_rejected(self):
        glossary = cached(overlay.GLOSSARY)
        glossary['terms'].append(dict(glossary['terms'][0]))
        self.overrides[overlay.GLOSSARY] = glossary
        with self.assertRaisesRegex(ValueError, 'Duplicate glossary term station-information'):
            self.build()


if __name__ == '__main__':
    unittest.main()
