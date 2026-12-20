#!/usr/bin/env python3
"""Read-only P8-23 check of the integrated economic scenario prediction.

The P7-29 commands-built city (seed 3, Sunday Y1-01-01 08:00) is extended through
owner commands with a soccer stadium by the west station, bank deposits and a loan,
stock trades, a subsidiary purchase and sale, and stadium investment, and runs across
the April 1 fiscal year end to Y1-04-10 12:00. This independent model predicts, from
the scenario's commands and seed, every economy journal entry, the subsidiary
listings, the stock event dates, the games and the stadium population, and at each
named milestone the six report periods per genre, cash, the bank instruments, the
market, the subsidiaries, the stadium and the balance sheet. It imports no production,
client or content-compiler code. It composes the earlier slices' models:

* the market is the P8-14 model (scripts/economy-stock-traces.py) opened at the
  city's first minute, seeded from day 1 (ECON-D037, a clock before the 08:00 world
  start), with StockData.buy/sell trades (ECON-D019 checked arithmetic) between updates;
* the bank is the P8-11 decided rules (ECON-D035/D036) of scripts/economy-fixtures.py,
  whose bank_trace re-derives the same bookings and totals as a cross-check;
* the season is the P8-18 model (scripts/economy-stadium-traces.py) from the
  completion minute, with the source's C# remainder in the first-fixture offset
  (StadiumStructure ctor), which is negative before the 08:00 world start;
* the subsidiary market is SubsidiaryCompany repricing (ECON-D010 current valuation),
  the 14-28 day reschedule on `time-length` and the Next(10) listing on `subsidiaries`
  (ECON-D009), plus the owner's purchase and sale (ECON-D008);
* the report periods are P8-22's calendar sums with each P4-P7 entry's genre taken
  from its operation's row in doc/parity/registered-contributions.json and each economy
  entry's genre from the P8-01 source booking table (doc/parity/economy-review.json);
* the balance sheet is P8-21's named quantities (ECON-D007/D041/D042).

The record's production inputs are only the stadium's completion minute, the city
companies' completions, repricing land values and removals, the owned parcels' land
values at the milestones and the P4-P7 bookings summed by day and operation (split at
a milestone minute on its day). The C# trace asserts every one of them. The model
predicts each repricing date itself: an input land value must exist for exactly the
repricings it schedules. It never writes expectations: the checked-in record is
authored separately and only compared here.
"""
import argparse
import hashlib
import heapq
import importlib.util
import json
import math
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-integrated-scenario.json'
REVIEW = ROOT / 'doc/parity/economy-review.json'


