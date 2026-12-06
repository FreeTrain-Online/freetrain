#!/usr/bin/env python3
"""Read-only P8-18 check of the seeded multi-season stadium traces.

An independent model of the ExAV soccer stadium (StadiumStructure, Game,
PopulationImpl) runs each recorded seed from the stadium's completion minute for
more than two seasons and compares every callback minute and the final state. The
model imports no production, client or content-compiler code. It reuses the P8-02
oracle's source arithmetic (first fixtures, game day, opponents, calendar) and the
P8-14 model's port of the frozen seeded subtractive generator with the per-world
stream seed derivation; it adds the source callback queue (due minute, then
registration order), record timeouts, the +1 h/+3 h population phases, the 30-day
decay and the new-year reset. It never writes expectations: the checked-in record is
authored separately and only compared here.

ECON-D034: after every game the record lists the fixtures twice, as the port derives
them (unplayed games in scheduling order) and as the source's futureGames list
evolves under playGame's RemoveAt(0). Only the first is a production expectation.
"""
import argparse
import hashlib
import heapq
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-stadium-traces.json'


def _load(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


stock = _load('economy_stock_traces', 'scripts/economy-stock-traces.py')
oracle = stock.oracle
require, tdiv, DAY, START = oracle.require, oracle.tdiv, oracle.DAY, oracle.START
STREAM = 'stadium'
BASE = 10                      # PopulationImpl populs/enters at rest
DECAY, YEAR_RESET = 30 * DAY, 365 * DAY
RECORD_EFFECTIVE, RETURN_START, RETURN_END = 28 * DAY, 60, 180
# Canonical handler kinds of the state vector, in no particular source order.
KINDS = dict(decay=0, newYear=1, play=2, timeout=3, returnStart=4, returnEnd=5)


class Draws:
    """The oracle's draw interface (int/unit) on the seeded `stadium` stream."""
    def __init__(self, seed):
        self.generator = stock.Generator(stock.stream_seed(seed, STREAM))

    def int(self, stream, bound):
        require(stream == STREAM, 'Stadium draws use only the stadium stream')
        return self.generator.next(bound)

    def unit(self, stream):
        require(stream == STREAM, 'Stadium draws use only the stadium stream')
        return self.generator.sample() * (1.0 / stock.MODULUS)


class Season:
    """One stadium from its completion: the source objects and the clock queue."""
    def __init__(self, rnd, built, capacity=None):
        self.rnd, self.table = rnd, oracle.opponents(oracle.read('economy-fixtures.json'))
        price, cap = oracle.stadium_constants()
        self.capacity = capacity or cap
        self.queue, self.order = [], 0
        self.st = dict(strength=30, popularity=30, matches=0, wins=0, draws=0, capacity=self.capacity)
        self.base = self.entering = BASE
        self.games, self.past, self.source_fixtures, self.next_id = {}, [], [], 1
        # StadiumStructure constructor: decay registerRepeated, the price, the new-year
        # one-shot, then four fixtures (each Next(2) day/night before Next(18)).
        self.push(built + DECAY, 'decay')
        self.push(built + ((13 - oracle.date(built)[1]) * 30 + 5) * DAY, 'newYear')
        first = oracle.first_fixtures(built, rnd)
        for g in first:
            self.fixture(oracle.minute(g['at']), g['opponent'])
        self.built = dict(at=oracle.text(built), receipts=[dict(kind='spend', amount=price)],
                          fixtures=[dict(game=k + 1, at=g['at'], night=g['night'], opponent=g['opponent']) for k, g in enumerate(first)],
                          decayAt=oracle.text(built + DECAY), newYearAt=oracle.text(self.queue_due('newYear')))

    def push(self, due, kind, game=0):
        heapq.heappush(self.queue, (due, self.order, kind, game)); self.order += 1

    def queue_due(self, kind):
        return next(d for d, _, k, _ in self.queue if k == kind)

    def fixture(self, at, opponent):
        gid = self.next_id; self.next_id += 1
        self.games[gid] = dict(id=gid, opponent=opponent, at=at, result=None, pending=set())
        self.source_fixtures.append(gid)
        self.push(at, 'play', gid); self.games[gid]['pending'].add('play')
        return gid

    def fixtures(self):
        return [g for g in sorted(self.games) if self.games[g]['result'] is None]

    def release(self, gid, phase):
        g = self.games[gid]; g['pending'].discard(phase)
        if g['result'] is not None and not g['pending'] and gid not in self.past:
            del self.games[gid]

    # --- Callbacks ---------------------------------------------------------------
    def play(self, t, gid):
        g = self.games[gid]
        require(g['at'] == t and g['result'] is None, 'Game date drift')
        strength = self.st['strength']
        r = oracle.play(self.st, t, g['opponent'], self.rnd, self.table)
        hi, lo = r['scores']
        home, away = (lo, hi) if r['result'] == 'loss' else (hi, lo)
        g['result'] = dict(home=home, away=away, audience=r['audience'], returning=BASE)
        g['pending'].discard('play')
        self.entering = r['entering']
        self.past.append(gid)
        # The source removes futureGames[0] (ECON-D034 keeps it only as a witness).
        self.source_fixtures.pop(0)
        follow = self.fixture(oracle.minute(r['nextGame']['at']), r['nextGame']['opponent'])
        for phase, delay in (('timeout', RECORD_EFFECTIVE), ('returnStart', RETURN_START), ('returnEnd', RETURN_END)):
            self.push(t + delay, phase, gid); g['pending'].add(phase)
        return dict(event='game', game=gid, opponent=g['opponent'], branch=r['branch'], audience=r['audience'],
                    score=[home, away], result=r['result'], threshold=r['threshold'], strength=strength,
                    popularity=self.st['popularity'], record=[self.st['matches'], self.st['wins'], self.st['draws']],
                    receipts=[dict(kind=x['kind'], amount=x['amount']) for x in r['receipts']],
                    next=dict(game=follow, at=r['nextGame']['at'], opponent=r['nextGame']['opponent']),
                    population=[self.base, self.entering], fixtures=self.fixtures(), sourceFixtures=list(self.source_fixtures))

    def return_start(self, gid):
        g = self.games[gid]; returning = g['result']['audience'] // 3
        g['result']['returning'] = returning; self.base, self.entering = returning, BASE
        self.release(gid, 'returnStart')
        return dict(event='returnStart', game=gid, population=[self.base, self.entering])

    def return_end(self, gid):
        g = self.games[gid]; g['result']['returning'] = BASE; self.base = BASE
        self.release(gid, 'returnEnd')
        return dict(event='returnEnd', game=gid, population=[self.base, self.entering])

    def timeout(self, gid):
        self.past.remove(gid); self.release(gid, 'timeout')
        return dict(event='timeout', game=gid, past=list(self.past))

    def decay(self, t):
        self.st['popularity'] = max(0, self.st['popularity'] - 2); self.st['strength'] = max(0, self.st['strength'] - 2)
        self.push(t + DECAY, 'decay')   # a repeated timer re-queues after its handler
        return dict(event='decay', strength=self.st['strength'], popularity=self.st['popularity'])

    def new_year(self, t):
        label = [self.st['wins'], self.st['matches'] - self.st['wins'] - self.st['draws'], self.st['draws']]
        self.st.update(matches=0, wins=0, draws=0); self.push(t + YEAR_RESET, 'newYear')
        return dict(event='newYear', label=label)

    # StadiumStructure.reinforce / doPR: +10 capped at 100; the cost is spent regardless.
    def invest(self, action):
        key = dict(reinforce='strength', publicize='popularity')[action]
        self.st[key] = min(100, self.st[key] + 10)
        return dict(event=action, strength=self.st['strength'], popularity=self.st['popularity'],
                    receipts=[dict(kind='spend', amount=10_000_000)])

    def step(self, t, kind, gid):
        if kind == 'play': return self.play(t, gid)
        if kind == 'returnStart': return self.return_start(gid)
        if kind == 'returnEnd': return self.return_end(gid)
        if kind == 'timeout': return self.timeout(gid)
        if kind == 'decay': return self.decay(t)
        return self.new_year(t)

    # --- Canonical state ---------------------------------------------------------
    def vector(self):
        s = self.st
        out = [s['strength'], s['popularity'], s['matches'], s['wins'], s['draws'], self.base, self.entering, self.next_id]
        for gid in sorted(self.games):
            g = self.games[gid]; r = g['result']
            out += [gid, g['opponent'], g['at']] + ([r['home'], r['away'], r['audience'], r['returning']] if r else [-1, -1, -1, -1])
        out += [len(self.past)] + self.past
        for due, _, kind, gid in sorted(self.queue):
            out += [due, KINDS[kind], gid]
        return out

    def digest(self):
        return hashlib.sha256(','.join(map(str, self.vector())).encode()).hexdigest()


def investment_minutes(rule, built, until):
    """Owner investments by rule: every listed action at day/hour of each month, after that minute's callbacks."""
    out = []
    if not rule: return out
    y, mo, _ = oracle.date(built)
    while True:
        t = (y - 1) * oracle.YEAR + (oracle.CUM[mo - 1] + rule['day'] - 1) * DAY + rule['hour'] * 60
        if t > until: return out
        if t > built: out += [(t, a) for a in rule['actions']]
        y, mo = (y + 1, 1) if mo == 12 else (y, mo + 1)


def trace(seed, built, until, investments=None):
    """Minute rows list every stadium callback of the minute in queue order, then any owner
    investment of that minute, and digest the state after it."""
    m = Season(Draws(seed), built)
    plan = investment_minutes(investments, built, until)
    out = dict(seed=seed, builtAt=oracle.text(built), until=oracle.text(until), built=dict(m.built, digest=m.digest()), minutes=[])
    while (m.queue and m.queue[0][0] <= until) or plan:
        t = min(([m.queue[0][0]] if m.queue and m.queue[0][0] <= until else []) + [p[0] for p in plan[:1]])
        events = []
        while m.queue and m.queue[0][0] == t:
            _, _, kind, gid = heapq.heappop(m.queue)
            events.append(m.step(t, kind, gid))
        while plan and plan[0][0] == t:
            events.append(m.invest(plan.pop(0)[1]))
        out['minutes'].append(dict(at=oracle.text(t), events=events, digest=m.digest()))
    g = m.rnd.generator
    out['final'] = dict(strength=m.st['strength'], popularity=m.st['popularity'],
                        record=[m.st['matches'], m.st['wins'], m.st['draws']], population=[m.base, m.entering],
                        nextGame=m.next_id, fixtures=m.fixtures(), past=list(m.past), digest=m.digest(),
                        samples=g.samples, stream=hashlib.sha256(','.join(map(str, g.state())).encode()).hexdigest())
    return out


def p802_december(doc):
    """P8-02 `season-built-december` with its literal draws: both fixture lists after each game."""
    case = next(c for c in doc['groups']['stadiumSeason']['cases'] if c['id'] == 'season-built-december')
    i = case['input']; rnd = oracle.Stream({STREAM: i['draws']})
    m = Season(rnd, oracle.minute(i['builtAt'])); until = oracle.minute(i['until']); rows = []
    while m.queue and m.queue[0][0] <= until:
        t, _, kind, gid = heapq.heappop(m.queue); e = m.step(t, kind, gid)
        if kind == 'play':
            rows.append(dict(at=oracle.text(t), game=gid, fixtures=e['fixtures'], sourceFixtures=e['sourceFixtures']))
    rnd.finish()
    return rows


def events(doc_trace):
    return [e for row in doc_trace['minutes'] for e in row['events']]


def coverage(traces):
    """Paths the seeds must reach between them; the record states its counts."""
    table = oracle.opponents(oracle.read('economy-fixtures.json'))
    rows = [row for t in traces for row in t['minutes']]
    every = [e for row in rows for e in row['events']]
    played = [(oracle.minute(row['at']), e) for row in rows for e in row['events'] if e['event'] == 'game']
    games = [e for _, e in played]
    return dict(
        games=len(games),
        branches={b: sum(e['branch'] == b for e in games) for b in ('first', 'allDraws', 'record')},
        results={r: sum(e['result'] == r for e in games) for r in ('win', 'draw', 'loss')},
        capped=sum(e['audience'] == 40000 for e in games),
        negativeThreshold=sum((e['strength'] - table[e['opponent']][1]) < 0 and (e['strength'] - table[e['opponent']][1]) % 5 != 0 for e in games),
        decemberGaps=sum(oracle.minute(e['next']['at']) - t == 91 * DAY for t, e in played),
        newYears=sum(e['event'] == 'newYear' for e in every),
        decays=sum(e['event'] == 'decay' for e in every),
        strengthFloor=sum(e['event'] == 'decay' and e['strength'] == 0 for e in every),
        sharedGameMinutes=sum(sum(e['event'] == 'game' for e in row['events']) > 1 for row in rows),
        playAndTimeoutMinutes=sum({'game', 'timeout'} <= {e['event'] for e in row['events']} for row in rows),
        fixtureDivergence=sum(e['fixtures'] != e['sourceFixtures'] for e in games))


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-18' and doc['status'] == 'independent-seeded-traces', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    fixtures = oracle.FIXTURES.read_bytes()
    require(hashlib.sha256(fixtures).hexdigest() == doc['fixturesSha256'], 'P8-02 fixture hash drift')
    require(stock.Generator(0).sample() == doc['generatorCheck']['seed0First'], 'Generator vector drift')
    require(stock.stream_seed(0, STREAM) == doc['generatorCheck']['stadiumSeed0'], 'Stream seed drift')
    require(len(doc['traces']) >= 3 and len({t['seed'] for t in doc['traces']}) == len(doc['traces']), 'Seed coverage drift')
    for t in doc['traces']:
        built, until = oracle.minute(t['builtAt']), oracle.minute(t['until'])
        require(built >= START and oracle.minute(t['placedAt']) < built, 'Trace starts before the world: ' + str(t['seed']))
        resets = sum(e['event'] == 'newYear' for e in events(t))
        gaps = sum(e['event'] == 'game' and oracle.date(oracle.minute(r['at']))[1] == 12 for r in t['minutes'] for e in r['events'])
        require(until - built >= 2 * 365 * DAY and resets >= 2 and gaps >= 2, 'Trace does not span two seasons: ' + str(t['seed']))
        actual = trace(t['seed'], built, until, t.get('investments'))
        for key in ('built', 'minutes', 'final'):
            require(oracle.equal(actual[key], t[key]), f'Trace mismatch: seed {t["seed"]} {key}')
    decemberBuilt = [t for t in doc['traces'] if oracle.date(oracle.minute(t['builtAt']))[1] == 12]
    require(decemberBuilt and all(any(e['fixtures'] != e['sourceFixtures'] for e in events(t) if e['event'] == 'game') for t in decemberBuilt),
            'December-built trace lacks the ECON-D034 divergence')
    require(oracle.equal(p802_december(json.loads(fixtures)), doc['p802December']), 'P8-02 December fixture lists mismatch')
    require(oracle.equal(coverage(doc['traces']), doc['coverage']), 'Coverage drift')
    c = doc['coverage']
    require(all(c['branches'].values()) and all(c['results'].values()) and c['negativeThreshold'] and c['strengthFloor'] and
            c['sharedGameMinutes'] and c['playAndTimeoutMinutes'] and c['fixtureDivergence'], 'Coverage gap')
    require(doc == original, 'Evaluator mutated input')
    return dict(traces=len(doc['traces']), minutes=sum(len(t['minutes']) for t in doc['traces']),
                games=c['games'], events=sum(len(events(t)) for t in doc['traces']))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
