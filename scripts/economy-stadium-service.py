#!/usr/bin/env python3
"""Read-only P8-20 check of the stadium passenger-service prediction.

A real stadium serves station A through its special listener, and one train shuttles
between A and B. This independent model predicts, for every whole hour and every
train call from the train's deployment to the Saturday rotation after game 2, both
stations' demand, waiting passengers, boarding, unloading, transport logs and
fares, and the development plans that read those logs. It imports no production,
client or content-compiler code.

* The season (game minutes, audiences, the +1 h/+3 h audience phases, the SoccerTeam
  receipts) is the P8-18 model (scripts/economy-stadium-traces.py) on the record's
  seed and completion minute.
* Demand is SpecialStationListenerImpl: the stadium's outgoing population (Base)
  divided by its stations, uncapped, reaching stations whose truncated distance from
  the anchor is under 20 (stations built first, STATION-D003). Nothing else supplies.
* Boarding, unloading and fares are Station.load/unloadPassengers and
  Train.load/unloadPassengers (Single intermediates and truncation, as P6-18 pins);
  the hourly and daily station timers are Station.clockHandlerHour/DayJust and
  TransportLog (fifth roots, the Saturday rotation).
* Development plans are SearchPlan.Update at midnight: strength (imports + exports
  x 0.1) x F_StrDiffuse and budget int(trains), from last week's per-day logs.

Inputs that are not the model's own: the seed, the stadium's completion minute (the
construction result) and the train's stops (arrival minute, cell, departure minute),
which come from production train movement (P5/P6 witness it independently). The C#
replay asserts them. The model requires that no call falls on a whole hour, so the
order of a call against the station timers and audience phases never matters.
It never writes expectations: the checked-in record is authored separately and only
compared here.
"""
import argparse
import hashlib
import heapq
import importlib.util
import json
import math
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-stadium-service.json'


