#!/usr/bin/env python3
"""Read-only P8-14 check of the seeded stock-economy year traces.

An independent model of the ExAV stock economy runs each recorded seed from world
creation (Y1-04-01 08:00) for more than a year across April and compares every
recorded day, month start and final state. The model imports no production,
client or content-compiler code. It reuses the P8-02 oracle's source arithmetic
(trends, apply, company accounts, schedule calendar) and reads the hash-checked
Shift_JIS stock data itself; draws come from its own port of the frozen seeded
subtractive generator with the per-world stream seed derivation. It never writes
expectations: the checked-in record is authored separately and only compared here.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-stock-traces.json'
SPEC = importlib.util.spec_from_file_location('economy_fixtures', ROOT / 'scripts/economy-fixtures.py')
oracle = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(oracle)
require, trunc, tdiv, wrap = oracle.require, oracle.trunc, oracle.tdiv, oracle.wrap
DAY, START = oracle.DAY, oracle.START
STREAMS = ('stock-economy', 'stock-effects', 'stock-tables')
EVENT_SPANS = '1,2,4,8,10,20,30'   # bundled plugin.xml <eventSpans> (P8-01/P8-13)
UNIT, LOG = 100, 31
MODULUS = 2147483647


# --- Seeded generator (System.Random's seeded subtractive algorithm) --------------
class Generator:
    """Every intermediate is unchecked Int32, as in the C# source: most derived
    stream seeds exceed 161,803,398, so the initial differences wrap."""
    def __init__(self, seed):
        table = [0] * 56
        previous = wrap(161803398 - (MODULUS if seed == -2**31 else abs(seed)))
        table[55] = previous; current = 1
        for i in range(1, 55):
            slot = 21 * i % 55
            table[slot] = current
            current = wrap(previous - current)
            if current < 0: current = wrap(current + MODULUS)
            previous = table[slot]
        for _ in range(4):
            for i in range(1, 56):
                table[i] = wrap(table[i] - table[1 + (i + 30) % 55])
                if table[i] < 0: table[i] = wrap(table[i] + MODULUS)
        self.values, self.index, self.samples = table[1:], 0, 0

    def sample(self):
        v = wrap(self.values[self.index] - self.values[(self.index + 21) % 55])
        if v == MODULUS: v -= 1
        if v < 0: v = wrap(v + MODULUS)
        self.values[self.index] = v; self.index = (self.index + 1) % 55; self.samples += 1
        return v

    def next(self, bound):
        require(bound >= 0, 'Negative bound')
        return int(self.sample() * (1.0 / MODULUS) * bound)

    def state(self):
        return [self.index] + self.values


def stream_seed(seed, stream):
    raw = hashlib.sha256(f'freetrain.random-streams.v1\n{seed}\n{stream}'.encode()).digest()
    return int.from_bytes(raw[:4], 'little', signed=True) & 0x7FFFFFFF


class Draws:
    """The oracle's draw interface (int/two) backed by seeded generators."""
    def __init__(self, seed):
        self.streams = {s: Generator(stream_seed(seed, s)) for s in STREAMS}

    def int(self, stream, bound):
        return self.streams[stream].next(bound)

    def two(self, stream, half):
        a = self.int(stream, half + 1)
        return a - self.int(stream, half + 1)


# --- Content ---------------------------------------------------------------------
def content():
    types, companies, events = oracle.stock_data()   # hash-checked against the P8-01 review
    raw = (ROOT / 'content/bundled-v2/source/trunk' / oracle.STOCK / 'companies.xml').read_bytes()
    root = ET.fromstring(raw.decode('cp932').split('?>', 1)[1])
    capital = {c.get('id'): int(c.find('performance').get('capital')) for c in root.iter('company')}
    require([c['id'] for c in companies] == list(capital), 'Company order drift')
    slots = [[] for _ in range(8)]
    for d in events.iter('define'):
        if d.get('type') == 'event':
            slots[int(d.find('frequency').text.strip())].append(d)
    return types, companies, capital, slots


def candle(v): return dict(start=v, high=v, low=v, end=v)
def merge_price(c, p):
    c['end'] = p; c['high'] = max(c['high'], p); c['low'] = min(c['low'], p)
