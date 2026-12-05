"""P8-13: prepare the stock market's bundled data into the stable catalog.

Mirrors the pinned ExAV loaders (StockMarketConfig.init, Economy.init/onNewWorld/
loadData, BusinessType/Company constructors, EventManager.loadData and the
EconomicalEvent/RandomTable parsers) without executing any of them. The result is
inert, ordered data: business types, companies and events in manifest load order
with their source identities (ECON-D020/D021). Content that the source would
reject, crash on or silently ignore fails preparation instead (ECON-D022), so the
runtime never meets a structure the bundled data does not contain.
"""
import hashlib
import re
import xml.etree.ElementTree as ET

PLUGIN = 'jp.co.tripod.chiname.financial.stockmarket'
MENU = '{7DA77890-54E8-43EB-C477-F9B7C7F6F31C}'
STATUS = 'prepared; gameplay-unavailable'
# StockMarketConfig defaults; eventSpans parsing overwrites slots 1..6 only.
DEFAULT_SPANS = (0, 30, 20, 10, 8, 4, 2, 1)
DEFAULT_HOURS = (9, 17)
INT32 = (-2**31, 2**31 - 1)
INT64 = (-2**63, 2**63 - 1)
SAFE = 2**53 - 1                         # JSON numbers stay exact in the browser
TREND_RANGE = 100000                     # Trend.RANGE
UPDATES_PER_DAY = 6                      # Trend.uptimes in calcStepCount
STEP_COEFF = 10                          # Trend.COEFF
FIELDS = ('trend', 'marketscale', 'capital', 'sales', 'brand', 'marketing', 'quality',
          'rationality', 'development', 'stocktotal', 'stockshare')
# SingleTarget's getters: economy only has a trend; marketscale reads the business;
# every other field reads the company. Other pairs read NullType/Company.Null or a
# null Hashtable key in the source, so they are rejected here.
FIELDS_FOR = {'economy': {'trend'}, 'business': {'trend', 'marketscale'},
              'company': set(FIELDS) - {'marketscale'}}
INTEGER = re.compile(r'\s*[+-]?\d+\s*\Z')
DECIMAL = re.compile(r'-?\d+(?:\.\d+)?\Z')


def require(ok, message):
    if not ok:
        raise ValueError('Stock market content: ' + message)


def integer(text, what, bounds=INT32):
    require(isinstance(text, str) and INTEGER.match(text), 'invalid integer for ' + what + ': ' + repr(text))
    value = int(text)
    require(bounds[0] <= value <= bounds[1], 'out of range ' + what + ': ' + text)
    return value


def int64(text, what):
    value = integer(text, what, INT64)
    require(abs(value) <= SAFE, 'value exceeds exact JSON range ' + what + ': ' + text)
    return value


def decimal(text, what):
    # double.Parse accepts more forms; only plain decimals have identical binary64 values here.
    require(isinstance(text, str) and DECIMAL.match(text), 'invalid decimal for ' + what + ': ' + repr(text))
    return float(text)


def steps(days):
    """Trend.calcStepCount in C# Int32 arithmetic; zero steps divide by zero (ECON-D022)."""
    first = days * UPDATES_PER_DAY
    require(INT32[0] <= first * first <= INT32[1], 'trend step count overflows Int32 for days ' + str(days))
    return first * first // STEP_COEFF


def nonzero_steps(days, what):
    require(steps(days) > 0, 'zero trend steps (ECON-D022) for ' + what)
    return days


def document(raw, path):
    """XmlDocument.Load of a data file: declared encoding, no DTD/entities."""
    head = raw[:200]
    match = re.match(rb'<\?xml[^>]*encoding\s*=\s*["\']([^"\']+)["\']', head.lstrip(b'\xef\xbb\xbf'))
    require(match is not None, 'missing XML declaration encoding in ' + path)
    encoding = match.group(1).decode('ascii')
    codec = {'shift_jis': 'cp932', 'utf-8': 'utf-8-sig'}.get(encoding.lower())
    require(codec is not None, 'unsupported data encoding ' + encoding + ' in ' + path)
    require(b'<!DOCTYPE' not in raw and b'<!ENTITY' not in raw, 'DTD or entity in ' + path)
    text = raw.decode(codec)
    return encoding, ET.fromstring(text.split('?>', 1)[1])


def child(node, tag, what):
    rows = [c for c in node if c.tag == tag]
    require(len(rows) == 1, 'expected one <' + tag + '> in ' + what)
    return rows[0]


def attribute(node, name, what):
    value = node.get(name)
    require(value is not None, 'missing ' + name + ' in ' + what)
    return value