def _load(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


traces = _load('economy_stadium_traces', 'scripts/economy-stadium-traces.py')
oracle = traces.oracle
require, DAY = oracle.require, oracle.DAY
SPECIAL_REACH = 20             # SpecialStationListenerImpl: withinSpecialReach
STATIONS = ('A', 'B')          # built in this order, so A has the lower id


def f32(x):
    """Round a double to IEEE Single, as C# float arithmetic does."""
    return struct.unpack('<f', struct.pack('<f', x))[0]


ONE_PERCENT, BOARDING, GONE_DECAY, RATIO = f32(0.01), f32(0.3), f32(0.8), f32(0.9996)


def distance(a, b):
    """Location.distanceTo: Int32 squares, truncated square root."""
    return int(math.sqrt(sum((x - y) ** 2 for x, y in zip(a, b))))


def boarded(available, amenity, packed):
    """Station.loadPassengers: Int32 available x amenity, then x 0.01f x 0.3f in Single,
    truncated, at most the packed capacity."""
    return min(packed, int(f32(f32(f32(available * amenity) * ONE_PERCENT) * BOARDING)))


class Log:
    """TransportLog: today, yesterday, this week's sum of fifth roots, last week per day."""
    def __init__(self):
        self.today = self.yesterday = 0
        self.week = self.last = 0.0

    def day(self, t):
        week = self.week + float(self.today) ** (1.0 / 5.0)
        saturday = oracle.wday(t) == 6
        last = (week / 7.0) ** 5.0 if saturday else self.last
        require(math.isfinite(week) and math.isfinite(last), 'Transport log overflow')
        self.today, self.yesterday, self.week, self.last = 0, self.today, 0.0 if saturday else week, last

    def row(self):
        return [self.yesterday, self.week, self.last]


class Station:
    def __init__(self):
        self.imports, self.exports, self.trains = Log(), Log(), Log()
        self.gone = self.loaded = self.unloaded = 0

    def hour(self):
        """clockHandlerHour: gone x 0.8, both accumulators x 0.9996, in Single, truncated."""
        self.gone = int(f32(f32(self.gone) * GONE_DECAY))
        self.loaded = int(f32(f32(self.loaded) * RATIO))
        self.unloaded = int(f32(f32(self.unloaded) * RATIO))

    def vector(self, demand):
        return [self.imports.today, self.exports.today, self.trains.today, self.gone, self.loaded, self.unloaded,
                demand, max(0, demand - self.gone)]


class Train:
    def __init__(self):
        self.passengers, self.origin = 0, None

    def vector(self):
        return [self.passengers] + (list(self.origin) if self.origin else [])


def season_timeline(seed, built, deploy, until):
    """The P8-18 season from completion: per callback minute, the stadium's Base after it,
    its SoccerTeam receipts and the games played."""
    m = traces.Season(traces.Draws(seed), built)
    minutes = {}
    while m.queue and m.queue[0][0] <= until:
        t = m.queue[0][0]; events = []
        while m.queue and m.queue[0][0] == t:
            _, _, kind, gid = heapq.heappop(m.queue)
            events.append(m.step(t, kind, gid))
        minutes[t] = dict(base=m.base, events=events)
    games = [dict(game=e['game'], at=oracle.text(t), opponent=e['opponent'], audience=e['audience'], base=e['audience'] // 3,
                  riseAt=oracle.text(t + traces.RETURN_START), fallAt=oracle.text(t + traces.RETURN_END),
                  receipts=e['receipts'])
             for t, row in sorted(minutes.items()) for e in row['events'] if e['event'] == 'game' and deploy < t <= until]
    return minutes, games


def run(inputs):
    seed, built = inputs['seed'], oracle.minute(inputs['completedAt'])
    deploy, until = oracle.minute(inputs['deployedAt']), oracle.minute(inputs['until'])
    require(oracle.START <= oracle.minute(inputs['placedAt']) < built < deploy < until, 'Scenario out of order')
    anchor, stock, diffusion = inputs['stadium']['anchor'], inputs['stock'], inputs['strengthDiffusion']
    locations = {k: inputs['stations'][k] for k in STATIONS}
    # Stations first: the listener reaches stations whose anchor distance is under 20.
    served = [k for k in STATIONS if distance(anchor, locations[k]) < SPECIAL_REACH]
    require(served == ['A'], 'The stadium must serve exactly station A')
    minutes, games = season_timeline(seed, built, deploy, until)
    base = 10
    for t in sorted(minutes):
        if t <= deploy: base = minutes[t]['base']

    def demand(key):
        return base // len(served) if key in served else 0

    stops = []
    for s in inputs['stops']:
        arrive, depart = oracle.minute(s['arrive']), oracle.minute(s['depart'])
        require(s['station'] in STATIONS and deploy < arrive < depart <= until, 'Stop out of range')
        require(not stops or stops[-1][2] < arrive, 'Stops overlap')
        require(arrive % 60 and depart % 60, 'A call falls on a whole hour')
        stops.append((s['station'], arrive, depart, tuple(s['cell'])))
    calls = {}
    for key, arrive, depart, cell in stops:
        calls[arrive] = ('arrive', key, cell); calls[depart] = ('depart', key, cell)

    st = {k: Station() for k in STATIONS}; train = Train(); plans = {}
    start = dict(at=oracle.text(deploy), base=base, **{k: st[k].vector(demand(k)) for k in STATIONS}, train=train.vector())
    rows, fares, departures = [], [], []
    for t in range(deploy + 1, until + 1):
        season, call = minutes.get(t), calls.get(t)
        if not (season or call or t % 60 == 0): continue
        row = dict(at=oracle.text(t))
        # Stadium callbacks and station timers touch disjoint state; calls come last.
        if season:
            base = season['base']; row['base'] = base
            team = [r for e in season['events'] for r in e.get('receipts', [])]
            if team: row['team'] = team
        if t % 60 == 0:
            for k in STATIONS: st[k].hour()
        if t % DAY == 0:
            for k in STATIONS:
                for log in (st[k].imports, st[k].exports, st[k].trains): log.day(t)
            # SearchPlan.Update after the station day timers (registered earlier).
            for k in STATIONS:
                s = st[k]
                if s.trains.last > 0:
                    plans[k] = [(s.imports.last + s.exports.last * 0.1) * diffusion, int(s.trains.last)]
            row['logs'] = {k: [log.row() for log in (st[k].imports, st[k].exports, st[k].trains)] for k in STATIONS}
            row['plans'] = [[k] + plans[k] for k in STATIONS if k in plans]
        if call:
            kind, key, cell = call; s = st[key]
            if kind == 'arrive':
                count = train.passengers; revenue = None
                if train.origin is not None:
                    revenue = count * stock['fare'] * distance(train.origin, cell) * 2
                    require(revenue < 2 ** 31, 'Fare overflow')
                    fares.append(dict(at=row['at'], station=key, passengers=count, distance=distance(train.origin, cell), revenue=revenue))
                    row['fares'] = [revenue]
                train.passengers, train.origin = 0, None
                s.imports.today += count; s.trains.today += 1; s.unloaded += count
            else:
                s.trains.today += 1
                population = demand(key)
                if population:
                    available = max(0, population - s.gone)
                    count = boarded(available, stock['amenity'], stock['packed'])
                    departures.append(dict(at=row['at'], station=key, demand=population, waiting=available, boarded=count))
                    s.exports.today += count; s.gone += count; s.loaded += count
                    train.passengers, train.origin = count, cell
        for k in STATIONS: row[k] = st[k].vector(demand(k))
        row['train'] = train.vector()
        rows.append(row)
    for g in games:
        rise, fall = oracle.minute(g['riseAt']), oracle.minute(g['fallAt'])
        g['departures'] = [d for d in departures if d['station'] == 'A' and rise - 60 < oracle.minute(d['at']) < fall + 60]
        crowd = [d for d in departures if d['station'] == 'A' and rise <= oracle.minute(d['at']) < fall]
        g['crowdFares'] = [next(f for f in fares if oracle.minute(f['at']) > oracle.minute(d['at'])) for d in crowd]
    final = dict(at=oracle.text(until), base=base, plans=[[k] + plans[k] for k in STATIONS if k in plans],
                 fares=dict(count=len(fares), total=sum(f['revenue'] for f in fares)),
                 boarded={k: sum(d['boarded'] for d in departures if d['station'] == k) for k in STATIONS})
    return dict(start=start, games=games, rows=rows, final=final)


def coverage(doc):
    """Paths the scenario must reach; the record states its counts."""
    games, rows, stock = doc['games'], doc['rows'], doc['inputs']['stock']
    fares = [f for g in games for f in g['crowdFares']]
    return dict(
        games=len(games),
        packedCrowdDepartures=sum(d['boarded'] == stock['packed'] and oracle.minute(g['riseAt']) <= oracle.minute(d['at']) < oracle.minute(g['fallAt'])
                                  for g in games for d in g['departures']),
        preRiseDepartures=sum(oracle.minute(d['at']) < oracle.minute(g['riseAt']) and d['boarded'] < stock['packed'] for g in games for d in g['departures']),
        crowdFaresAtB=sum(f['station'] == 'B' for f in fares),
        crowdFaresAtA=sum(f['station'] == 'A' for f in fares),
        zeroFares=sum(r.get('fares') == [0] for r in rows),
        rotations=sum('logs' in r and oracle.wday(oracle.minute(r['at'])) == 6 for r in rows),
        planMidnights=sum(bool(r.get('plans')) for r in rows),
        rows=len(rows))


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-20' and doc['status'] == 'independent-service-prediction', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    require(hashlib.sha256(oracle.FIXTURES.read_bytes()).hexdigest() == doc['fixturesSha256'], 'P8-02 fixture hash drift')
    require(hashlib.sha256(traces.RECORD.read_bytes()).hexdigest() == doc['stadiumTracesSha256'], 'P8-18 trace record drift')
    traces.validate(json.loads(traces.RECORD.read_text()))
    actual = run(doc['inputs'])
    for key in ('start', 'games', 'rows', 'final'):
        require(oracle.equal(actual[key], doc[key]), f'Prediction mismatch: {key}')
    c = coverage(doc)
    require(oracle.equal(c, doc['coverage']), 'Coverage drift')
    require(c['games'] >= 2 and c['packedCrowdDepartures'] >= c['games'] and c['preRiseDepartures'] and c['crowdFaresAtA'] and
            c['crowdFaresAtB'] >= c['games'] and c['zeroFares'] and c['rotations'] >= 2 and c['planMidnights'], 'Coverage gap')
    require(all(len({oracle.minute(d['at']) for d in g['departures']}) == len(g['departures']) for g in doc['games']), 'Duplicate departures')
    require(doc == original, 'Evaluator mutated input')
    return dict(games=c['games'], rows=c['rows'], stops=len(doc['inputs']['stops']), fares=doc['final']['fares']['count'])


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
