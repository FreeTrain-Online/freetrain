"""Entity, encoding and size boundaries of the historical manifest parser."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import legacy_manifest


class ManifestBoundaries(unittest.TestCase):
    def parse(self, text):
        return legacy_manifest.manifest(text.encode('utf-8'))[0]

    def test_nested_entities_both_quotes_markup_and_unicode(self):
        root = self.parse('''<!DOCTYPE plug-in [
          <!ENTITY text "駅 &amp; 列車">
          <!ENTITY child '<name>&text;</name>'>
        ]><plug-in>&child;</plug-in>''')
        self.assertEqual('駅 & 列車', root.findtext('name'))

    def test_duplicate_entity_matches_xml_first_declaration_rule(self):
        root, info = legacy_manifest.manifest(b'''<!DOCTYPE plug-in [
          <!ENTITY color 'first'><!ENTITY color 'second'>
        ]><plug-in><name>&color;</name></plug-in>''')
        self.assertEqual('first', root.findtext('name'))
        self.assertEqual(['color'], info['duplicates'])

    def test_external_and_parameter_entities_are_rejected(self):
        for text in [
            '<!DOCTYPE plug-in SYSTEM "file:///etc/passwd"><plug-in/>',
            '<!DOCTYPE plug-in [<!ENTITY x SYSTEM "file:///etc/passwd">]><plug-in>&x;</plug-in>',
            '<!DOCTYPE plug-in [<!ENTITY % x "anything">]><plug-in/>',
        ]:
            with self.subTest(text=text), self.assertRaises(ValueError):
                self.parse(text)

    def test_cycle_and_amplification_are_rejected(self):
        with self.assertRaises(ValueError):
            self.parse('<!DOCTYPE plug-in [<!ENTITY a "&b;"><!ENTITY b "&a;">]><plug-in>&a;</plug-in>')
        with self.assertRaises(ValueError):
            self.parse('<!DOCTYPE plug-in [<!ENTITY a "' + 'x' * 1024 + '"><!ENTITY b "' + '&a;' * 5000 + '">]><plug-in>&b;</plug-in>')

    def test_comments_do_not_become_contributions(self):
        root = self.parse('<plugin><!-- <contribution id="fake"/> --><contribution id="real"/></plugin>')
        self.assertEqual(['real'], [node.get('id') for node in root])


if __name__ == '__main__':
    unittest.main()