def inner_text(node):
    # XmlElement.InnerText concatenates descendant text; the parser drops comments.
    return ''.join(node.itertext())


def business_type(node, file):
    identity, name = attribute(node, 'id', 'business'), attribute(node, 'name', 'business')
    what = 'business ' + identity
    require(set(c.tag for c in node) <= {'account', 'market', 'weight'}, 'unknown element in ' + what)
    account, market, weight = (child(node, t, what) for t in ('account', 'market', 'weight'))
    cycle = integer(attribute(market, 'cycle', what), what + ' cycle')
    amplitude = integer(attribute(market, 'amplitude', what), what + ' amplitude')
    # Trend.randomGenerate(amp*RANGE/2, amp*RANGE/2, cycle/2): Next2D needs a
    # non-negative Int32 half range and cycle/2 needs nonzero trend steps.
    require(0 <= amplitude * TREND_RANGE <= INT32[1], 'amplitude outside the Next2D range in ' + what)
    nonzero_steps(int(cycle / 2), what + ' cycle')
    return dict(id=identity, name=name, file=file,
                accountFixed=decimal(attribute(account, 'fixed', what), what + ' fixed'),
                marketScale=int64(attribute(market, 'scale', what), what + ' scale'),
                cycle=cycle, amplitude=amplitude,
                exDependency=integer(attribute(market, 'ex_dependency', what), what + ' ex_dependency'),
                progressivity=integer(attribute(market, 'progressivity', what), what + ' progressivity'),
                weights={k: integer(attribute(weight, k, what), what + ' weight ' + k)
                         for k in ('brand', 'marketing', 'quality')})


def company(node, file, types):
    identity, name = attribute(node, 'id', 'company'), attribute(node, 'name', 'company')
    what = 'company ' + identity
    kind = attribute(node, 'type', what)
    # Company's constructor prices the stock through its type's trend, so the
    # type must already be loaded (an unknown type throws in the source).
    require(kind in types, 'company type not loaded before ' + what + ': ' + kind)
    require(set(c.tag for c in node) <= {'performance', 'capacity', 'stock'}, 'unknown element in ' + what)
    performance, capacity, stock = (child(node, t, what) for t in ('performance', 'capacity', 'stock'))
    return dict(id=identity, name=name, type=kind, file=file,
                capital=int64(attribute(performance, 'capital', what), what + ' capital'),
                sales=int64(attribute(performance, 'sales', what), what + ' sales'),
                capacity={k: integer(attribute(capacity, k, what), what + ' ' + k)
                          for k in ('brand', 'marketing', 'quality', 'rationality', 'development')},
                stock={k: integer(attribute(stock, k, what), what + ' stock ' + k) for k in ('total', 'share')})