def merge(c, o):
    c['end'] = o['end']; c['high'] = max(c['high'], o['high']); c['low'] = min(c['low'], o['low'])


# --- Model -----------------------------------------------------------------------
class Model:
    def __init__(self, seed, created):
        self.types_c, self.companies_c, self.capital, self.slots = content()
        self.spans = oracle.spans(EVENT_SPANS)
        self.rnd = Draws(seed)
        t = lambda h, days: oracle.make_trend(self.rnd, self.rnd.two('stock-economy', h), self.rnd.two('stock-economy', h), days)
        # Draw order (ECON-D020): economy trend, eight event dates, business trends.
        self.economy = t(500, 90)
        seed_day = (created - START) // DAY + 1   # ECON-D037: the source day-of-month at creation
        self.next = [seed_day + self.rnd.int('stock-economy', self.spans[k]) for k in range(8)]
        self.types = [dict(c=d, scale=d['scale'], trend=t(d['amp'] * 100000 // 2, d['cycle'] // 2)) for d in self.types_c]
        self.type_of = {d['id']: x for d, x in zip(self.types_c, self.types)}
        self.companies = []
        for d in self.companies_c:
            share = min(d['share'], d['total'])
            c = dict(c=d, type=self.type_of[d['type']], capital=self.capital[d['id']], sales=d['sales'],
                     **{k: d[k] for k in ('brand', 'marketing', 'quality', 'rationality', 'development')},
                     total=d['total'], inMarket=d['total'] - share, owned=0, spent=0, dividend=10.0, price=10000, proper=10000,
                     trend=dict(current=0, target=0, turning=0, velocity=0.0, acceleration=0.0, steps=0),
                     today=candle(0), daily=[candle(0) for _ in range(LOG)], monthly=[candle(0) for _ in range(LOG)])
            self.companies.append(c)
            self.reprice(c)
            self.set_params(c['trend'], 0, 5)
        self.accounts()
        # ECON-D040: today and every daily/monthly slot open at the opening price
        # after runEconomy, not at ExAV's StockPrice(0).
        for c in self.companies:
            p = tdiv(c['price'], UNIT)
            c['today'] = candle(p)
            c['daily'] = [candle(p) for _ in range(LOG)]; c['monthly'] = [candle(p) for _ in range(LOG)]

    # Trend.setParams / setGap
    @staticmethod
    def set_params(t, reasonable, days):
        t['target'] = oracle.clamp_level(reasonable); oracle.aim(t); t['steps'] = oracle.steps_for(days)

    def set_price(self, c, p):
        c['price'] = p; merge_price(c['today'], tdiv(p, UNIT))

    def reprice(self, c):
        p = oracle.apply_level(c['trend']['current'], c['proper'])
        p = oracle.apply_level(c['type']['trend']['current'], p)
        p = oracle.apply_level(self.economy['current'], p, c['type']['c']['depend'] / 10.0)
        self.set_price(c, wrap(p))

    def accounts(self):
        totals = {}
        for c in self.companies:
            a = totals.setdefault(id(c['type']), [0, 0])
            a[0] += c['sales']; a[1] += trunc(c['sales'] * oracle.company_score(c, c['type']['c']))
        for c in self.companies:
            tp = c['type']; supplied, scores = totals[id(tp)]
            t = dict(tp['c'], scale=tp['scale'])
            levels = dict(company=c['trend']['current'], type=tp['trend']['current'], economy=self.economy['current'])
            r = oracle.company_accounts(c, t, supplied, scores, levels, c['price'], True)
            c['dividend'] = r['dividendU']; c['proper'] = r['properPriceU']
            self.set_price(c, r['priceU'])
            tr = c['trend']; tr['target'] = 0; tr['current'] = oracle.clamp_level(tr['current'] - r['gap']); tr['steps'] = oracle.steps_for(15)

    def progress(self):
        oracle.progress(self.economy)
        for tp in self.types: oracle.progress(tp['trend'])
        for c in self.companies:
            oracle.progress(c['trend']); self.reprice(c)

    def new_day(self, day_of_month):
        for c in self.companies:
            start = c['today']['end']
            merge(c['daily'][0], c['today']); merge(c['monthly'][0], c['today'])
            c['today'] = candle(start)
            c['daily'] = [candle(start)] + c['daily'][:-1]
            if day_of_month == 1: c['monthly'] = [candle(start)] + c['monthly'][:-1]

    # --- Events (EventManager, EconomicalEvent), read from the XML ---------------
    def fire(self, t):
        fired = []
        day = (t - START) // DAY
        for f in range(1, 8):
            if self.next[f] <= day and self.slots[f]:
                e = self.slots[f][self.rnd.int('stock-economy', len(self.slots[f]))]
                self.actions(e)
                self.next[f] += self.spans[f] + self.rnd.two('stock-economy', self.spans[f] // 2)
                follow = e.find('follow_events')
                if follow is not None: self.actions(follow)
                fired.append([f, e.get('id')])
        return fired

    def branch(self, node):
        branches = [b for b in node if b.tag == 'branch']
        weights = [int(b.get('weight', '1')) for b in branches]
        return branches[oracle.pick_branch(weights, self.rnd.int('stock-tables', sum(weights)))]

    def actions(self, node):
        for a in node:
            if a.tag == 'action': self.action(a)
            elif a.tag == 'randomize': self.actions(self.branch(a))

    @staticmethod
    def targets_of(node): return [c for c in node if c.tag == 'target' or (c.tag == 'randomize' and c.get('type') == 'target')]
    @staticmethod
    def effects_of(node): return [c for c in node if c.tag == 'effect' or (c.tag == 'randomize' and c.get('type') == 'effect')]

    def action(self, node):
        targets = self.targets_of(node)
        for e in self.effects_of(node): self.effect(e, targets)

    def resolve(self, targets):
        out = []
        for t in targets:
            if t.tag == 'target':
                out.append(('economy', None) if t.get('type') == 'economy' else (t.get('type'), t.get('rid')))
            elif t.get('for_each') == 'company':
                out.append(('company', self.companies[self.rnd.int('stock-tables', len(self.companies))]['c']['id']))
            elif t.get('for_each') == 'business':
                out.append(('business', self.types[self.rnd.int('stock-tables', len(self.types))]['c']['id']))
            else:
                out.extend(self.resolve(self.targets_of(self.branch(t))))
        return out

    def effect(self, e, targets):
        if e.tag == 'randomize':
            for x in self.effects_of(self.branch(e)): self.effect(x, targets)
            return
        resolved = self.resolve(targets)   # every effect enumerates its targets again
        v = float(e.get('value'))
        v += self.rnd.two('stock-effects', 100) * float(e.get('dispersion')) / 100
        field, ratio = e.get('on'), e.get('by') == 'ratio'
        for kind, rid in resolved:
            if field == 'trend':
                tr = self.economy if kind == 'economy' else (self.type_of[rid] if kind == 'business' else self.company(rid))['trend']
                n = tr['target'] + 100000
                n = trunc(v * n) if ratio else trunc(v + n)
                self.set_params(tr, n - 100000, int(e.get('days')))
            elif field == 'marketscale':
                tp = self.type_of[rid]; tp['scale'] = trunc(tp['scale'] * v) if ratio else trunc(tp['scale'] + v)
            else:
                c = self.company(rid); key = {'stocktotal': 'total'}.get(field, field)
                require(field != 'stockshare', 'Unbundled share effect')
                c[key] = trunc(c[key] * v) if ratio else trunc(c[key] + v)

    def company(self, rid): return next(c for c in self.companies if c['c']['id'] == rid)

    # --- Updates (Economy.onMajorUpdate / onMinorUpdate) ---------------------------
    def update(self, t):
        fired = []
        h = oracle.hour(t)
        if h == 1:
            _, _, d = oracle.date(t)
            self.new_day(d); fired = self.fire(t)
            if d == 1: self.accounts()
        self.progress()
        return fired

    # --- Canonical integer vector: doubles as their IEEE-754 bit patterns ---------
    def vector(self):
        bits = lambda d: struct.unpack('<q', struct.pack('<d', d))[0]
        trend = lambda t: [t['current'], t['turning'], t['target'], bits(t['velocity']), t['steps']]
        out = trend(self.economy) + list(self.next)
        for tp in self.types: out += [tp['scale']] + trend(tp['trend'])
        for c in self.companies:
            out += [c['capital'], c['sales'], c['brand'], c['marketing'], c['quality'], c['rationality'], c['development']]
            out += trend(c['trend']) + [c['total'], c['inMarket'], c['owned'], c['spent'], bits(c['dividend']), c['price'], c['proper']]
            for k in [c['today']] + c['daily'] + c['monthly']: out += [k['start'], k['high'], k['low'], k['end']]
        return out

    def digest(self):
        return hashlib.sha256(','.join(map(str, self.vector())).encode()).hexdigest()

    def prices(self): return [c['price'] for c in self.companies]


def trace(seed, created, until):
    """Day rows hash every update of that day; month rows list unit prices after the 01:00 update."""
    m = Model(seed, created)
    trend = lambda t: {k: t[k] for k in ('current', 'turning', 'target', 'velocity', 'steps')}
    out = dict(seed=seed, createdAt=oracle.text(created), until=oracle.text(until),
               creation=dict(digest=m.digest(), economy=trend(m.economy), nextEventDays=list(m.next), prices=m.prices()),
               days=[], months=[])
    day, h, updates = None, hashlib.sha256(), 0
    t = created - created % 60 + 60
    while t <= until:
        if oracle.hour(t) % 6 in (1, 4) and t % 60 == 0:
            label = oracle.text(t).split(' ')[0]
            if label != day:
                if day: out['days'][-1]['digest'] = h.hexdigest()
                day, h = label, hashlib.sha256(); out['days'].append(dict(day=label, updates=0, events=[]))
            out['days'][-1]['events'] += m.update(t)
            out['days'][-1]['updates'] += 1; updates += 1
            h.update((','.join(map(str, m.vector())) + '\n').encode())
            if oracle.hour(t) == 1 and oracle.date(t)[2] == 1:
                out['months'].append(dict(at=oracle.text(t), prices=m.prices(), dividends=[c['dividend'] for c in m.companies]))
        t += 60
    out['days'][-1]['digest'] = h.hexdigest()
    out['final'] = dict(updates=updates, digest=m.digest(), nextEventDays=list(m.next), prices=m.prices(),
                        economy=trend(m.economy),
                        samples={s: g.samples for s, g in m.rnd.streams.items()},
                        streams={s: hashlib.sha256(','.join(map(str, g.state())).encode()).hexdigest() for s, g in m.rnd.streams.items()})
    return out


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-14' and doc['status'] == 'independent-seeded-traces', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    fixtures_raw = oracle.FIXTURES.read_bytes()
    require(hashlib.sha256(fixtures_raw).hexdigest() == doc['fixturesSha256'], 'P8-02 fixture hash drift')
    require(Generator(0).sample() == doc['generatorCheck']['seed0First'], 'Generator vector drift')
    require(len(doc['traces']) >= 2 and len({t['seed'] for t in doc['traces']}) == len(doc['traces']), 'Seed coverage drift')
    events = 0
    for t in doc['traces']:
        created, until = oracle.minute(t['createdAt']), oracle.minute(t['until'])
        require(created == START and until - created >= 365 * DAY and any(m['at'].endswith('-04-01 01:00') and m['at'] > t['createdAt'] for m in t['months']),
                'Trace does not span a year across April: ' + str(t['seed']))
        actual = trace(t['seed'], created, until)
        for key in ('creation', 'days', 'months', 'final'):
            require(oracle.equal(actual[key], t[key]), f'Trace mismatch: seed {t["seed"]} {key}')
        events += sum(len(d['events']) for d in t['days'])
    require(doc == original, 'Evaluator mutated input')
    return dict(traces=len(doc['traces']), days=sum(len(t['days']) for t in doc['traces']),
                updates=sum(t['final']['updates'] for t in doc['traces']), events=events)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
