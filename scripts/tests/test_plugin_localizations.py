"""Embedded plugin wording must stay bound to the exact source fields."""
import unittest
import xml.etree.ElementTree as ET

from scripts.plugin_localizations import read


class PluginLocalizationTests(unittest.TestCase):
    def manifest(self, text='摩天楼', source='Skyscrapers', extra=''):
        return ET.fromstring(f'''<plug-in>
            <title>Music</title>
            <contribution type="bgm" id="track"><name>Skyscrapers</name><href>a.mid</href></contribution>
            <localizations schemaVersion="1" sourceLocale="en">
              <locale lang="ja"><text contribution="track" field="name" source="{source}">{text}</text>{extra}</locale>
            </localizations>
        </plug-in>''')

    def test_exact_source_and_identity(self):
        entry = read(self.manifest(), 'fixture')
        self.assertEqual(entry['locales']['ja']['track/name'], {'source': 'Skyscrapers', 'text': '摩天楼'})
        with self.assertRaisesRegex(ValueError, 'stale or empty'):
            read(self.manifest(source='別の曲'), 'fixture')
        with self.assertRaisesRegex(ValueError, 'invalid localization target'):
            read(ET.fromstring(ET.tostring(self.manifest()).replace(b'contribution="track" field=', b'contribution="absent" field=')), 'fixture')

    def test_duplicate_and_empty_entries(self):
        duplicate = '<text contribution="track" field="name" source="Skyscrapers">Other</text>'
        with self.assertRaisesRegex(ValueError, 'duplicate localization'):
            read(self.manifest(extra=duplicate), 'fixture')
        with self.assertRaisesRegex(ValueError, 'stale or empty'):
            read(self.manifest(text='  '), 'fixture')


if __name__ == '__main__':
    unittest.main()
