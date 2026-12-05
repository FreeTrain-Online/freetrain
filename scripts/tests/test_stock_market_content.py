"""P8-13 stock market preparation: source grammar, parser vectors and rejections."""
import importlib.util
import json
from pathlib import Path
import sys
import unittest

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
import content_stock_market as stock

SPEC = importlib.util.spec_from_file_location('bundled', SCRIPTS / 'prepare-bundled-content.py')
bundled = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bundled)
CHECK = importlib.util.spec_from_file_location('stock_check', SCRIPTS / 'check-stock-market-content.py')
check = importlib.util.module_from_spec(CHECK)
CHECK.loader.exec_module(check)

DIR = 'trunk/plugins/' + stock.PLUGIN
TYPE = '<business id="{id}" name="{name}"><account fixed="0.25"/><market scale="1000" cycle="{cycle}" amplitude="{amp}" ex_dependency="5" progressivity="1"/><weight brand="5" marketing="4" quality="3"/></business>'
COMPANY = '<company id="{id}" name="{name}" type="{type}"><performance capital="10" sales="100"/><capacity brand="5" marketing="5" quality="5" rationality="5" development="5"/><stock total="100" share="50"/></company>'
EVENT = '<define type="event" id="{id}"><frequency>{freq}</frequency>{body}</define>'
ACTION = '<action><target type="economy"/><effect on="trend" by="ratio" value="1.2" dispersion="0.1" days="7"/><description>%target%変動</description></action>'


def xml(root, body, encoding='Shift_JIS'):
    return f'<?xml version="1.0" encoding="{encoding}" ?>\n<{root}>{body}</{root}>'.encode('cp932' if encoding == 'Shift_JIS' else 'utf-8')


def declaration(files, settings='<settings><businessHour open="9" close="17"/><eventSpans>1,2,4,8,10,20,30</eventSpans></settings>'):
    import xml.etree.ElementTree as ET
    node = ET.fromstring(f'<contribution type="menu" id="{stock.MENU}"><name>StockMarket</name>{settings}'
                         + ''.join(f'<data file="{f}"/>' for f in files) + '</contribution>')
    return [dict(id=stock.MENU, pluginId=stock.PLUGIN, type='menu', sourcePath=DIR + '/plugin.xml',
                 declaration=bundled.xml_tree(node))]


def prepare(types=None, companies=None, events=None, extra=None, order=('typelist.xml', 'companies.xml', 'events.xml'), **kw):
    types = TYPE.format(id='010', name='水産', cycle=365, amp=5) if types is None else types
    companies = COMPANY.format(id='1801', name='大製建設', type='010') if companies is None else companies
    events = EVENT.format(id='s001', freq=1, body=ACTION) if events is None else events
    files = {DIR + '/plugin.xml': b'', DIR + '/typelist.xml': xml('companies', types),
             DIR + '/companies.xml': xml('companies', companies), DIR + '/events.xml': xml('events', events)}
    files.update(extra or {})
    return stock.prepare(declaration(order, **kw), files, bundled.resolve_resource)


