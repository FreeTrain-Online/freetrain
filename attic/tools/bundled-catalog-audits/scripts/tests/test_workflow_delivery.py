"""P9-03 to P9-14 workflow delivery must reject unbound actions, order, fixture and measurement drift."""
import copy
import tempfile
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
        del not_shown['mruMenuItem']
        with self.assertRaisesRegex(ValueError, 'neither shown nor dispositioned: mruMenuItem'):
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


    # ---- P9-04 -------------------------------------------------------------------------
    def results(self, mutate):
        results = cached(delivery.CLOCK_RESULTS)
        mutate(results)
        self.overrides[delivery.CLOCK_RESULTS] = results

    def test_clock_record_is_current(self):
        clock = self.build()['slices']['P9-04']
        self.assertEqual(clock['counts']['residue'], 24)
        self.assertEqual(len({a['id'] for a in clock['actions']}), 24)
        self.assertEqual([r['id'] for r in clock['rows'] if r['status'] == 'closed'], ['MAN-O01', 'MAN-T01'])
        self.assertTrue(all(w['verdict'] for w in clock['fastestGate']['worlds']))

    def test_unbound_clock_action_is_rejected(self):
        rules = [r for r in delivery.CLOCK_RULES if r[1] != 'status-clock']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-04 action.*statusBar_Time'):
            self.build(CLOCK_RULES=rules)

    def test_clock_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(CLOCK_RULES=delivery.CLOCK_RULES + [(r'^nothing$', 'clock-menu')])

    def test_clock_rate_differing_from_the_fixture_is_rejected(self):
        menu = [(s, 4 if s == 'menuItem_ClockGo3' else r, k) for s, r, k in delivery.CLOCK_MENU]
        with self.assertRaisesRegex(ValueError, 'menuItem_ClockGo3 rate differs'):
            self.build(CLOCK_MENU=menu)

    def test_fastest_gate_failure_is_rejected(self):
        def slow(results):
            run = next(r for r in results['results'] if r['world'] == 'mixed-v14.json' and r['rate'] == 8 and r['budget'])
            run['achievedShare'] = 0.5
        self.results(slow)
        with self.assertRaisesRegex(ValueError, 'Fastest gate fails on mixed-v14.json'):
            self.build()

    def test_unbounded_capacity_service_is_rejected(self):
        def worse(results):
            run = next(r for r in results['results'] if r['world'] == 'world.json' and r['rate'] == 8 and r['budget'])
            run['serviceIntervalMs']['p95'] = 10_000
        self.results(worse)
        with self.assertRaisesRegex(ValueError, 'budget does not bound service'):
            self.build()

    def test_measurements_with_another_budget_are_rejected(self):
        self.results(lambda results: results.update(fastestBudgetMs=50))
        with self.assertRaisesRegex(ValueError, 'another Fastest budget'):
            self.build()

    def test_missing_clock_witness_is_rejected(self):
        destinations = dict(delivery.CLOCK_DESTINATIONS)
        destinations['shared-pump'] = (destinations['shared-pump'][0], ['web/tests/browser/missing.spec.ts'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for shared-pump'):
            self.build(CLOCK_DESTINATIONS=destinations)

    # ---- P9-05 ----
    def appearance(self, mutate):
        fixtures = cached(delivery.FIXTURES)
        mutate(fixtures['groups'])
        self.overrides[delivery.FIXTURES] = fixtures

    def test_appearance_record_is_current(self):
        slice_ = self.build()['slices']['P9-05']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure']), (7, 9))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 16)
        self.assertEqual(slice_['choices']['dayNight'], ['followClock', 'alwaysDay', 'alwaysNight'])
        self.assertEqual(slice_['choices']['season'], ['followCalendar', 'spring', 'summer', 'autumn', 'winter'])

    def test_unbound_appearance_action_is_rejected(self):
        rules = [r for r in delivery.APPEARANCE_RULES if r[1] != 'preview-redraw']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-05 action.*updatePreview'):
            self.build(APPEARANCE_RULES=rules)

    def test_appearance_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(APPEARANCE_RULES=delivery.APPEARANCE_RULES + [(r'^nothing$', 'preview-redraw')])

    def test_uncovered_night_sprite_mode_is_rejected(self):
        self.appearance(lambda g: g['appearanceState']['cases'][0]['input'].update(mode='AlwaysDusk'))
        with self.assertRaisesRegex(ValueError, 'do not cover the fixture NightSpriteMode'):
            self.build()

    def test_dropped_day_night_choice_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'do not cover the fixture NightSpriteMode'):
            self.build(DAY_NIGHT=delivery.DAY_NIGHT[:2])

    def test_dropped_season_choice_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Season choices do not cover'):
            self.build(SEASONS=[s for s in delivery.SEASONS if s[1] != 'Autumn'])

    def test_appearance_plan_without_its_decision_is_rejected(self):
        self.appearance(lambda g: g['appearanceState']['cases'][-1].update(decisions=[]))
        with self.assertRaisesRegex(ValueError, 'not P9-D003'):
            self.build()

    def test_appearance_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-05']['closureActions'] = 8
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-05 denominators changed'):
            self.build()

    def test_missing_appearance_witness_is_rejected(self):
        destinations = dict(delivery.APPEARANCE_DESTINATIONS)
        destinations['preview-redraw'] = (destinations['preview-redraw'][0], ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for preview-redraw'):
            self.build(APPEARANCE_DESTINATIONS=destinations)


    # ---- P9-06 ----
    def test_map_view_record_is_current(self):
        slice_ = self.build()['slices']['P9-06']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure']), (12, 6))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 18)
        self.assertEqual(slice_['storage']['fallback'], {'hideTrees': False})
        self.assertEqual(slice_['retiredOptions'], [{'fixture': 'opt-draw-bounding-box', 'source': 'drawBoundingBox', 'disposition': 'P9-06-A07'}])
        self.assertEqual({r['id']: r['status'] for r in slice_['rows']}, {'MAN-A14': 'closed', 'MAN-E03': 'partial', 'MAN-M02': 'partial', 'MAN-W11': 'closed'})

    def test_unbound_map_view_action_is_rejected(self):
        rules = [r for r in delivery.MAP_VIEW_RULES if r[1] != 'drag-pan']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-06 action.*OnMouse'):
            self.build(MAP_VIEW_RULES=rules)

    def test_map_view_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(MAP_VIEW_RULES=delivery.MAP_VIEW_RULES + [(r'^nothing$', 'drag-pan')])

    def test_height_cut_plan_without_its_decision_is_rejected(self):
        self.appearance(lambda g: next(c for c in g['heightCut']['cases'] if c['id'] == 'keys-step').update(decisions=[]))
        with self.assertRaisesRegex(ValueError, 'not P9-D008'):
            self.build()

    def test_pan_correction_without_its_finding_is_rejected(self):
        self.appearance(lambda g: next(c for c in g['pan']['cases'] if c['id'] == 'pan-six').update(findings=[]))
        with self.assertRaisesRegex(ValueError, 'not P9-F008'):
            self.build()

    def test_shared_option_is_rejected(self):
        self.appearance(lambda g: next(c for c in g['options']['cases'] if c['id'] == 'opt-hide-trees')['expected']['adapted'].update(scope='world'))
        with self.assertRaisesRegex(ValueError, 'not local, default off'):
            self.build()

    def test_dropped_height_cut_fixture_is_rejected(self):
        self.appearance(lambda g: g['heightCut']['cases'].pop())
        with self.assertRaisesRegex(ValueError, 'P9-06 heightCut fixtures changed'):
            self.build()

    def test_map_view_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-06']['residueActions'] = 11
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-06 denominators changed'):
            self.build()

    def test_missing_map_view_witness_is_rejected(self):
        destinations = dict(delivery.MAP_VIEW_DESTINATIONS)
        destinations['hide-trees'] = (destinations['hide-trees'][0], ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for hide-trees'):
            self.build(MAP_VIEW_DESTINATIONS=destinations)

    # ---- P9-07 ----
    def test_tracking_record_is_current(self):
        slice_ = self.build()['slices']['P9-07']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure']), (7, 27))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 34)
        self.assertEqual(slice_['minimap']['storage'], {'key': 'freetrain-online.minimap.v1', 'fallback': {'visible': True}})
        self.assertEqual({r['id']: r['status'] for r in slice_['rows']},
                         {'MAN-A13': 'partial', 'MAN-E03': 'partial', 'MAN-M02': 'closed', 'MAN-O03': 'closed', 'MAN-W10': 'partial'})
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-07-A0{i}' for i in range(1, 9)])

    def test_unbound_tracking_action_is_rejected(self):
        rules = [r for r in delivery.TRACKING_RULES if r[1] != 'tracking-toggle']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-07 action.*TrainTrackingOn'):
            self.build(TRACKING_RULES=rules)

    def test_tracking_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(TRACKING_RULES=delivery.TRACKING_RULES + [(r'^nothing$', 'open-map')])

    def test_tracking_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-07']['closureActions'] = 26
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-07 denominators changed'):
            self.build()

    def test_tracking_row_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-07']['rows'].append('MAN-W11')
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-07 rows differ'):
            self.build()

    def test_missing_minimap_witness_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Missing witness for minimap'):
            self.build(OVERVIEW=delivery.OVERVIEW + ['web/src/Missing.svelte'])

    def test_minimap_switch_default_off_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'not local, default on'):
            self.build(OVERVIEW_STORAGE=('defaultOverviewPreference: OverviewPreference = { visible: false }',))

    # ---- P9-08 ----
    def test_messages_record_is_current(self):
        slice_ = self.build()['slices']['P9-08']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['fixtureCases']), (7, 7, 14))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 14)
        self.assertEqual(slice_['storage']['fallback'], {'style': 'ticker', 'ticker': True})
        self.assertEqual({c['fixture']: c['clearedAtMs'] for c in slice_['statusTiming']['cases']},
                         {'msg-default-off-phase': 3250, 'msg-on-phase': 3500, 'msg-minimum': 1500, 'msg-maximum': 10499, 'msg-replaced': 5250})
        self.assertEqual({r['id']: r['status'] for r in slice_['rows']},
                         {'MAN-A15': 'partial', 'MAN-M06': 'partial', 'MAN-O11': 'partial', 'MAN-W12': 'partial'})
        self.assertIn('OWNER-NEWS-TICKER-2026-12-08', slice_['decisions'])
        self.assertIn('OWNER-MESSAGE-TICKER-2026-12-08', slice_['decisions'])
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-08-A0{i}' for i in range(1, 9)])

    def test_unbound_message_action_is_rejected(self):
        rules = [r for r in delivery.MESSAGE_RULES if r[1] != 'error-ok']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-08 action.*okButton'):
            self.build(MESSAGE_RULES=rules)

    def test_message_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(MESSAGE_RULES=delivery.MESSAGE_RULES + [(r'^nothing$', 'style')])

    def test_message_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-08']['residueActions'] = 6
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-08 denominators changed'):
            self.build()

    def test_status_timing_drift_is_rejected(self):
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['messages']['cases'] if c['id'] == 'msg-on-phase')
        case['expected']['source']['clearedAtMs'] = 3000  # a tick at the deadline would clear: not strictly after
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Status timing differs.*msg-on-phase'):
            self.build()

    def test_audible_error_cue_is_rejected(self):
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['messages']['cases'] if c['id'] == 'error-status-mode')
        case['expected']['adapted']['audibleCue'] = 'MB_ICONHAND'
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Message presentation differs.*error-status-mode'):
            self.build()

    def test_display_time_correction_drift_is_rejected(self):
        options = dict(delivery.MESSAGE_OPTIONS)
        options['opt-display-time-eleven'] = ('messageDisplayTime', 'retired', 10)
        with self.assertRaisesRegex(ValueError, 'Option default differs.*eleven'):
            self.build(MESSAGE_OPTIONS=options)

    def test_message_text_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        next(t for t in review['texts'] if t.get('consumer') == 'P9-08')['count'] += 1
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-08 consumer texts changed'):
            self.build()

    def test_shared_or_default_off_message_preference_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'not local with the source defaults'):
            self.build(MESSAGE_STORAGE=("defaultMessagePreferences: MessagePreferences = { style: 'box', displayTime: 3, ticker: true }",))

    def test_missing_ticker_witness_is_rejected(self):
        destinations = dict(delivery.MESSAGE_DESTINATIONS)
        destinations['style'] = (destinations['style'][0], destinations['style'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for style'):
            self.build(MESSAGE_DESTINATIONS=destinations)


    def test_sound_record_is_current(self):
        slice_ = self.build()['slices']['P9-09']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['fixtureCases']), (10, 0, 32))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 10)
        self.assertEqual(slice_['storage']['fallback'], {'effects': True, 'volume': 1})
        self.assertEqual({l['effect']: (l['concurrent'], l['intervalMs'], l['runtime']) for l in slice_['limits']},
                         {'construction': (5, 200, True), 'train': (1, 300, True), 'departureBell': (3, 200, False)})
        self.assertEqual({r['id']: r['remaining'] for r in slice_['rows']}, {'MAN-A15': ['P9-14'], 'MAN-D05': ['P9-13'], 'MAN-M06': ['P9-14']})
        self.assertIn('OWNER-SOUND-SWITCH-2026-12-08', slice_['decisions'])
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-09-A0{i}' for i in range(1, 7)])
        sounds = {t['fixture']: t['sound'] for t in slice_['fixtures']['effectTriggers']}
        self.assertEqual((sounds['construction-decoration'], sounds['construction-complete'], sounds['placement-reverse'], sounds['purchase-ok']),
                         (None, 'construction.wav', None, 'vehiclePurchase.wav'))
        menu = next(g for g in self.build()['slices']['P9-03']['menu'] if g['group'] == 'settings')
        # 音楽 (Music, BGM 15 December 2026) and the 効果音 switch are one Music & sound item, after Game options and
        # Display (owner direction 15 December 2026).
        self.assertEqual([s['source'] for s in menu['sources']][4:8], ['menuItem_music', 'menuItem_soundEffect', 'menuItem_enableSoundEffect', 'menuItem_disableSoundEffect'])

    def test_unbound_sound_action_is_rejected(self):
        rules = [r for r in delivery.SOUND_RULES if r[1] != 'repeat']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-09 action.*onTurnEnd'):
            self.build(SOUND_RULES=rules)

    def test_sound_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(SOUND_RULES=delivery.SOUND_RULES + [(r'^nothing$', 'switch')])

    def test_sound_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-09']['residueActions'] = 9
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-09 denominators changed'):
            self.build()

    def test_repeat_queue_drift_is_rejected(self):
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['repeatableEffects']['cases'] if c['id'] == 'construction-prefix-prune')
        case['expected']['source']['turns'][1]['overlap'] = 1  # pruning past a playing state would count one
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Repeat queue differs.*prefix-prune'):
            self.build()

    def test_repeat_limit_drift_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Repeat limits differ from the source callers: construction'):
            self.build(SOUND_LIMITS={**delivery.SOUND_LIMITS, 'construction': (3, 200)})

    def test_decoration_sound_is_rejected(self):
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['effectTriggers']['cases'] if c['id'] == 'construction-decoration')
        case['expected']['source']['sound'] = 'construction.wav'
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Effect trigger differs.*construction-decoration'):
            self.build()

    def test_peer_purchase_sound_is_rejected(self):
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['effectTriggers']['cases'] if c['id'] == 'plan-own-and-peer-purchase')
        case['expected']['adapted']['peer'] = 'vehiclePurchase.wav'
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Own-purchase plan changed'):
            self.build()

    def test_default_off_sound_switch_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'not local, default on'):
            self.build(SOUND_STORAGE=('defaultSoundPreferences: SoundPreferences = { effects: false }',))

    def test_sound_text_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        next(t for t in review['texts'] if t.get('consumer') == 'P9-09')['count'] += 1
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-09 consumer texts changed'):
            self.build()

    def test_missing_sound_witness_is_rejected(self):
        destinations = dict(delivery.SOUND_DESTINATIONS)
        destinations['switch'] = (destinations['switch'][0], destinations['switch'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for switch'):
            self.build(SOUND_DESTINATIONS=destinations)

    def test_catalog_record_is_current(self):
        slice_ = self.build()['slices']['P9-10']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['categories']), (0, 37, 14))
        self.assertEqual(len({a['id'] for a in slice_['actions']}), 37)
        self.assertEqual(len(slice_['families']), 11)
        self.assertEqual({r['id']: (r['status'], r['remaining']) for r in slice_['rows']},
                         {'MAN-E05': ('closed', []), 'MAN-T10': ('closed', []), 'DEV-A07': ('partial', ['P9-11', 'P9-12'])})
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-10-A{i:02d}' for i in range(1, 11)])
        bindings = {a['binding'] for a in slice_['actions']}
        self.assertEqual(bindings, set(delivery.CATALOG_DESTINATIONS))

    def test_unbound_catalog_action_is_rejected(self):
        rules = [r for r in delivery.CATALOG_RULES if r[1] != 'random']
        with self.assertRaisesRegex(ValueError, 'Unbound P9-10 action.*(previewBox|cbRandDesign)'):
            self.build(CATALOG_RULES=rules)

    def test_catalog_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(CATALOG_RULES=delivery.CATALOG_RULES + [(r'^nothing$', 'cards')])

    def test_catalog_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-10']['closureActions'] = 36
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-10 denominators changed'):
            self.build()

    def test_catalog_family_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-10']['selectorFamilies'].append('new-family')
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'selector families differ'):
            self.build()

    def test_retained_dropdown_is_rejected(self):
        families = dict(delivery.CATALOG_FAMILIES)
        families['roads'] = families['roads'][:5] + ("oncatalog('road')",)  # the launcher stands for a retired dropdown
        with self.assertRaisesRegex(ValueError, 'roads still has its dropdown'):
            self.build(CATALOG_FAMILIES=families)

    def test_missing_catalog_category_is_rejected(self):
        families = dict(delivery.CATALOG_FAMILIES)
        families['fences'] = ('fenceStyles',) + families['fences'][1:]
        with self.assertRaisesRegex(ValueError, 'Catalog category missing: fenceStyles'):
            self.build(CATALOG_FAMILIES=families)

    def test_missing_catalog_witness_is_rejected(self):
        destinations = dict(delivery.CATALOG_DESTINATIONS)
        destinations['random'] = (destinations['random'][0], destinations['random'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for random'):
            self.build(CATALOG_DESTINATIONS=destinations)

    def test_category_tree_record_is_current(self):
        slice_ = self.build()['slices']['P9-11']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['taxonomyCategories']), (0, 5, 252))
        self.assertEqual({a['binding'] for a in slice_['actions']}, set(delivery.TREE_DESTINATIONS))
        self.assertEqual({r['id']: (r['status'], r['remaining']) for r in slice_['rows']},
                         {'DEV-P35': ('closed', []), 'DEV-A07': ('partial', ['P9-12'])})
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-11-A{i:02d}' for i in range(1, 8)])
        self.assertEqual(slice_['taxonomy']['bundledMemberships'], [{'byid': 'ffffffff'}])
        self.assertEqual(slice_['decisions'][0]['id'], 'OWNER-CATEGORY-TREE-2026-12-08')

    def test_unbound_category_tree_action_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Unbound P9-11 action.*checkBox1'):
            self.build(TREE_RULES=[r for r in delivery.TREE_RULES if r[1] != 'showAll'])

    def test_category_tree_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(TREE_RULES=delivery.TREE_RULES + [(r'^nothing$', 'tree')])

    def test_category_tree_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-11']['closureActions'] = 4
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-11 denominators changed'):
            self.build()

    def test_category_tree_row_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-11']['rows'] = ['DEV-A07']
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-11 rows differ'):
            self.build()

    def test_populated_taxonomy_is_rejected(self):
        taxonomy = delivery.category_taxonomy()
        with self.assertRaisesRegex(ValueError, 'no longer empty'):
            self.build(category_taxonomy=lambda: {**taxonomy, 'bundledMemberships': [{'byid': '0101'}]})

    def test_missing_category_tree_witness_is_rejected(self):
        destinations = dict(delivery.TREE_DESTINATIONS)
        destinations['select'] = (destinations['select'][0], destinations['select'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for select'):
            self.build(TREE_DESTINATIONS=destinations)

    def test_inspector_record_is_current(self):
        slice_ = self.build()['slices']['P9-12']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['consumerTexts']), (0, 42, 16))
        self.assertEqual({a['binding'] for a in slice_['actions']}, set(delivery.INSPECTOR_DESTINATIONS))
        self.assertEqual({r['id']: (r['status'], r['remaining']) for r in slice_['rows']},
                         {k: ('closed', []) for k in ('MAN-A13', 'MAN-A20', 'MAN-E03', 'MAN-W10', 'DEV-A07')})
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-12-A{i:02d}' for i in range(1, 7)])
        self.assertEqual([f['id'] for f in slice_['findings']], ['P9-12-F001', 'P9-12-F002'])
        self.assertEqual(slice_['roadExtensions'], {'roadAccessory': 0, 'DummyCar': 28})
        self.assertEqual(sum(t['count'] for t in slice_['texts']), 16)

    def test_unbound_inspector_action_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Unbound P9-12 action.*onRightClick'):
            self.build(INSPECTOR_RULES=[r for r in delivery.INSPECTOR_RULES if r[1] != 'station-right-click'])

    def test_inspector_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(INSPECTOR_RULES=delivery.INSPECTOR_RULES + [(r'^nothing$', 'station-list')])

    def test_inspector_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-12']['closureActions'] = 41
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-12 denominators changed'):
            self.build()

    def test_inspector_row_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-12']['rows'] = ['MAN-A13']
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-12 rows differ'):
            self.build()

    def test_inspector_text_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-12']['consumerTexts'] = 15
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-12 consumer texts changed'):
            self.build()

    def test_missing_inspector_witness_is_rejected(self):
        destinations = dict(delivery.INSPECTOR_DESTINATIONS)
        destinations['station-list'] = (destinations['station-list'][0], destinations['station-list'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for station-list'):
            self.build(INSPECTOR_DESTINATIONS=destinations)

    def test_diagnostics_record_is_current(self):
        slice_ = self.build()['slices']['P9-13']
        self.assertEqual((slice_['counts']['residue'], slice_['counts']['closure'], slice_['counts']['consumerTexts']), (21, 1, 133))
        self.assertEqual({a['binding'] for a in slice_['actions']}, set(delivery.DIAGNOSTICS_DESTINATIONS))
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-13-A{i:02d}' for i in range(1, 9)])
        self.assertEqual([f['id'] for f in slice_['findings']], ['P9-13-F001', 'P9-13-F002'])
        self.assertEqual((slice_['counts']['bundledPlugins'], slice_['counts']['manifests'], slice_['counts']['excludedPlugins'], slice_['saveFormat']), (55, 57, 2, 15))
        self.assertEqual([e['since'] for e in slice_['lineage']], [2002, 2005, 2008])
        self.assertEqual(sum(t['count'] for t in slice_['texts']), 133)

    def test_unbound_diagnostics_action_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Unbound P9-13 action.*about\\.html:html:7'):
            self.build(DIAGNOSTICS_RULES=[r for r in delivery.DIAGNOSTICS_RULES if r[1] != 'about-library'])

    def test_diagnostics_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(DIAGNOSTICS_RULES=delivery.DIAGNOSTICS_RULES + [(r'^nothing$', 'about-ok')])

    def test_diagnostics_denominator_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-13']['closureActions'] = 2
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-13 denominators changed'):
            self.build()

    def test_diagnostics_row_and_text_drift_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-13']['rows'] = ['MAN-O15']
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-13 rows differ'):
            self.build()
        review = cached(delivery.REVIEW)
        review['steps']['P9-13']['consumerTexts'] = 132
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-13 consumer texts changed'):
            self.build()

    def test_about_lineage_must_follow_about_html(self):
        # A changed copyright year in about.html no longer matches About's lineage.
        html = (delivery.ROOT / delivery.ABOUT_HTML).read_text(encoding='utf-8').replace('2005-', '2006-')
        with tempfile.TemporaryDirectory() as td:
            changed = Path(td) / 'about.html'
            changed.write_text(html, encoding='utf-8')
            with self.assertRaisesRegex(ValueError, 'About lineage differs from about.html'):
                self.build(ABOUT_HTML=str(changed))

    def test_missing_diagnostics_witness_is_rejected(self):
        destinations = dict(delivery.DIAGNOSTICS_DESTINATIONS)
        destinations['about-ok'] = (destinations['about-ok'][0], destinations['about-ok'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for about-ok'):
            self.build(DIAGNOSTICS_DESTINATIONS=destinations)

    def test_settings_record_is_current(self):
        slice_ = self.build()['slices']['P9-14']
        self.assertEqual((slice_['counts']['closure'], slice_['counts']['options'], slice_['counts']['configDialogActions']), (15, 17, 31))
        self.assertEqual({a['binding'] for a in slice_['actions']}, set(delivery.SETTINGS_DESTINATIONS))
        self.assertEqual([a['id'] for a in slice_['adaptations']], [f'P9-14-A{i:02d}' for i in range(1, 7)])
        self.assertEqual([f['id'] for f in slice_['findings']], ['P9-14-F001'])
        self.assertEqual([r['status'] for r in slice_['rows']], ['closed', 'closed'])
        names = {o['field']: o for o in slice_['options']}
        self.assertEqual((names['fontstringStationNames']['portDefault'], names['fontstringTrainNames']['portDefault']), (['sans-serif', 10], ['sans-serif', 8]))
        self.assertEqual((names['colorvalueStationNames']['sourceAlpha'], names['colorvalueStationNames']['portDefault']), (0, '#ffffff'))
        self.assertEqual(names['surfaceAlloc']['scope'], 'native-only')
        self.assertEqual((names['drawBoundingBox']['scope'], names['drawBoundingBox']['key']), ('retired', None))

    def test_unbound_settings_action_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Unbound P9-14 action.*optionTabControl'):
            self.build(SETTINGS_RULES=[r for r in delivery.SETTINGS_RULES if r[1] != 'tabs'])

    def test_settings_rule_matching_nothing_is_rejected(self):
        with self.assertRaisesRegex(ValueError, 'Rule matches nothing'):
            self.build(SETTINGS_RULES=delivery.SETTINGS_RULES + [(r'^nothing$', 'tabs')])

    def test_settings_denominator_and_row_change_is_rejected(self):
        review = cached(delivery.REVIEW)
        review['steps']['P9-14']['closureActions'] = 16
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-14 denominators changed'):
            self.build()
        review = cached(delivery.REVIEW)
        review['steps']['P9-14']['rows'] = ['MAN-A15']
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'P9-14 rows differ'):
            self.build()

    def test_unbound_config_dialog_action_is_rejected(self):
        review = cached(delivery.REVIEW)
        action = next(a for a in review['actions'] if 'ConfigDialog.cs:control:this.showMessageatBunkrupt =' in a['id'])
        action['step'], action['disposition'] = 'P9-15', 'p9-residue'
        self.overrides[delivery.REVIEW] = review
        with self.assertRaisesRegex(ValueError, 'ConfigDialog action not bound'):
            self.build()

    def test_option_default_drift_is_rejected(self):
        # A changed source default in the fixtures no longer matches the port default.
        fixtures = cached(delivery.FIXTURES)
        case = next(c for c in fixtures['groups']['options']['cases'] if c['id'] == 'opt-station-font')
        case['expected']['source']['default'] = 'ＭＳ Ｐゴシック, 12pt'
        self.overrides[delivery.FIXTURES] = fixtures
        with self.assertRaisesRegex(ValueError, 'Port default for fontstringStationNames differs from the fixture'):
            self.build()
        # A port default that differs from the expected binding is rejected too.
        options = dict(delivery.SETTINGS_OPTIONS)
        options['drawElectlicPoles'] = options['drawElectlicPoles'][:6] + (False,)
        self.overrides.clear()
        with self.assertRaisesRegex(ValueError, 'Port default differs for drawElectlicPoles'):
            self.build(SETTINGS_OPTIONS=options)

    def test_unmapped_option_field_is_rejected(self):
        options = {k: v for k, v in delivery.SETTINGS_OPTIONS.items() if k != 'hideTrees'}
        with self.assertRaisesRegex(ValueError, 'Option fields differ from the P9-02 fixtures.*hideTrees'):
            self.build(SETTINGS_OPTIONS=options)

    def test_storage_inventory_drift_is_rejected(self):
        storage = {k: v for k, v in delivery.SETTINGS_STORAGE.items() if k != 'freetrain-online.railway-display.v1'}
        with self.assertRaisesRegex(ValueError, 'Client storage keys differ from the inventory.*railway-display'):
            self.build(SETTINGS_STORAGE=storage)
        storage = dict(delivery.SETTINGS_STORAGE)
        storage['freetrain-online.minimap.v1'] = ('view', 'nothing', 'MapView.svelte', 'x')
        with self.assertRaisesRegex(ValueError, 'does not report a refused write'):
            self.build(SETTINGS_STORAGE=storage)

    def test_missing_settings_witness_is_rejected(self):
        destinations = dict(delivery.SETTINGS_DESTINATIONS)
        destinations['poles'] = (destinations['poles'][0], destinations['poles'][1] + ['web/src/Missing.svelte'])
        with self.assertRaisesRegex(ValueError, 'Missing witness for poles'):
            self.build(SETTINGS_DESTINATIONS=destinations)

if __name__ == '__main__':
    unittest.main()
