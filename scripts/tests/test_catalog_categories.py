"""Strict plugin category metadata boundaries."""
import importlib.util
from pathlib import Path
import sys
import unittest
import xml.etree.ElementTree as ET

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('prepare_bundled_content', SCRIPTS / 'prepare-bundled-content.py')
content = importlib.util.module_from_spec(spec)
spec.loader.exec_module(content)


class Categories(unittest.TestCase):
    def test_strict_ids_and_multiple_memberships(self):
        def parse(xml):
            return content.contribution_category_nodes(ET.fromstring(xml), {'01', '0101'}, 'example')
        nodes = parse('<contribution><category byid="0101"/><category byid="01" hide="true"/></contribution>')
        self.assertEqual([n['attributes']['byid'] for n in nodes], ['0101', '01'])
        for xml in ('<contribution/>',
                    '<contribution><category byname="Single Houses"/></contribution>',
                    '<contribution><category byid="999999"/></contribution>',
                    '<contribution><structure><category byid="0101"/></structure></contribution>'):
            with self.subTest(xml=xml), self.assertRaises(ValueError):
                parse(xml)


if __name__ == '__main__':
    unittest.main()