class SourceGrammar(unittest.TestCase):
    def test_event_spans_fill_slots_one_to_six_from_the_last_term(self):
        self.assertEqual([0, 30, 20, 10, 8, 4, 2, 1], stock.spans('1,2,4,8,10,20,30'))
        # The commented-out manifest alternative: suffixes y/m/d scale by 365/30/1.
        self.assertEqual([0, 109500, 10950, 1095, 250, 50, 10, 1], stock.spans('10d,50d,250d,3y,30y,300y'))
        self.assertEqual([0, 5, 20, 10, 8, 4, 2, 1], stock.spans(' 5 '))
        self.assertEqual([0, 60, 730, 10, 8, 4, 2, 1], stock.spans('2Y,2m'))
        for bad in ('', '1,,2', '1,x', '-1', '9999999y'):
            with self.assertRaises(ValueError):
                stock.spans(bad)

    def test_settings_clamp_hours_default_spans_and_read_debug(self):
        s = prepare(settings='<settings><businessHour open="-3" close="30"/></settings><debug/>')['settings']
        self.assertEqual(dict(businessHour=dict(open=0, close=24), eventSpans=dict(text=None, slots=list(stock.DEFAULT_SPANS)),
                              debug=True), s)
        with self.assertRaises(ValueError):
            prepare(settings='<settings><holiday/></settings>')

    def test_minimal_records_keep_identity_order_and_exact_fields(self):
        m = prepare(companies=COMPANY.format(id='2', name='B', type='010') + COMPANY.format(id='1', name='A', type='010'))
        self.assertEqual(['2', '1'], [c['id'] for c in m['companies']])
        self.assertEqual(dict(id='010', name='水産', file='typelist.xml', accountFixed=0.25, marketScale=1000, cycle=365,
                              amplitude=5, exDependency=5, progressivity=1, weights=dict(brand=5, marketing=4, quality=3)),
                         m['businessTypes'][0])
        event = m['events'][0]
        self.assertEqual(dict(kind='action', targets=[dict(kind='economy')], effects=[dict(
            kind='effect', field='trend', by='ratio', value=1.2, dispersion=0.1, days=7)], description='%target%変動'),
            event['actions'][0])
        self.assertIsNone(event['followEvents'])

    def test_nested_tables_follow_events_and_ignored_effect_weight(self):
        body = ('<randomize type="action"><branch weight="3"><action><randomize type="target"><branch weight="2">'
                '<target type="business" rid="010"/></branch><branch><target type="company" rid="1801"/>'
                '<target type="company" rid="1801"/></branch></randomize>'
                '<randomize type="effect"><branch><effect on="trend" by="absolute" value="1" dispersion="0" days="2" weight="9"/>'
                '</branch></randomize></action></branch><branch/></randomize>'
                '<follow_events><randomize type="event"><branch weight="5"/></randomize></follow_events>')
        event = prepare(events=EVENT.format(id='e', freq=0, body=body))['events'][0]
        table = event['actions'][0]
        self.assertEqual('randomAction', table['kind'])
        self.assertEqual([3, 1], [b['weight'] for b in table['branches']])
        self.assertEqual([], table['branches'][1]['actions'])
        targets = table['branches'][0]['actions'][0]['targets'][0]
        self.assertEqual([2, 1], [b['weight'] for b in targets['branches']])
        self.assertEqual(2, len(targets['branches'][1]['targets']))
        self.assertEqual([dict(kind='randomAction', branches=[dict(weight=5, actions=[])])], event['followEvents'])

    def test_last_events_document_replaces_earlier_ones_and_unreferenced_xml_is_excluded(self):
        extra = {DIR + '/more.xml': xml('events', EVENT.format(id='late', freq=2, body=ACTION)),
                 DIR + '/sample.xml': xml('companies', '')}
        m = prepare(extra=extra, order=('typelist.xml', 'companies.xml', 'events.xml', 'more.xml'))
        self.assertEqual(['late'], [e['id'] for e in m['events']])
        self.assertEqual([DIR + '/sample.xml'], [f['path'] for f in m['excludedFiles']])
        self.assertEqual(dict(businessTypes=1, companies=1, events=1), m['counts'])

    def test_content_the_source_rejects_crashes_on_or_ignores_fails_preparation(self):
        company, event = COMPANY.format(id='1801', name='A', type='010'), lambda body, freq=1: EVENT.format(id='x', freq=freq, body=body)
        effect = '<effect on="{on}" by="ratio" value="1" dispersion="0"{days}/>'
        cases = dict(
            unknown_type=dict(companies=COMPANY.format(id='1', name='A', type='999')),
            type_after_company=dict(order=('companies.xml', 'typelist.xml', 'events.xml')),
            duplicate_company=dict(companies=company + company),
            duplicate_type=dict(types=TYPE.format(id='010', name='a', cycle=9, amp=1) * 2),
            zero_step_cycle=dict(types=TYPE.format(id='010', name='a', cycle=1, amp=1)),
            negative_amplitude=dict(types=TYPE.format(id='010', name='a', cycle=9, amp=-1)),
            float_scale=dict(types=TYPE.format(id='010', name='a', cycle=9, amp=1).replace('"1000"', '"1e3"')),
            frequency_8=dict(events=event(ACTION, 8)),
            missing_frequency=dict(events='<define type="event" id="x">' + ACTION + '</define>'),
            other_define=dict(events='<define type="group" id="g"/>'),
            group_target=dict(events=event('<action><target type="group" ref="g"/></action>')),
            unknown_rid=dict(events=event('<action><target type="company" rid="0000"/></action>')),
            effect_for_each=dict(events=event('<action><target type="economy"/><randomize type="effect" for_each="business"/></action>')),
            action_for_each=dict(events=event('<randomize type="action" for_each="company"/>')),
            random_in_array=dict(events=event('<action><target type="economy"/><randomize type="target" for_each="business"/></action>')),
            scale_on_company=dict(events=event('<action><target type="company" rid="1801"/>' + effect.format(on='marketscale', days='') + '</action>')),
            sales_on_economy=dict(events=event('<action><target type="economy"/>' + effect.format(on='sales', days='') + '</action>')),
            zero_days=dict(events=event('<action><target type="economy"/>' + effect.format(on='trend', days=' days="0"') + '</action>')),
            missing_days=dict(events=event('<action><target type="economy"/>' + effect.format(on='trend', days='') + '</action>')),
            empty_table=dict(events=event('<randomize type="action"/>')),
            zero_weight=dict(events=event('<randomize type="action"><branch weight="0"/></randomize>')),
            ignored_randomize=dict(events=event('<action><randomize type="action"/></action>')),
            event_ref=dict(events=event('<randomize type="action"><branch><event ref="e1"/></branch></randomize>')),
            stray_element=dict(companies=company + '<sector id="1"/>'),
            two_descriptions=dict(events=event('<action><description>a</description><description>b</description></action>')),
        )
        for name, kwargs in cases.items():
            with self.subTest(name), self.assertRaises(ValueError):
                prepare(**kwargs)
        with self.assertRaises(ValueError):
            prepare(extra={DIR + '/typelist.xml': b'<?xml version="1.0" encoding="Shift_JIS"?><!DOCTYPE x><companies/>'})


class BundledStockMarket(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.catalog, cls.artifacts = bundled.prepare()

    def test_bundled_section_is_inert_ordered_and_server_browser_identical(self):
        market = self.catalog['stockMarket']
        self.assertEqual(dict(businessTypes=39, companies=71, events=9), market['counts'])
        self.assertEqual(stock.STATUS, market['status'])
        self.assertEqual(json.loads(self.artifacts['catalog.json'])['stockMarket'], market)
        self.assertEqual(check.ROOT.joinpath('src/FreeTrain.Online.Content/bundled-v2.json').read_bytes(), self.artifacts['catalog.json'])

    def test_preparation_check_binds_review_fixtures_and_text_overlay(self):
        result = check.check()
        self.assertEqual(82, result['fixtureCases'])
        self.assertEqual(dict(additions=2, entries=129, excluded=3, p801Rows=127, retained=1, translated=124), result['overlay'])


if __name__ == '__main__':
    unittest.main()