class Events:
    """EconomicalEvent grammar as the source parser reads it, in declaration order."""

    def __init__(self, businesses, companies):
        self.rids = {'business': businesses, 'company': companies}

    def branches(self, node, parse, allowed, what):
        rows = []
        for c in node:
            require(c.tag == 'branch', 'unsupported <' + c.tag + '> in random table of ' + what)
            # Branch parsers skip other elements; reject them rather than drop meaning.
            require(all(b.tag in allowed for b in c), 'unsupported element in a branch of ' + what)
            weight = c.get('weight')
            weight = 1 if weight is None else integer(weight, what + ' branch weight')
            require(weight >= 1, 'branch weight below 1 in ' + what)
            rows.append(dict(weight=weight, **parse(c, what)))
        require(rows, 'empty random table in ' + what)  # BranchedTable.select returns null
        require(sum(r['weight'] for r in rows) <= INT32[1], 'random table weight overflow in ' + what)
        return rows

    def targets(self, node, what):
        rows = []
        for c in node:
            if c.tag == 'target':
                kind = attribute(c, 'type', what + ' target')
                if kind == 'economy':
                    rows.append(dict(kind='economy'))
                    continue
                require(kind in self.rids, 'unsupported target type ' + kind + ' in ' + what)
                rid = attribute(c, 'rid', what + ' target')
                # The source silently resolves an unknown rid to NullType/Company.Null.
                require(rid in self.rids[kind], 'unknown ' + kind + ' rid ' + rid + ' in ' + what)
                require(not list(c), 'unsupported nested target in ' + what)
                rows.append(dict(kind=kind, rid=rid))
            elif c.tag == 'randomize' and attribute(c, 'type', what + ' randomize') == 'target':
                each = c.get('for_each')
                if each is not None:
                    require(each in ('business', 'company'), 'invalid for_each ' + each + ' in ' + what)
                    require(not list(c), 'ignored branches under for_each in ' + what)
                    rows.append(dict(kind='randomTarget', forEach=each))
                else:
                    rows.append(dict(kind='randomTarget', branches=self.branches(
                        c, lambda b, w: dict(targets=self.targets(b, w)), {'target', 'randomize'}, what)))
        # ArrayedTarget enumerates its elements as SingleTargets; a random table
        # beside another target throws InvalidCastException in SingleEffect.apply.
        require(len(rows) <= 1 or all(r['kind'] != 'randomTarget' for r in rows),
                'random target inside a target array in ' + what)
        return rows

    def effects(self, node, what):
        rows = []
        for c in node:
            if c.tag == 'effect':
                field = attribute(c, 'on', what + ' effect')
                require(field in FIELDS, 'invalid effect field ' + field + ' in ' + what)
                by = attribute(c, 'by', what + ' effect')
                require(by in ('ratio', 'absolute'), 'invalid effect by ' + by + ' in ' + what)
                # An <effect weight> attribute is ignored by the source (ECON-D021).
                row = dict(kind='effect', field=field, by=by,
                           value=decimal(attribute(c, 'value', what + ' effect'), what + ' value'),
                           dispersion=decimal(attribute(c, 'dispersion', what + ' effect'), what + ' dispersion'),
                           days=None)
                if field == 'trend':
                    row['days'] = nonzero_steps(integer(attribute(c, 'days', what + ' effect'), what + ' days'),
                                                what + ' trend effect')
                rows.append(row)
            elif c.tag == 'randomize' and attribute(c, 'type', what + ' randomize') == 'effect':
                require(c.get('for_each') is None, 'for_each outside a target table in ' + what)
                rows.append(dict(kind='randomEffect', branches=self.branches(
                    c, lambda b, w: dict(effects=self.effects(b, w)), {'effect', 'randomize'}, what)))
        return rows

    def kinds(self, targets):
        out = set()
        for t in targets:
            if t['kind'] != 'randomTarget':
                out.add(t['kind'])
            elif 'forEach' in t:
                out.add(t['forEach'])
            else:
                for b in t['branches']:
                    out |= self.kinds(b['targets'])
        return out

    def check_fields(self, effects, kinds, what):
        for e in effects:
            if e['kind'] == 'effect':
                for k in kinds:
                    require(e['field'] in FIELDS_FOR[k], e['field'] + ' does not apply to ' + k + ' in ' + what)
            else:
                for b in e['branches']:
                    self.check_fields(b['effects'], kinds, what)

    def action(self, node, what):
        allowed = {'target', 'effect', 'randomize', 'description'}
        require(set(c.tag for c in node) <= allowed, 'unsupported element in action of ' + what)
        for c in node:
            if c.tag == 'randomize':
                require(c.get('type') in ('target', 'effect'), 'ignored randomize type in action of ' + what)
        targets, effects = self.targets(node, what), self.effects(node, what)
        self.check_fields(effects, self.kinds(targets), what)
        descriptions = [c for c in node if c.tag == 'description']
        # SelectSingleNode("description") reads the first one only.
        require(len(descriptions) <= 1, 'several descriptions in action of ' + what)
        return dict(kind='action', targets=targets, effects=effects,
                    description=inner_text(descriptions[0]) if descriptions else None)

    def actions(self, node, what, ignore=()):
        rows = []
        for c in node:
            if c.tag == 'action':
                rows.append(self.action(c, what))
            elif c.tag == 'randomize':
                # ArrayedAction reads every <randomize> as an action table; its
                # type attribute is not consulted and for_each throws.
                require(c.get('for_each') is None, 'for_each outside a target table in ' + what)
                rows.append(dict(kind='randomAction', branches=self.branches(
                    c, lambda b, w: dict(actions=self.actions(b, w)), {'action', 'randomize'}, what)))
            else:
                require(c.tag in ignore, 'unsupported <' + c.tag + '> in ' + what)
        return rows

    def event(self, node, file):
        identity = attribute(node, 'id', 'event define')
        what = 'event ' + identity
        frequencies = [c for c in node if c.tag == 'frequency']
        require(len(frequencies) == 1, 'expected one <frequency> in ' + what)
        frequency = integer(inner_text(frequencies[0]), what + ' frequency')
        require(0 <= frequency <= 7, 'frequency outside 0..7 in ' + what)
        follows = [c for c in node if c.tag == 'follow_events']
        require(len(follows) <= 1, 'several <follow_events> in ' + what)
        return dict(id=identity, file=file, frequency=frequency,
                    actions=self.actions(node, what, ignore=('frequency', 'follow_events')),
                    followEvents=self.actions(follows[0], what + ' follow_events') if follows else None)