def _load(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


traces = _load('economy_stadium_traces', 'scripts/economy-stadium-traces.py')
registrations = _load('reconcile_registered_contributions', 'scripts/reconcile-registered-contributions.py')
sheet_model = _load('economy_balance_sheet', 'scripts/economy-balance-sheet.py')
stock = traces.stock
oracle = traces.oracle
require, tdiv, trunc, DAY, YEAR, START = oracle.require, oracle.tdiv, oracle.trunc, oracle.DAY, oracle.YEAR, oracle.START
TWO_WEEKS = 14 * DAY
DEBT_LIMIT = 5_000_000_000                  # ECON-D012
MILESTONES = ('opened', 'firstGame', 'yearEnd', 'april', 'horizon')
# Each economy operation's ExAV spend/earn call (P8-01 sourceBookings).
SOURCE_CALLS = dict(subsidiaryBuy='SubsidiaryCompany.buy', subsidiarySell='SubsidiaryCompany.sell',
                    bankBorrow='DebtEx.initialze', bankRepay='DebtEx.Repay', bankLoanDue='DebtEx.onDue',
                    bankDeposit='FixedDeposit.initialize', bankDepositCancel='FixedDeposit.Cancel',
                    stockBuy='StockData.buy', stockSell='StockData.sell', stadiumCompletion='StadiumStructure ctor',
                    stadiumReinforce='StadiumStructure.reinforce/doPR', stadiumPublicity='StadiumStructure.reinforce/doPR',
                    stadiumGame='Game.onGameDate')


def economy_genres():
    calls = {b['source']: b['genre'] for b in json.loads(REVIEW.read_text())['sourceBookings']}
    return {op: registrations.GENRE_IDS[calls[source]] for op, source in SOURCE_CALLS.items()}


def cs_mod(a, b):
    """C# % (truncating division)."""
    return a - b * tdiv(a, b)


def open_hours(t):
    """Bank counter and market status OPEN: weekdays, 09:00 <= hour < 17:00."""
    return not oracle.weekend(t) and 9 <= oracle.hour(t) < 17


class Ledger:
    """Economy journal entries in journal order: (minute, operation, revenue, expenditure)."""
    def __init__(self):
        self.entries = []

    def spend(self, t, op, v): self.entries.append((t, op, 0, v))
    def earn(self, t, op, v): self.entries.append((t, op, v, 0))


# --- Stocks: the P8-14 model with trades --------------------------------------------
class Market:
    def __init__(self, seed, opened):
        # ECON-D037: a clock before the 08:00 world start seeds the event dates from
        # day 1, which the P8-14 model computes for a creation at the world start.
        require(opened < START, 'The scenario market opens before the world start')
        self.m = stock.Model(seed, START)
        self.opened = opened

    def company(self, cid):
        return next(c for c in self.m.companies if c['c']['id'] == cid)

    def update(self, t):
        """The 01:00 major / 04:00 minor six-hourly update due at minute t, if any:
        the [frequency, next day] of every event fired."""
        if t <= self.opened or t % 60 or oracle.hour(t) % 6 not in (1, 4):
            return []
        return [[f, self.m.next[f]] for f, _ in self.m.update(t)]

    def trade(self, t, ledger, kind, cid, amount):
        """StockData.buy/sell under ECON-D019 (checked Int64) and ECON-D038 (open hours)."""
        require(open_hours(t), 'A trade outside market hours')
        c = self.company(cid); p, total = c['price'], c['total']
        if kind == 'stockBuy':
            require(0 < amount <= c['inMarket'], 'Buy quantity')
            fee = p * amount // 100; value = p * amount + fee
            c['owned'] += amount; c['inMarket'] -= amount; c['spent'] += value
            raised = p + p * amount // total
            require(-2**31 <= raised < 2**31, 'Price overflow')
            self.m.set_price(c, raised); ledger.spend(t, 'stockBuy', value)
        else:
            require(0 < amount <= c['owned'], 'Sell quantity')
            fee = p * amount // 100; value = p * amount - fee
            average = c['spent'] // c['owned']
            c['owned'] -= amount; c['inMarket'] += amount; c['spent'] = average * c['owned']
            lowered = p - p * amount // total
            self.m.set_price(c, lowered); ledger.earn(t, 'stockSell', value)

    def observed(self):
        m = self.m
        return dict(nextEventDays=list(m.next), economy=m.economy['current'],
                    companies=[[c['c']['id'], c['price'], c['owned'], c['inMarket'], c['spent']] for c in m.companies])

    def securities(self):
        return sum(c['price'] * c['owned'] for c in self.m.companies if c['owned'] > 0)


# --- Bank: the P8-11 decided rules ---------------------------------------------------
class Bank:
    """BankModule with ECON-D011/D012/D035/D036: instruments share one id counter;
    a closing repayment, cancellation or due removes the instrument and its timers."""
    def __init__(self):
        self.loans, self.deposits, self.next_id = [], [], 1
        self.total_debt = self.total_deposit = 0

    @staticmethod
    def due_amount(a):
        return a['corpus'] + trunc(a['corpus'] * a['rate'] * float(a['term'] // YEAR)) + (a['fixed'] if a['loan'] else 0)

    @staticmethod
    def today(a, t):
        if a['loan']:
            return a['corpus'] + trunc(a['corpus'] * a['rate'] * float(a['term'] // YEAR) * float((t - a['begin']) // a['term'])) + a['fixed']
        return a['corpus'] + trunc(a['corpus'] * 0.0025 * math.floor((t - a['begin']) / YEAR))

    def recalc(self):
        self.total_debt = sum(map(self.due_amount, self.loans))
        self.total_deposit = sum(map(self.due_amount, self.deposits))

    def open(self, t, ledger, loan, years, amount):
        require(open_hours(t) and years in (1, 3, 5), 'Bank counter refuses')
        require(0 < amount <= (DEBT_LIMIT - self.total_debt if loan else amount), 'Amount refused')
        term = years * YEAR
        a = dict(id=self.next_id, loan=loan, corpus=amount, rate=(oracle.loan_rate if loan else oracle.deposit_rate)(term),
                 begin=t, term=term, due=t + term, fixed=0, renew=True)
        self.next_id += 1
        if loan:
            self.loans.append(a); self.total_debt += amount; ledger.earn(t, 'bankBorrow', amount)
        else:
            self.deposits.append(a); self.total_deposit += amount; ledger.spend(t, 'bankDeposit', amount)
        return a

    def repay(self, t, ledger, lid, amount):
        require(open_hours(t), 'Bank counter refuses')
        a = next(x for x in self.loans if x['id'] == lid)
        pay = self.today(a, t)
        if amount is None:
            amount = pay           # BankCouterForm's full repayment
        require(0 < amount <= pay, 'Repayment refused')
        ledger.spend(t, 'bankRepay', amount)
        if amount == pay:          # ECON-D035/D036: closes; totals from the recalculation only
            self.loans.remove(a); self.recalc()
        else:
            real = trunc(amount / (1.0 + a['rate'] * (t - a['begin']) / YEAR))
            a['fixed'] += amount - real; a['corpus'] -= real; self.total_debt -= amount

    def cancel_now(self, t, ledger, did):
        require(open_hours(t), 'Bank counter refuses')
        a = next(x for x in self.deposits if x['id'] == did)
        ledger.earn(t, 'bankDepositCancel', self.due_amount(a) if t >= a['due'] else self.today(a, t))
        self.deposits.remove(a); self.recalc()

    def next_due(self):
        return min([a['due'] for a in self.loans + self.deposits] + [a['due'] - 30 * DAY for a in self.loans] + [2**62])

    def observed(self):
        return dict(loans=[[a['id'], a['corpus'], oracle.text(a['begin']), oracle.text(a['due']), a['fixed']] for a in self.loans],
                    deposits=[[a['id'], a['corpus'], oracle.text(a['begin']), oracle.text(a['due']), a['renew']] for a in self.deposits],
                    totalDebt=self.total_debt, totalDeposit=self.total_deposit, limit=DEBT_LIMIT - self.total_debt)


def bank_cross_check(actions, ledger, until):
    """The P8-02 oracle's bank_trace in decided mode books and totals the same."""
    ops, made = [], {}
    for a in actions:
        if a['kind'] in ('deposit', 'borrow'):
            made[len(made) + 1] = len(made)
            ops.append(dict(at=a['at'], op=a['kind'], amount=a['amount'], years=a['years']))
        elif a['kind'] == 'repay':
            ops.append(dict(at=a['at'], op='repay', loans=[made[int(a['id'])]], amount=a['amount'] if a['amount'] > 0 else 10**18))
        elif a['kind'] == 'cancelDeposit':
            ops.append(dict(at=a['at'], op='cancelNow', deposits=[made[int(a['id'])]]))
    rows = oracle.bank_trace(dict(cash=10**15, operations=ops, until=oracle.text(until)), True, True)
    names = dict(borrow='bankBorrow', deposit='bankDeposit', repay='bankRepay', cancelNow='bankDepositCancel')
    booked = [(oracle.minute(r['at']), names[r['event']], v if k == 'earn' else 0, v if k == 'spend' else 0)
              for r in rows for k, v in r['bookings']]
    ours = [e for e in ledger.entries if e[1].startswith('bank')]
    require(booked == ours, 'The bank model disagrees with the P8-02 bank_trace')
    return rows[-1]['totalDebt'], rows[-1]['totalDeposit']


# --- Stadium: the P8-18 season ----------------------------------------------------------
def first_fixtures(t, rnd):
    """StadiumStructure ctor fixtures with the source's C# remainder (ECON-D027)."""
    y, m, _ = oracle.date(t); w = t + max(0, 3 - m) * 30 * DAY
    w += max(0, 5 - oracle.wday(w)) * DAY
    offset = DAY - cs_mod(w - START, DAY) + (w - t) + 360; games = []
    for k in range(4):
        night = rnd.int('stadium', 2) != 1; g = t + offset + 7 * k * DAY + 300 * night
        games.append(dict(at=oracle.text(g), dow=oracle.wday(g), night=night, opponent=rnd.int('stadium', 18)))
    return games


class Season(traces.Season):
    """traces.Season with the pre-start remainder; otherwise unchanged."""
    def __init__(self, rnd, built):
        self.rnd, self.table = rnd, oracle.opponents(oracle.read('economy-fixtures.json'))
        price, self.capacity = oracle.stadium_constants()
        self.queue, self.order = [], 0
        self.st = dict(strength=30, popularity=30, matches=0, wins=0, draws=0, capacity=self.capacity)
        self.base = self.entering = traces.BASE
        self.games, self.past, self.source_fixtures, self.next_id = {}, [], [], 1
        self.push(built + traces.DECAY, 'decay')
        self.push(built + ((13 - oracle.date(built)[1]) * 30 + 5) * DAY, 'newYear')
        for g in first_fixtures(built, rnd):
            self.fixture(oracle.minute(g['at']), g['opponent'])
        self.price = price

    def observed(self):
        s = self.st
        return dict(strength=s['strength'], popularity=s['popularity'], record=[s['matches'], s['wins'], s['draws']],
                    population=[self.base, self.entering],
                    fixtures=[[g, self.games[g]['opponent'], oracle.text(self.games[g]['at'])] for g in self.fixtures()],
                    past=list(self.past))


# --- Subsidiaries: SubsidiaryCompany ---------------------------------------------------
def profit(structure, land):
    """Parameters.profit (CityValuation.Profit), binary64 then a checked Int64 cast."""
    t = structure + 1; maximum = 0.01 * t * math.log(t); prime = 0.01 + 0.01 * math.log(t)
    return trunc(prime * 2 * (land - structure) + maximum if structure < land else prime / 2 * (land - structure) + maximum)


def valuation(structure, land):
    """ECON-D010: the current valuation, structure + land + 10 x profit."""
    return structure + land + 10 * profit(structure, land)


class Subsidiaries:
    def __init__(self, seed, inputs):
        self.delays = stock.Generator(stock.stream_seed(seed, 'time-length'))
        self.listing = stock.Generator(stock.stream_seed(seed, 'subsidiaries'))
        self.companies, self.queue, self.order = {}, [], 0
        self.lands = {(oracle.minute(a), i): land for a, i, land in inputs['reprices']}
        require(len(self.lands) == len(inputs['reprices']), 'Duplicate repricing input')
        self.used = set()
        self.listings = []

    def delay(self):
        """CityValuation.RepricingDelay: NextDouble() x two weeks + two weeks, truncated."""
        return trunc(self.delays.sample() * (1.0 / stock.MODULUS) * TWO_WEEKS + TWO_WEEKS)

    def schedule(self, t, cid):
        due = t + self.delay()
        heapq.heappush(self.queue, (due, self.order, cid)); self.order += 1
        self.companies[cid]['due'] = due

    def complete(self, t, cid, kind, price, land, owned):
        """The owner's constructor: valuation from zero, then the first reschedule. A
        fixed or variable owner is owned unless development built it; a half is not
        (its subsidiary ownership starts empty, ECON-D008)."""
        require(cid not in self.companies, 'Company completed twice')
        require(not owned or kind != 'half', 'A half starts unowned')
        self.companies[cid] = dict(kind=kind, structure=price, land=land, price=valuation(price, land), owned=owned, listed=False)
        self.schedule(t, cid)

    def remove(self, t, cid):
        c = self.companies.pop(cid)
        if c['listed']: self.listings.append([t, 1, cid, 'delisted'])

    def due(self):
        while self.queue and self.queue[0][2] not in self.companies:
            heapq.heappop(self.queue)
        return self.queue[0][0] if self.queue else 2**62

    def reprice(self, t, completions):
        """Every company repriced at minute t, in callback order, with the minute's
        completions at their place among them (production clock order)."""
        done = 0
        while True:
            for c in [c for c in completions if c[-1] == done]:
                self.complete(t, *c[2:-1])
            if self.due() != t:
                require(all(c[-1] <= done for c in completions), 'A completion after more repricings than were due')
                return
            done += 1
            _, _, cid = heapq.heappop(self.queue); c = self.companies[cid]
            require((t, cid) in self.lands, f'No production land value for the predicted repricing of {cid} at {oracle.text(t)}')
            self.used.add((t, cid)); c['land'] = self.lands[(t, cid)]
            c['price'] = valuation(c['structure'], c['land'])
            if not c['owned']:                       # ECON-D009: owned companies draw nothing
                if c['listed']:
                    c['listed'] = False; self.listings.append([t, 0, cid, 'delisted'])
                elif self.listing.next(10) == 0:
                    c['listed'] = True; self.listings.append([t, 0, cid, 'listed'])
            self.schedule(t, cid)

    def trade(self, t, ledger, kind, cid):
        c = self.companies[cid]
        if kind == 'subsidiaryBuy':
            require(c['listed'] and not c['owned'], 'Only a listed company is bought')
            c['owned'], c['listed'] = True, False
            self.listings.append([t, 1, cid, 'delisted']); ledger.spend(t, 'subsidiaryBuy', c['price'])
        else:
            require(c['owned'], 'Only an owned company is sold')
            c['owned'] = False; ledger.earn(t, 'subsidiarySell', c['price'])

    def observed(self):
        return [[cid, c['price'], c['land'], c['listed'], c['owned']] for cid, c in sorted(self.companies.items())]

    def owned_value(self):
        return sum(c['price'] for c in self.companies.values() if c['owned'])


# --- Reports and balance sheet -------------------------------------------------------
def report(entries, now):
    """P8-22's six periods per genre at minute `now` over (minute, genre, revenue, expenditure)."""
    today, (year, month) = now // DAY, registrations.date(now)
    last = (year, month - 1) if month > 1 else (year - 1, 12)
    out = {g: {'sales': dict.fromkeys(registrations.PERIODS, 0), 'expenditures': dict.fromkeys(registrations.PERIODS, 0)}
           for g in registrations.GENRES}
    for minute, genre, revenue, expenditure in entries:
        if minute > now:
            continue
        d = registrations.date(minute)
        hits = dict(today=minute // DAY == today, yesterday=minute // DAY == today - 1, thisMonth=d == (year, month), lastMonth=d == last,
                    thisYear=registrations.fiscal(*d) == registrations.fiscal(year, month),
                    lastYear=registrations.fiscal(*d) == registrations.fiscal(year, month) - 1)
        for period, hit in hits.items():
            if hit:
                out[genre]['sales'][period] += revenue; out[genre]['expenditures'][period] += expenditure
    return {g: {k: {p: str(v) for p, v in periods.items()} for k, periods in value.items()} for g, value in out.items()}


def booked(inputs, milestones):
    """P4-P7 entries from the production day sums, with genres from the P8-22 rows.
    A day's part 0 is at or before that day's milestone minute (if any); part 1 after it."""
    rows = json.loads(registrations.RECORD.read_text())['bookings']['rows']
    cut = {m // DAY: m for m in milestones}
    out = []
    for day, part, operation, revenue, expenditure in inputs['bookings']:
        genre = registrations.genre_of(operation, rows)
        require(genre is not None, f'{operation} has no P8-22 booking row')
        require(operation not in SOURCE_CALLS, f'{operation} is an economy operation')
        require(part == 0 or day in cut, 'Split day without a milestone')
        # Stand-in minute: the day's start, or just after the milestone for part 1.
        out.append(((cut[day] + 1) if part else day * DAY, genre, revenue, expenditure))
    return out


# --- The scenario -------------------------------------------------------------------
def run(inputs):
    seed, start, horizon = inputs['seed'], oracle.minute(inputs['start']), oracle.minute(inputs['horizon'])
    prod = inputs['production']
    actions = [dict(a, at=a['at']) for a in inputs['actions']]
    for a in actions:
        a['minute'] = oracle.minute(a['at'])
    require([a['minute'] for a in actions] == sorted(a['minute'] for a in actions) and actions[0]['minute'] == start, 'Actions out of order')
    built = oracle.minute(prod['stadium']['completedAt'])
    require(actions[0]['kind'] == 'placeStadium' and start < built, 'The stadium is placed at the start and completes later')
    genres = economy_genres()

    ledger, market, bank, subs = Ledger(), Market(seed, start), Bank(), Subsidiaries(seed, prod['companies'])
    completions = sorted((oracle.minute(a), n, i, k, p, land, owned, before)
                         for n, (a, i, k, p, land, owned, before) in enumerate(prod['companies']['completions']))
    removals = sorted((oracle.minute(a), i) for a, i in prod['companies']['removals'])
    season = None
    stock_events, games, population, sheets = [], [], [], {}
    # Milestones after the actions of their minute; firstGame follows the first game.
    named = dict(opened=oracle.minute(inputs['milestones']['opened']), yearEnd=oracle.minute(inputs['milestones']['yearEnd']),
                 april=oracle.minute(inputs['milestones']['april']), horizon=horizon)
    observed = {}

    def snapshot(t, name):
        sheet = dict(cash=None, deposits=bank.total_deposit, securities=market.securities(), subsidiaries=subs.owned_value(),
                     land=sum(prod['parcels'][name]), trains=trains(t), loans=bank.total_debt)
        observed[name] = dict(minute=t, bank=bank.observed(), stocks=market.observed(), subsidiaries=subs.observed(),
                              stadium=season.observed() if season else None, sheet=sheet)

    prices = sheet_model.train_prices(json.loads(sheet_model.CATALOG.read_bytes()))

    def trains(t):
        """Train.sell's reimbursement price(length) / (useYears + 2) (ECON-D042)."""
        return sum(prices[f['contributionId']] * f['cars'] // ((t - oracle.minute(f['purchasedAt'])) // YEAR + 2) for f in inputs['fleet'])

    # Minute 480: the half's creation (P7-29 construction) and the stadium placement.
    subs.reprice(start, [c for c in completions if c[0] == start])
    t = start
    pending = [a for a in actions if a['minute'] > start]
    first_game = None
    while True:
        if t > start:
            # Callbacks of the minute: stock update, stadium, subsidiary repricing and completions.
            fired = market.update(t)
            stock_events += [[t, f, d] for f, d in fired]
            if season:
                events, before = [], (season.base, season.entering)
                while season.queue and season.queue[0][0] == t:
                    _, _, kind, gid = heapq.heappop(season.queue)
                    e = season.step(t, kind, gid); events.append(e)
                    if e['event'] == 'game':
                        g = season.games[gid]
                        games.append([t, gid, g['opponent'], e['audience'], e['score'][0], e['score'][1]])
                        ledger.spend(t, 'stadiumGame', e['receipts'][0]['amount']); ledger.earn(t, 'stadiumGame', e['receipts'][1]['amount'])
                        if first_game is None:
                            first_game = t; named['firstGame'] = t + traces.RETURN_END
                if (season.base, season.entering) != before:
                    population.append([t, season.base, season.entering])
            if t == built:
                season = Season(traces.Draws(seed), built)
                ledger.spend(t, 'stadiumCompletion', season.price)
                population.append([t, season.base, season.entering])
            subs.reprice(t, [c for c in completions if c[0] == t])
            for r in [r for r in removals if r[0] == t]:
                subs.remove(t, r[1])
            require(bank.next_due() > t, 'A bank timer falls inside the horizon')
        # The owner's commands of the minute.
        for a in [a for a in pending if a['minute'] == t]:
            k = a['kind']
            if k in ('deposit', 'borrow'): bank.open(t, ledger, k == 'borrow', a['years'], a['amount'])
            elif k == 'repay': bank.repay(t, ledger, int(a['id']), a['amount'] if a['amount'] > 0 else None)
            elif k == 'cancelDeposit': bank.cancel_now(t, ledger, int(a['id']))
            elif k in ('stockBuy', 'stockSell'): market.trade(t, ledger, k, a['id'], a['amount'])
            elif k in ('subsidiaryBuy', 'subsidiarySell'): subs.trade(t, ledger, k, int(a['id']))
            elif k in ('reinforce', 'publicize'):
                require(season is not None, 'No stadium to invest in')
                e = season.invest(k)
                ledger.spend(t, 'stadiumReinforce' if k == 'reinforce' else 'stadiumPublicity', e['receipts'][0]['amount'])
            else: raise ValueError(k)
        for name, m in named.items():
            if m == t: snapshot(t, name)
        if t == horizon: break
        # Next minute with anything to do.
        nexts = [t + 60 - t % 60, subs.due(), horizon] + [a['minute'] for a in pending if a['minute'] > t] + \
                [c[0] for c in completions if c[0] > t] + [r[0] for r in removals if r[0] > t] + \
                [m for m in named.values() if m > t] + ([built] if built > t else [])
        if season and season.queue: nexts.append(season.queue[0][0])
        t = min(nexts)
    require(set(observed) == set(MILESTONES), 'Missing milestone')
    require(subs.used == set(subs.lands), 'Production repricings the model did not predict: ' +
            str(sorted((oracle.text(m), i) for m, i in set(subs.lands) - subs.used)[:5]))
    debt, deposit = bank_cross_check(inputs['actions'], ledger, horizon)
    require((debt, deposit) == (bank.total_debt, bank.total_deposit), 'Bank totals disagree with bank_trace')

    # The journal: economy entries (model) and P4-P7 day sums (production inputs).
    milestone_minutes = sorted(observed[n]['minute'] for n in MILESTONES)
    journal = [(m, genres[op], r, e) for m, op, r, e in ledger.entries] + booked(prod, milestone_minutes)
    out_milestones = []
    for name in MILESTONES:
        o = observed[name]; now = o['minute']
        cash = prod['initialCash'] + sum(r - e for m, _, r, e in journal if m <= now)
        s = o['sheet']; s['cash'] = cash
        assets = cash + s['deposits'] + s['securities'] + s['subsidiaries'] + s['land'] + s['trains']
        sheet = {k: str(s[k]) for k in ('cash', 'deposits', 'securities', 'subsidiaries', 'land', 'trains', 'loans')}
        sheet.update(assets=str(assets), liabilities=str(s['loans']), net=str(assets - s['loans']))
        out_milestones.append(dict(name=name, at=oracle.text(now), observed=dict(
            cash=str(cash), report=report(journal, now), bank=o['bank'], stocks=o['stocks'], subsidiaries=o['subsidiaries'],
            stadium=o['stadium'], balanceSheet=sheet)))
    # Listings: per observation (callbacks, then the minute's commands), listed before delisted, by id.
    listings = [[oracle.text(t), cid, kind] for t, phase, cid, kind in
                sorted(subs.listings, key=lambda x: (x[0], x[1], x[3] != 'listed', x[2]))]
    return dict(entries=[[oracle.text(m), op, r, e] for m, op, r, e in ledger.entries], listings=listings,
                stockEvents=[[oracle.text(t), f, d] for t, f, d in stock_events],
                games=[[oracle.text(g[0])] + g[1:] for g in games],
                population=[[oracle.text(p[0])] + p[1:] for p in population], milestones=out_milestones)


KEYS = ('entries', 'listings', 'stockEvents', 'games', 'population', 'milestones')


def coverage(doc):
    """Paths the scenario must reach; the record states its counts."""
    ms = {m['name']: m for m in doc['milestones']}
    ops = sorted({e[1] for e in doc['entries']})
    year_end, april = ms['yearEnd']['observed']['report'], ms['april']['observed']['report']
    return dict(
        operations=ops, entries=len(doc['entries']), games=len(doc['games']),
        gamesBeforeApril=sum(oracle.minute(g[0]) < oracle.minute(ms['april']['at']) for g in doc['games']),
        listings=sum(r[2] == 'listed' for r in doc['listings']), delistings=sum(r[2] == 'delisted' for r in doc['listings']),
        stockEvents=len(doc['stockEvents']), repricings=len(doc['inputs']['production']['companies']['reprices']),
        companies=len(doc['inputs']['production']['companies']['completions']),
        fiscalRollover=[g for g in registrations.GENRES if year_end[g]['sales']['thisYear'] != '0' or year_end[g]['expenditures']['thisYear'] != '0'
                        if april[g]['sales']['lastYear'] == year_end[g]['sales']['thisYear'] and
                        april[g]['expenditures']['lastYear'] == year_end[g]['expenditures']['thisYear']])


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-23' and doc['status'] == 'independent-integrated-prediction', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    for path, digest in doc['dependencies'].items():
        require(hashlib.sha256((ROOT / path).read_bytes()).hexdigest() == digest, f'Dependency drift: {path}')
    actual = run(doc['inputs'])
    for key in KEYS:
        require(oracle.equal(actual[key], doc[key]), f'Prediction mismatch: {key}')
    c = coverage(doc)
    require(c == doc['coverage'], 'Coverage drift')
    require({'bankBorrow', 'bankDeposit', 'bankRepay', 'bankDepositCancel', 'stockBuy', 'stockSell', 'subsidiaryBuy',
             'subsidiarySell', 'stadiumCompletion', 'stadiumReinforce', 'stadiumPublicity', 'stadiumGame'} <= set(c['operations']) and
            c['gamesBeforeApril'] and c['games'] > c['gamesBeforeApril'] and c['listings'] and c['delistings'] and c['stockEvents'] and
            set(c['fiscalRollover']) == set(registrations.GENRES), 'Coverage gap')
    require(doc == original, 'Evaluator mutated input')
    return dict(entries=c['entries'], games=c['games'], milestones=len(doc['milestones']), stockEvents=c['stockEvents'],
                repricings=c['repricings'])


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
