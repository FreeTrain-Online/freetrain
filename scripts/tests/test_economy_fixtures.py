"""P8-02 oracle and evidence-integrity regressions, not economy gameplay tests."""
import ast
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('economy_fixtures', ROOT / 'scripts/economy-fixtures.py')
economy = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(economy)
TEAM = '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}'


class EconomyFixtureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.fixture = json.loads(economy.FIXTURES.read_text())

    def setUp(self):
        self.doc = deepcopy(self.fixture)

    def validate(self):
        # Re-sign evidence mutations to test semantics beyond the outer checksum.
        self.doc['sha256'] = economy.digest({k: v for k, v in self.doc.items() if k != 'sha256'})
        return economy.validate(self.doc)

    def case(self, family, id):
        return next(c for c in self.fixture['groups'][family]['cases'] if c['id'] == id)

    def test_checked_source_fixtures(self):
        self.assertEqual(self.validate(), dict(cases=364, families=26, sources=79, anchors=170, corrections=8,
                                               randomContracts=6, ownerQuestions=2, runtimeAcceptance=False))

    def test_every_family_rejects_rehashed_wrong_output(self):
        for family in economy.EVALUATORS:
            with self.subTest(family=family):
                self.doc = deepcopy(self.fixture)
                self.doc['groups'][family]['cases'][0]['expected']['fabricated'] = True
                with self.assertRaisesRegex(ValueError, 'Expectation mismatch'):
                    self.validate()

    def test_every_family_rejects_missing_case(self):
        for family in economy.EVALUATORS:
            with self.subTest(family=family):
                self.doc = deepcopy(self.fixture)
                self.doc['groups'][family]['cases'].pop()
                with self.assertRaisesRegex(ValueError, 'matrix drift'):
                    self.validate()

    def test_inputs_owners_anchors_and_bindings_are_reviewed_separately_from_results(self):
        for mutation in (
            lambda d: d['groups']['bankTerms']['cases'][0]['input'].update(principal=1),
            lambda d: d['groups']['bankTerms'].update(sources=['core/world/Clock.cs']),
            lambda d: d['groups']['bankTerms'].update(runtimeOwner='P9'),
            lambda d: d['groups']['bankTerms'].update(derivation='decimal interest'),
            lambda d: d['groups']['bankTraces']['cases'][0].update(classification='runtime-tested'),
            lambda d: d['sourceAnchors'].pop(),
            lambda d: d['corrections'].pop(),
            lambda d: d['ownerQuestions'][0].update(status='closed'),
            lambda d: d['randomContracts'].pop(),
            lambda d: d['scenarioBindings'].pop(),
            lambda d: d['differenceBindings'].pop(),
        ):
            self.doc = deepcopy(self.fixture)
            mutation(self.doc)
            with self.assertRaisesRegex(ValueError, 'matrix drift'):
                self.validate()

    def test_source_bindings_cannot_be_rebound(self):
        self.doc['sources'][0]['bindings'][0]['text'] = 'new source'
        with self.assertRaisesRegex(ValueError, 'matrix drift'):
            self.validate()

    def test_semantic_checks_hold_even_when_the_matrix_pin_is_updated(self):
        original = economy.MATRIX_SHA256
        try:
            for mutation, message in (
                (lambda d: d['corrections'].pop(), 'Correction coverage drift'),
                (lambda d: d['ownerQuestions'][0]['fixtures'].append('term-100000-365'), 'Nonreciprocal owner question'),
                (lambda d: d['sourceAnchors'].append(dict(d['sourceAnchors'][0], text='return 5000000000-totalDebt;')),
                 'Anchor disagrees with pinned excerpt'),
                (lambda d: d['randomContracts'][0].update(stream='local-ui'), 'Random contract drift'),
                (lambda d: d['groups']['ledger']['cases'][0].update(classification='approved'), 'unclassified fixture'),
            ):
                with self.subTest(message=message):
                    self.doc = deepcopy(self.fixture)
                    mutation(self.doc)
                    economy.MATRIX_SHA256 = economy.digest(economy.matrix(self.doc))
                    with self.assertRaisesRegex(ValueError, message):
                        self.validate()
        finally:
            economy.MATRIX_SHA256 = original

    def test_no_gameplay_acceptance(self):
        self.doc['runtimeStatus'] = 'economy-gameplay-delivered'
        with self.assertRaisesRegex(ValueError, 'Overclaimed fixture scope'):
            self.validate()

    def test_readonly_oracle_has_no_production_or_other_fixture_imports(self):
        tree = ast.parse((ROOT / 'scripts/economy-fixtures.py').read_text())
        allowed = {'argparse', 'copy', 'functools', 'hashlib', 'heapq', 'json', 'math', 'pathlib', 're', 'subprocess',
                   'xml.etree.ElementTree'}
        for node in ast.walk(tree):
            if isinstance(node, ast.Import):
                self.assertTrue(all(n.name in allowed for n in node.names))
            elif isinstance(node, ast.ImportFrom):
                self.assertIn(node.module, allowed)
            elif isinstance(node, ast.Attribute):
                self.assertNotIn(node.attr, ('write_text', 'write_bytes'))

    def test_evaluators_preserve_inputs(self):
        for family, g in self.fixture['groups'].items():
            for c in g['cases']:
                original = deepcopy(c['input'])
                economy.evaluate(family, c['input'], self.fixture)
                self.assertEqual(c['input'], original, c['id'])

    # --- literal source behavior pins -------------------------------------------------
    def test_scn_027_028_029_vectors(self):
        rows = [self.case('bankTerms', f'term-100000-{d}')['expected'] for d in (364, 365, 730)]
        self.assertEqual([r['depositInterestDue'] for r in rows], [0, 250, 1000])
        self.assertEqual([r['debtInterestDue'] for r in rows], [0, 5000, 11000])
        deposit = self.case('bankTraces', 'bank-deposit-cancel-at-due')['expected']['source']
        self.assertEqual((deposit[0]['bookings'], deposit[-1]['bookings']), ([['spend', 100000]], [['earn', 100250]]))
        due = self.case('bankTraces', 'bank-loan-full-cycle')['expected']
        self.assertEqual(due['source'][-1]['totalDeposit'], due['source'][-1]['totalDebt'])  # EXAV-SCN-D02
        self.assertEqual((due['adapted'][-1]['totalDebt'], due['adapted'][-1]['totalDeposit']), (0, 0))
        trade = self.case('stockTrades', 'trade-scn-029')['expected']['source']
        self.assertEqual([s['booking'] for s in trade], [['spend', 101000], ['earn', 39996]])
        self.assertEqual((trade[-1]['priceU'], trade[-1]['moneySpend']), (10060, 60600))

    def test_binary64_loan_rate_is_retained_not_decimalized(self):
        self.assertEqual(self.case('bankTerms', 'term-1000000-365')['expected']['debtRate'], 0.049999999999999996)
        self.assertEqual(self.case('bankTerms', 'term-1000000-365')['expected']['debtInterestDue'], 49999)
        self.assertEqual(self.case('bankTerms', 'term-1000000000-1825')['expected']['debtInterestDue'], 350000000)

    def test_corrections_keep_source_and_adapted_outputs_apart(self):
        self.assertEqual({r['decision'] for r in self.fixture['corrections']},
                         {f'ECON-D{n:03}' for n in (5, 10, 11, 12, 14, 16, 19, 24)})
        market = self.case('subsidiaryMarket', 'market-buy-sell')['expected']['events']
        reprices = [e for e in market if e['kind'] == 'reprice']
        self.assertEqual(len({e['adaptedPrice'] for e in reprices}), 1)          # ECON-D010 assignment
        self.assertEqual(reprices[-1]['sourcePrice'], 7 * reprices[0]['adaptedPrice'])  # source accumulation
        loan = self.case('bankTraces', 'bank-loan-full-cycle')['expected']
        self.assertEqual([e['limit'] for e in loan['source']][0], 4000000)
        self.assertEqual([e['limit'] for e in loan['adapted']][0], 4999000000)
        self.assertEqual([e.get('warned') for e in loan['source'] if e['event'] == 'loanWarning'], [False])
        self.assertEqual([e.get('warned') for e in loan['adapted'] if e['event'] == 'loanWarning'], [True])
        self.assertEqual({e['summaryLiabilities'] for e in loan['source']}, {0})
        closing = self.case('bankHours', 'hours-Y1-04-07-1730')['expected']
        self.assertEqual((closing['source']['counterOpens'], closing['adapted']['admitted']), (True, False))
        self.assertEqual(closing['adapted']['nextOpening'], 'Y1-04-10 09:00')
        holiday = self.case('bankHours', 'hours-Y2-01-01-1000')['expected']
        self.assertEqual((holiday['status'], holiday['dow']), ('open', 1))
        wrap = self.case('stockTrades', 'trade-int32-boundary')['expected']
        self.assertLess(wrap['source'][0]['booking'][1], 0)
        self.assertEqual(wrap['adapted'][0]['booking'], ['spend', 2168470000])
        self.assertEqual(self.case('stockTrades', 'trade-stored-price-overflow')['expected']['adapted'][0]['outcome'], 'rejected-overflow')
        zero = self.case('stockAccounting', 'acct-zero-score-saturated')['expected']
        self.assertEqual((zero['source'][0], zero['adapted'][0]['properPriceU']), (dict(error='DivideByZeroException'), 0))

    def test_open_owner_questions_are_recorded_not_silently_corrected(self):
        questions = {q['id']: q for q in self.fixture['ownerQuestions']}
        self.assertEqual(set(questions), {'ECON-Q001', 'ECON-Q002'})
        trace = self.case('bankTraces', 'bank-loan-partial-then-full')['expected']
        full = [e for e in trace['source'] if e['event'] == 'repay'][-1]
        self.assertEqual(full['totalDebt'], 30486)
        self.assertEqual([e for e in trace['adapted'] if e['event'] == 'repay'][-1]['totalDebt'], -619462)  # ECON-Q001
        orphan = [e for e in trace['adapted'] if e['event'] == 'loanDue'][0]
        self.assertTrue(orphan['orphan'])
        self.assertEqual(orphan['bookings'], [['spend', 640217]])  # ECON-Q002: repaid loan charged again
        payout = self.case('bankTraces', 'bank-deposit-double-payout')['expected']['source']
        self.assertEqual([b for e in payout for b in e['bookings'] if b[0] == 'earn'], [['earn', 100000], ['earn', 100250]])

    def test_ledger_rescues_are_not_sales_and_notify_per_booking(self):
        e = self.case('ledger', 'ledger-many-rescues')['expected']
        self.assertEqual(e['topUps'], 30000000000)
        self.assertEqual(e['totals']['{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}']['sales'], 0)
        self.assertEqual((e['sourceModalMessages'], len(e['portNotifications'])), (3, 2))
        self.assertEqual(self.case('ledger', 'ledger-exact-zero')['expected']['steps'][0], dict(cash=0, rescues=0))
        other = self.case('bankruptcySettings', 'bankruptcy-other')['expected']
        self.assertEqual((other['sourceValueAfterOK'], other['portAdmitted']), (10000000000, False))

    def test_recorder_fiscal_rollover_and_windows(self):
        snaps = self.case('recorders', 'recorder-april-first')['expected']['snapshots']
        self.assertEqual((snaps[0]['thisYear'], snaps[1]['lastYear'], snaps[1]['thisYear']), (108, 108, 0))
        self.assertEqual(snaps[1]['monthsAgo'][:2], [33, 2])
        days = self.case('recorders', 'recorder-day-window')['expected']['snapshots'][0]
        self.assertEqual((days['daysAgo'][0], days['daysAgo'][30], days['hiddenDayAgo']), (39, 9, 8))
        unknown = self.case('genres', 'genres-unknown')['expected']
        self.assertIsNone(unknown['sourceGetter'][1])

    def test_stock_creation_and_event_draw_order(self):
        flow = self.case('stockEventFlows', 'flow-s008')['expected']['random']
        self.assertEqual([(r['stream'], r['bound']) for r in flow],
                         [('stock-tables', 71), ('stock-effects', 101), ('stock-effects', 101), ('stock-tables', 5),
                          ('stock-tables', 71), ('stock-effects', 101), ('stock-effects', 101)])
        apps = self.case('stockEventFlows', 'flow-s008')['expected']['applications']
        self.assertNotEqual(apps[0]['rid'], apps[1]['rid'])  # every effect re-selects its random target
        created = self.case('stockCreation', 'creation-synthetic')['expected']['random']
        self.assertEqual([r['bound'] for r in created[6:14]], [0, 30, 20, 10, 8, 4, 2, 1])
        bundled = self.case('stockCreation', 'creation-bundled')['expected']
        self.assertEqual((len(bundled['types']), len(bundled['random'])), (39, 6 + 8 + 39 * 6))
        self.assertEqual(self.case('stockEvents', 'spans-bundled')['expected']['spans'], [0, 30, 20, 10, 8, 4, 2, 1])
        updates = self.case('stockSchedule', 'schedule-creation')['expected']['updates']
        self.assertEqual([u['at'][-5:] for u in updates[:4]], ['10:00', '13:00', '16:00', '19:00'])
        self.assertEqual([u['newDay'] for u in updates if u['at'].endswith('01:00')], [True, True])

    def test_bundled_unit_prices_and_int32_crossing(self):
        rows = [c['expected'] for c in self.fixture['groups']['stockCompanies']['cases']]
        self.assertEqual(len(rows), 71)
        self.assertEqual(sum(r['productExceedsInt32'] for r in rows), 61)
        self.assertEqual(min(r['int32CrossingCapital'] for r in rows if r['int32CrossingCapital']), 2169176146)
        only_fee = self.case('stockCompanies', 'company-3872')['expected']
        self.assertFalse(only_fee['productExceedsInt32'])
        self.assertTrue(only_fee['spendExceedsInt32'])
        self.assertLess(only_fee['sourceSpend'], 0)

    def test_stadium_schedule_season_and_game_boundaries(self):
        friday = self.case('stadiumSchedule', 'build-hour-Y1-04-07-0759')['expected']['games'][0]
        self.assertEqual((friday['at'], friday['dow'], friday['night']), ('Y1-04-07 19:00', 5, True))
        saturday = self.case('stadiumSchedule', 'build-04-7')['expected']['games'][0]
        self.assertEqual((saturday['at'], saturday['dow']), ('Y2-04-08 14:00', 0))
        winter = self.case('stadiumSchedule', 'build-01-1')['expected']['games'][0]
        self.assertEqual(winter['at'], 'Y2-03-03 14:00')
        self.assertEqual(self.case('stadiumGames', 'game-december-gap')['expected']['nextGame']['at'], 'Y2-03-16 19:00')
        self.assertEqual(self.case('stadiumGames', 'game-win-threshold-neg-trunc')['expected']['threshold'], 50)
        cap = self.case('stadiumGames', 'game-record-cap')['expected']
        self.assertEqual((cap['rawAudience'], cap['audience'], cap['receipts'][1]), (50999, 40000, dict(kind='earn', genre=TEAM, amount=80000000)))
        first = self.case('stadiumGames', 'game-first-min')['expected']
        self.assertEqual([r['bound'] for r in first['random']], [11625, '[0,1)', '[0,1)', 18])
        season = self.case('stadiumSeason', 'season-built-december')['expected']['events']
        january = [e for e in season if e['event'] == 'game' and e['at'].startswith('Y2-01')]
        self.assertTrue(january and all(e['next'].startswith('Y2-02') for e in january))
        removal = self.case('stadiumUpkeep', 'upkeep-remove')['expected']
        self.assertEqual((len(removal['source']['remaining']), removal['adapted']['remaining']), (4, []))


if __name__ == '__main__':
    unittest.main()
