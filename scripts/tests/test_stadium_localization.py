"""P8-19 stadium EN/JA text: overlay binding, app wording and rejections."""
import copy
import importlib.util
import json
from pathlib import Path
import unittest

SCRIPTS = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location('stadium_localization', SCRIPTS / 'check-stadium-localization.py')
check = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check)


class StadiumLocalizationTest(unittest.TestCase):
    def setUp(self):
        self.overlay = json.loads(check.OVERLAY.read_text())
        self.locales = {l: json.loads(p.read_text()) for l, p in check.LOCALES.items()}

    def run_check(self, overlay=None, locales=None):
        return check.check(overlay=overlay or self.overlay, locales=locales or self.locales)

    def rejects(self, mutate, message):
        overlay, locales = copy.deepcopy(self.overlay), copy.deepcopy(self.locales)
        mutate(overlay['entries'], locales)
        with self.assertRaisesRegex(ValueError, message):
            self.run_check(overlay, locales)

    def test_current_text_binds_all_40_strings(self):
        self.assertEqual(self.run_check(), dict(entries=40, opponents=18, historical=9, appKeys=16, archive=None))

    def test_presented_japanese_drops_only_mnemonics_colons_and_half_width_forms(self):
        self.assertEqual(check.presented_japanese('スタジアム名(&N):'), 'スタジアム名')
        self.assertEqual(check.presented_japanese('ｷｬﾝｾﾙ(&C)'), 'キャンセル')
        self.assertEqual(check.presented_japanese('&OK'), 'OK')
        self.assertEqual(check.presented_japanese('チームPR強化 (10,000,000)'), 'チームPR強化 (10,000,000)')

    def test_drift_is_rejected(self):
        def drop(entries, _):
            del entries['opponent/3']
        self.rejects(drop, 'Coverage drift')
        self.rejects(lambda e, _: e['opponent/3'].update(original='湘南ベルマーレ'), 'P8-01 text drift')
        self.rejects(lambda e, _: e['opponent/3'].update(text='湘北'), 'unreviewed English')
        self.rejects(lambda e, _: e['opponent/3'].update(text='Shōnan Bellevue'), 'Opponent English name')
        # A consolidated name must be the historical release's active (not commented-out) line.
        self.rejects(lambda e, _: e['opponent/6'].update(text='Osaka Badgers'), 'Historical English name')
        self.rejects(lambda e, _: e['opponent/6']['englishOrigin'].update(line=41), 'Historical English name')
        self.rejects(lambda e, _: e['opponent/6'].update(englishOrigin='owner-parody'), 'Consolidated historical names')
        self.rejects(lambda e, _: e['opponent/4'].update(text=e['opponent/3']['text']), 'Opponent table drift')
        self.rejects(lambda e, l: l['en'].update(stadiumScore='Result'), 'App wording drift')
        self.rejects(lambda e, l: l['ja'].update(stadiumScore='得点'), 'App wording drift')
        self.rejects(lambda e, l: (e['StadiumPropertyDialog.cs:134'].update(ja='得点'), l['ja'].update(stadiumScore='得点')),
                     'not the source text')
        self.rejects(lambda e, l: e['StadiumPropertyDialog.cs:134'].update(status='not-presented'), 'Unclassified')

    def test_season_record_is_one_template_of_the_four_literals(self):
        template = '今シーズン対戦成績　 {wins}勝 {draws}分 {losses}敗'
        def reorder(entries, locales):
            for part in check.RECORD_PARTS:
                entries[f'StadiumPropertyDialog.cs:218/{part}']['ja'] = template
            locales['ja']['stadiumSeasonRecord'] = template
        self.rejects(reorder, 'Season record template')


if __name__ == '__main__':
    unittest.main()