def spans(text):
    """StockMarketConfig.init's eventSpans parser: last term backwards into slots 1..6."""
    slots = list(DEFAULT_SPANS)
    terms = text.strip().split(',')
    n, i = len(terms) - 1, 1
    while n >= 0 and i < 7:
        term = terms[n]; n -= 1
        require(term != '', 'empty eventSpans term')         # t[l-1] throws in the source
        scale = {'y': 365, 'm': 30, 'd': 1}.get(term[-1].lower())
        value = integer(term[:-1] if scale else term, 'eventSpans term') * (scale or 1)
        require(0 <= value <= INT32[1], 'eventSpans term outside Random.Next range: ' + term)
        slots[i] = value; i += 1
    return slots


def settings(declaration):
    nodes = [c for c in declaration['children'] if c['tag'] == 'settings']
    require(len(nodes) == 1, 'expected one <settings> in the StockMarket contribution')
    hours, span_text, slots = list(DEFAULT_HOURS), None, list(DEFAULT_SPANS)
    for node in nodes[0]['children']:
        if node['tag'] == 'businessHour':
            for k, key in enumerate(('open', 'close')):
                if key in node['attributes']:
                    hours[k] = min(24, max(0, integer(node['attributes'][key], 'businessHour ' + key)))
        elif node['tag'] == 'eventSpans':
            span_text = node['text']
            slots = spans(span_text)
        else:
            raise ValueError('Stock market content: unsupported setting ' + node['tag'])
    return dict(businessHour=dict(open=hours[0], close=hours[1]),
                eventSpans=dict(text=span_text, slots=slots),
                debug=any(c['tag'] == 'debug' for c in declaration['children']))


def prepare(contributions, files, resolve):
    """Build the catalog's `stockMarket` section from the prepared manifest declaration."""
    menu = [c for c in contributions if c['pluginId'] == PLUGIN and c['id'] == MENU]
    require(len(menu) == 1 and menu[0]['type'] == 'menu', 'missing StockMarket menu contribution')
    declaration, manifest = menu[0]['declaration'], menu[0]['sourcePath']
    directory = manifest.rsplit('/', 1)[0]
    data = [c for c in declaration['children'] if c['tag'] == 'data']
    require(data, 'no <data> files in the StockMarket contribution')
    types, companies, events, loaded = [], [], [], []
    for node in data:
        name = node['attributes'].get('file')
        require(name, 'missing data file name')
        path = resolve(files, directory, name)
        raw = files[path]
        encoding, root = document(raw, path)
        record = dict(file=name, path=path, sourceSha256=hashlib.sha256(raw).hexdigest(), encoding=encoding,
                      root=root.tag, businessTypes=0, companies=0, events=0)
        if root.tag == 'companies':
            for c in root:
                if c.tag == 'business':
                    types.append(business_type(c, name)); record['businessTypes'] += 1
                elif c.tag == 'company':
                    companies.append(company(c, name, {t['id'] for t in types}))
                    record['companies'] += 1
                else:
                    raise ValueError('Stock market content: unsupported <' + c.tag + '> in ' + path)
        elif root.tag == 'events':
            # EventManager.loadData clears every frequency list per <events> document.
            events = []
            for c in root:
                require(c.tag == 'define' and attribute(c, 'type', 'define') == 'event',
                        'unsupported <' + c.tag + '> in ' + path)
                events.append((c, name)); record['events'] += 1
        else:
            raise ValueError('Stock market content: unsupported data root ' + root.tag + ' in ' + path)
        loaded.append(record)
    for key, rows in (('business type', types), ('company', companies)):
        ids = [r['id'] for r in rows]
        require(len(ids) == len(set(ids)), 'duplicate ' + key + ' id')  # Hashtable.Add throws
    parser = Events({t['id'] for t in types}, {c['id'] for c in companies})
    events = [parser.event(node, file) for node, file in events]
    require(len({e['id'] for e in events}) == len(events), 'duplicate event id')
    referenced = {r['path'] for r in loaded}
    excluded = [dict(path=p, sourceSha256=hashlib.sha256(files[p]).hexdigest(),
                     reason='Not referenced by the StockMarket manifest (commented out); inert source-only data (ECON-D021).')
                for p in sorted(files) if p.startswith(directory + '/') and p.endswith('.xml')
                and p != manifest and p not in referenced]
    return dict(schemaVersion=1, status=STATUS, pluginId=PLUGIN, contributionId=MENU, sourcePath=manifest,
                decisions=['ECON-D020', 'ECON-D021', 'ECON-D022'],
                settings=settings(declaration), dataFiles=loaded, excludedFiles=excluded,
                counts=dict(businessTypes=len(types), companies=len(companies), events=len(events)),
                businessTypes=types, companies=companies, events=events)
