#!/usr/bin/env python3
"""Read-only P8-02 economy source oracle; no production imports or expectation generation.

Every expected result is a checked-in literal. This oracle re-derives each one from the
pinned ExAV rules and compares. Ordinary checking reads pinned review evidence and the
bundled stock data bytes; --source-root additionally checks original Git objects, exact
excerpts and the derivation anchors, never a corrected checkout or desktop assembly.
"""
import argparse
from copy import deepcopy
from functools import cache
import hashlib
import heapq
import json
import math
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
FIXTURES = ROOT / 'doc/parity/economy-fixtures.json'
# Reviewed inputs, case matrices, ownership, anchors and acceptance mappings, excluding
# expected outputs. Updating this pin requires an explicit source fixture review.
MATRIX_SHA256 = 'cf5ac66c894114d6f531fa8adbd4f2dec7aebf77c324ceafd8168db3ea6a814b'
STOCK = 'plugins/jp.co.tripod.chiname.financial.stockmarket/'
DATA = ('typelist.xml', 'companies.xml', 'events.xml')
INT32 = 2**31
CLASSIFICATIONS = {'source-result', 'source-and-correction', 'plan-adaptation'}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(v):
    return hashlib.sha256(json.dumps(v, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


@cache
def read(name):
    return json.loads((ROOT / 'doc/parity' / name).read_text())


def git(root, *args):
    return subprocess.check_output(['git', '-C', str(root), *args], stderr=subprocess.DEVNULL)


# --- C# arithmetic ------------------------------------------------------------
def wrap(v):
    return (v + INT32) % (2 * INT32) - INT32


def tdiv(a, b):
    """C# integer division (toward zero)."""
    q = abs(a) // abs(b)
    return -q if (a < 0) != (b < 0) else q


def trunc(d):
    """C# (long)/(int) cast of a finite double."""
    require(math.isfinite(d), 'Nonfinite cast')
    return math.trunc(d)


# --- Calendar (Time.cs): minute 0 is Y1-01-01 00:00, a Sunday; 365-day years -------
CUM = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334, 365]
DAY, YEAR, START = 1440, 525600, 90 * 1440 + 480


def minute(s):
    y, m, d, h, mi = map(int, re.fullmatch(r'Y(\d+)-(\d\d)-(\d\d) (\d\d):(\d\d)', s).groups())
    return (y - 1) * YEAR + (CUM[m - 1] + d - 1) * DAY + h * 60 + mi


def date(t):
    doy = t // DAY % 365
    m = next(k for k in range(12) if doy < CUM[k + 1])
    return t // YEAR + 1, m + 1, doy - CUM[m] + 1


def text(t):
    y, m, d = date(t)
    return f'Y{y}-{m:02}-{d:02} {t // 60 % 24:02}:{t % 60:02}'


def wday(t): return t // DAY % 7
def hour(t): return t // 60 % 24
def weekend(t): return wday(t) in (0, 6)
def month_start(t):
    y, m, _ = date(t); return (y - 1) * YEAR + CUM[m - 1] * DAY
def fiscal_start(t):
    y, m, _ = date(t); return (y - 1 - (m < 4)) * YEAR + CUM[3] * DAY


class Stream:
    """Controlled literal draws; records stream, exclusive bound and value in order."""
    def __init__(self, values):
        self.values = {k: list(v) for k, v in values.items()}
        self.trace = []

    def int(self, stream, bound):
        v = self.values[stream].pop(0)
        require(type(v) is int and (0 <= v < bound or bound == v == 0), 'Draw outside bound')
        self.trace.append(dict(stream=stream, bound=bound, value=v))
        return v

    def unit(self, stream):
        v = self.values[stream].pop(0)
        require(type(v) is float and 0 <= v < 1, 'Double draw outside [0,1)')
        self.trace.append(dict(stream=stream, bound='[0,1)', value=v))
        return v

    def two(self, stream, half):
        a = self.int(stream, half + 1)
        return a - self.int(stream, half + 1)

    def finish(self):
        require(not any(self.values.values()), 'Unused controlled draws')
        return self.trace


# --- Accounts -------------------------------------------------------------------
GENRE_ORDER = ('{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}', '{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}',
               '{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}', '{C0A9ABA5-801F-4AA6-93EA-6FF563C2B407}')
PERIODS = ('today', 'yesterday', 'thisMonth', 'lastMonth', 'thisYear', 'lastYear')


@cache
def genre_catalog():
    rows = [r for r in read('economy-review.json')['contributions'] if r['sourceContribution']['contributionType'] == 'accountGenre']
    system = sorted((r for r in rows if '/system/' in r['sourceContribution']['path']),
                    key=lambda r: int(r['sourceContribution']['coverageId'].split(':')[3]))
    rows = system + [r for r in rows if r not in system]
    return [(r['sourceContribution']['contributionId'], ET.fromstring(r['declarationXml']).findtext('name')) for r in rows]


def genres(i):
    catalog = genre_catalog(); known = {g for g, _ in catalog}; default = [g for g, _ in catalog[:3]]
    if i['kind'] == 'catalog':
        return dict(genres=[dict(id=g, name=n, index=k) for k, (g, n) in enumerate(catalog)], defaultDisplay=default,
                    summaryTabs=list(PERIODS),
                    historyColumns=dict(days=31, months=12), hiddenSlots=dict(dayAgo=31, monthAgo=12))
    s = i['stored']
    # A null list throws inside the getter (default list); an unknown ID is a null element.
    getter = default if s is None else [g if g in known else None for g in s]
    return dict(sourceGetter=getter, portDisplay=default if s is None or None in getter else s)


def ledger(i):
    cash, inc, tops, steps, notes, totals = i['initialCash'], i['increment'], 0, [], [], {}
    for n, c in enumerate(i['calls']):
        cash += -c['amount'] if c['kind'] == 'spend' else c['amount']
        rescues = -(cash // inc) if cash < 0 else 0
        cash += rescues * inc; tops += rescues * inc
        row = totals.setdefault(c['genre'], dict(sales=0, expenditures=0))
        row['expenditures' if c['kind'] == 'spend' else 'sales'] += c['amount']
        steps.append(dict(cash=cash, rescues=rescues))
        if rescues: notes.append(dict(call=n, rescues=rescues))
    return dict(steps=steps, totals=totals, topUps=tops, sourceModalMessages=sum(s['rescues'] for s in steps),
                portNotifications=notes)


def bankruptcy_settings(i):
    offers = [10**10, 10**11, 10**12]; stored = i['stored']; ok = stored is None or stored in offers
    radio = offers.index(stored) if stored in offers else 0   # designer pre-checks the first radio
    return dict(defaultIncrement=offers[0], defaultMessageFlag=True, sourceSelectedRadio=radio, sourceValueAfterOK=offers[radio],
                portAdmitted=ok, portValue=(offers[0] if stored is None else stored) if ok else None)


def recorder_view(bookings, q):
    """Closed form of the midnight recorder: calendar membership instead of rollover steps."""
    def total(lo, hi): return sum(v for t, v in bookings if lo <= t < hi)
    d0, m0, f0 = q // DAY * DAY, month_start(q), fiscal_start(q)
    def months_back(k):
        hi = m0
        for _ in range(k): hi = month_start(hi - 1)
        return month_start(hi - 1), hi
    days = [total(d0 - (k + 1) * DAY, d0 - k * DAY) for k in range(32)]
    months = [total(*months_back(k)) for k in range(13)]
    return dict(today=total(d0, q + 1), yesterday=days[0], thisMonth=total(m0, q + 1), lastMonth=months[0],
                thisYear=total(f0, q + 1), lastYear=total(f0 - YEAR, f0), daysAgo=days[:31], monthsAgo=months[:12],
                hiddenDayAgo=days[31], hiddenMonthAgo=months[12])


def recorders(i):
    books = [(minute(b['at']), b['amount']) for b in i['bookings']]
    require(all(t > minute(i['start']) for t, _ in books), 'Booking before recorder creation')
    return dict(snapshots=[dict(at=q, **recorder_view([(t, v) for t, v in books if t <= minute(q)], minute(q)))
                           for q in i['queries']])


def reports(i):
    q = minute(i['at']); rows = []
    for g in i['display']:
        side = {k: recorder_view([(minute(b['at']), b['amount']) for b in i['bookings']
                                  if b['genre'] == g and b['kind'] == k and minute(b['at']) <= q], q) for k in ('earn', 'spend')}
        s, e = side['earn'], side['spend']
        pick = {'sales': lambda a, b: a, 'expenditures': lambda a, b: b, 'balance': lambda a, b: a - b}[i['mode']]
        rows.append(dict(genre=g, periods={p: dict(sales=s[p], expenditures=e[p], balance=s[p] - e[p]) for p in PERIODS},
                         daysAgo=[pick(a, b) for a, b in zip(s['daysAgo'], e['daysAgo'])],
                         monthsAgo=[pick(a, b) for a, b in zip(s['monthsAgo'], e['monthsAgo'])]))
    return dict(rows=rows)


# --- Subsidiaries ---------------------------------------------------------------
def sub_profit(t, land):
    log = math.log(t + 1); prime = 0.01 + 0.01 * log; peak = 0.01 * (t + 1) * log + 0
    return trunc((prime * 2 if t < land else prime / 2) * (land - t) + peak)


def subsidiary_parameters(i):
    t, land = i['structurePrice'], i['landPrice']
    p = sub_profit(t, land); c = sub_profit(t, 0) + land
    return dict(profit=p, cost=c, sales=c + p)


def subsidiary_market(i):
    rnd = Stream(i['draws']); lands = iter(i['landValues']); half = i['kind'] == 'half'
    value = lambda: (lambda land: i['structurePrice'] + land + 10 * sub_profit(i['structurePrice'], land))(next(lands))
    delay = lambda: trunc(rnd.unit('time-length') * (40320 - 20160) + 20160)
    v = value(); src = adp = v; owned, listed, alive = i['initiallyOwned'], False, True
    due = minute(i['createdAt']) + delay()
    row = lambda at, kind, **x: dict(dict(at=at, kind=kind, **x), owned=owned, listed=listed, cityOwned=half or owned,
                                     nextDue=text(due) if alive else None, sourcePrice=src, adaptedPrice=adp)
    events = [row(i['createdAt'], 'create')]; receipts = []
    actions = sorted((minute(a['at']), a['kind']) for a in i['actions'])
    limit = minute(i['until'])
    while True:
        if actions and (not alive or actions[0][0] < due):
            t, kind = actions.pop(0); outcome = 'ok'
            if kind == 'remove':
                alive = listed = False
            elif kind == 'buy' and not owned and listed:
                owned, listed = True, False
                receipts.append(dict(at=text(t), kind='spend', genre=GENRE_ORDER[2], sourceAmount=src, adaptedAmount=adp))
            elif kind == 'sell' and owned:
                owned = False
                receipts.append(dict(at=text(t), kind='earn', genre=GENRE_ORDER[2], sourceAmount=src, adaptedAmount=adp))
            elif kind in ('buy', 'sell'):
                outcome = 'rejected'
            events.append(row(text(t), kind, outcome=outcome))
            continue
        if not alive or due > limit:
            break
        t = due; v = value(); src += v; adp = v
        if not owned:
            listed = False if listed else rnd.int('subsidiaries', 10) == 0
        due = t + delay()
        events.append(row(text(t), 'reprice'))
    return dict(random=rnd.finish(), events=events, receipts=receipts)


# --- Bank -----------------------------------------------------------------------
def loan_rate(minutes): return 0.045 + (minutes // YEAR) / 200
def deposit_rate(minutes): return (minutes // YEAR) / 400


def bank_terms(i):
    p, m = i['principal'], i['termDays'] * DAY; n = m // YEAR
    lr, dr = loan_rate(m), deposit_rate(m)
    li, di = trunc(p * lr * n), trunc(p * dr * n)
    return dict(years=n, debtRate=lr, depositRate=dr, debtInterestDue=li, depositInterestDue=di, debtAmountDue=p + li,
                depositAmountDue=p + di, debtRatePercent=100 * lr, depositRatePercent=100 * dr)


def bank_status(t):
    return 'holiday' if weekend(t) else 'open' if 9 <= hour(t) < 17 else 'closed'


def bank_hours(i):
    t = minute(i['at'])
    enter = t - t % 60 + (9 - hour(t)) * 60 + (DAY if hour(t) > 17 else 0)
    while weekend(enter): enter += DAY
    span = enter - t
    nxt = t if bank_status(t) == 'open' else t - t % DAY + 540 + (DAY if hour(t) >= 9 else 0)
    while weekend(nxt): nxt += DAY
    return dict(dow=wday(t), status=bank_status(t), isBusinessHour=not weekend(t) and 9 < hour(t) < 17,
                source=dict(spanToOpen=span, counterOpens=span <= 0, autoOpenAt=None if span <= 0 else text(t + span)),
                adapted=dict(admitted=bank_status(t) == 'open', nextOpening=text(nxt)))


def bank_settings(i):
    if i['settingsXml'] is None:
        row = next(r for r in read('economy-review.json')['contributions']
                   if r['sourceContribution']['contributionId'] == i['bundledMenu'])
        node = ET.fromstring(row['declarationXml']).find('settings')
    else:
        node = ET.fromstring(i['settingsXml'])
    hours = {'open': 9, 'close': 17}; flags = dict(canBorrow=True, canRepay=False, canDeposit=True, canCancel=False)
    gates = {'debt': ('canBorrow', 'repayable', 'canRepay'), 'deposit': ('canDeposit', 'cancelable', 'canCancel')}
    for e in node:
        if e.tag == 'businessHour':
            for k in hours:
                if e.get(k) is not None: hours[k] = max(0, min(24, int(e.get(k))))
        elif e.tag in gates:
            on, attr, extra = gates[e.tag]
            if e.get('available') == 'false': flags[on] = False
            elif e.get(attr) == 'true': flags[extra] = True
    return dict(openHour=hours['open'], closeHour=hours['close'], **flags,
                closeStatusTimer=hours['open'] % 24 != hours['close'] % 24)


def bank_trace(i, adapted, decided=False):
    # decided applies the P8-11 owner decisions on top of the adapted rules (never
    # used for P8-02 literals): ECON-D035 (ECON-Q001) takes the totals of a
    # closing repayment from the recalculation only, and ECON-D036 (ECON-Q002)
    # cancels a closed instrument's due callback with it.
    require(adapted or not decided, 'Decisions apply to the adapted trace only')
    cash = i['cash']; debts, deposits, made = [], [], []; tot = dict(debt=0, deposit=0); queue = []; seq = [0]; out = []
    limit = lambda: (5_000_000_000 if adapted else 5_000_000) - tot['debt']

    def due_amount(a):
        return a['corpus'] + trunc(a['corpus'] * a['rate'] * float(a['term'] // YEAR)) + (a['fixed'] if a['loan'] else 0)

    def today(a, t):
        if a['loan']:
            return a['corpus'] + trunc(a['corpus'] * a['rate'] * float(a['term'] // YEAR) * float((t - a['begin']) // a['term'])) + a['fixed']
        return a['corpus'] + trunc(a['corpus'] * 0.0025 * math.floor((t - a['begin']) / YEAR))

    def recalc():
        tot['debt'] = sum(map(due_amount, debts))
        tot['deposit'] = sum(map(due_amount, deposits if adapted else debts))

    def close(a):
        pool = debts if a['loan'] else deposits
        if adapted or not a['loan']:
            if a in pool: pool.remove(a)
            recalc()
        else:
            recalc()
            if a in pool: pool.remove(a)
        a['open'] = False

    def push(t, kind, a):
        heapq.heappush(queue, (t, seq[0], kind, made.index(a))); seq[0] += 1

    book = []
    def money(kind, v):
        nonlocal cash
        cash += v if kind == 'earn' else -v; book.append([kind, v])

    def emit(t, event, **x):
        nonlocal book
        out.append(dict(at=text(t), event=event, bookings=book, cash=cash, totalDebt=tot['debt'], totalDeposit=tot['deposit'],
                         limit=limit(), summaryLiabilities=tot['debt'] if adapted else 0, **x))
        book = []

    ops = sorted(((minute(o['at']), n, o) for n, o in enumerate(i['operations'])), key=lambda x: x[:2])
    end = minute(i['until'])
    while True:
        while queue and adapted and (decided or queue[0][2] == 'loanWarning') and not made[queue[0][3]]['open']:
            heapq.heappop(queue)
        if ops and (not queue or ops[0][0] < queue[0][0]):
            t, _, o = ops.pop(0); op = o['op']
            if op in ('borrow', 'deposit'):
                if op == 'borrow':
                    want = limit() if o['amount'] == 'max' else o['amount']; cap = limit()
                else:
                    want = o['amount'] if 'amount' in o else cash * o['percent'] // 100; cap = cash
                v = min(want, cap)
                a = None
                if v > 0:
                    term = o['years'] * YEAR
                    a = dict(loan=op == 'borrow', corpus=v, rate=(loan_rate if op == 'borrow' else deposit_rate)(term), begin=t,
                             term=term, due=t + term, fixed=0, renew=True, open=True)
                made.append(a)
                if a and a['loan']:
                    push(a['due'], 'loanDue', a); money('earn', v); push(a['due'] - 30 * DAY, 'loanWarning', a)
                    debts.append(a); tot['debt'] += v
                elif a:
                    push(a['due'], 'depositDue', a); money('spend', v); deposits.append(a); tot['deposit'] += v
                emit(t, op, principal=max(v, 0) if op == 'borrow' else v, clamped=want > cap)
            elif op == 'repay':
                chosen = [made[k] for k in o['loans']]; most = sum(today(a, t) for a in chosen); left = min(o['amount'], most)
                for a in chosen:
                    pay = today(a, t)
                    part = pay if pay < left else left
                    if part == today(a, t):
                        money('spend', part); close(a)
                        if not decided: tot['debt'] -= part
                    else:
                        real = trunc(part / (1.0 + a['rate'] * (t - a['begin']) / YEAR))
                        money('spend', part); a['fixed'] += part - real; a['corpus'] -= real
                        tot['debt'] -= part
                    if pay >= left: break
                    left -= pay
                emit(t, 'repay', clamped=o['amount'] > most)
            elif op == 'cancelNow':
                for k in o['deposits']:
                    a = made[k]; money('earn', due_amount(a) if t >= a['due'] else today(a, t)); close(a)
                emit(t, 'cancelNow')
            else:
                for k in o['deposits']: made[k]['renew'] = False
                emit(t, 'cancelAtDue')
            continue
        if not queue or queue[0][0] > end:
            break
        t, _, kind, k = heapq.heappop(queue); a = made[k]; orphan = not a['open']
        if kind == 'loanDue':
            money('spend', due_amount(a) - a['fixed']); close(a); emit(t, kind, loan=k, orphan=orphan)
        elif kind == 'loanWarning':
            emit(t, kind, loan=k, warned=adapted and a['open'], orphan=orphan)
        elif a['renew']:
            a.update(corpus=due_amount(a), rate=deposit_rate(a['term']), begin=t, due=a['due'] + a['term'])
            push(a['due'], 'depositDue', a); emit(t, 'depositRenewed', deposit=k, corpus=a['corpus'], due=text(a['due']), orphan=orphan)
        else:
            money('earn', due_amount(a)); close(a); emit(t, 'depositMatured', deposit=k, orphan=orphan)
    return out


def bank_traces(i):
    return dict(source=bank_trace(i, False), adapted=bank_trace(i, True))


# --- Stocks ---------------------------------------------------------------------
def trade(state, op, checked):
    p, total, buying = state['priceU'], state['numTotal'], op['kind'] == 'buy'
    n = min(op['amount'], state['numInMarket'] if buying else state['numOwn'])
    if n <= 0:
        return dict(amount=n, outcome='rejected')
    if checked:
        fee = p * n // 100; value = n * p + fee if buying else n * p - fee
        price = p + p * n // total if buying else p - p * n // total
        if not -INT32 <= price < INT32:
            return dict(amount=n, outcome='rejected-overflow')
    else:
        product = wrap(p * n); fee = tdiv(product, 100)
        value = wrap(product + fee if buying else product - fee); impact = tdiv(product, total)
        price = wrap(p + impact if buying else p - impact)
    owned = state['numOwn']; spent = state['moneySpend']
    average = lambda s, o: tdiv(s, o) if o else 0
    if buying:
        state.update(numOwn=owned + n, numInMarket=state['numInMarket'] - n, moneySpend=spent + value, priceU=price)
        outcome = 'new' if owned == 0 else 'update'
    else:
        rest = owned - n; basis = average(spent, owned) * rest
        state.update(numOwn=rest, numInMarket=state['numInMarket'] + n, moneySpend=basis if checked else wrap(basis), priceU=price)
        outcome = 'lost' if rest == 0 else 'update'
    return dict(amount=n, outcome=outcome, commission=fee, booking=['spend' if buying else 'earn', value],
                priceU=state['priceU'], numOwn=state['numOwn'], numInMarket=state['numInMarket'],
                moneySpend=state['moneySpend'], averageU=average(state['moneySpend'], state['numOwn']), perShare=state['priceU'] // 100)


def holding(st):
    return dict(priceU=st['priceU'], numOwn=st['numOwn'], numInMarket=st['numInMarket'], moneySpend=st['moneySpend'],
                averageU=tdiv(st['moneySpend'], st['numOwn']) if st['numOwn'] else 0, perShare=st['priceU'] // 100)


def stock_trades(i):
    out = {}
    for key, checked in (('source', False), ('adapted', True)):
        st = dict(i['state']); out[key] = [trade(st, op, checked) | holding(st) for op in i['operations']]
    return out


def clamp_level(v): return max(-80000, min(80000, v))
def steps_for(days): return (days * 6) ** 2 // 10
def aim(t): t['turning'] = trunc(t['target'] * (1 - 0.3) + t['current'] * 0.3)


def make_trend(rnd, current, reasonable, days, stream='stock-economy'):
    t = dict(current=current, target=clamp_level(reasonable), turning=0, velocity=0.0, acceleration=0.0, steps=steps_for(days))
    aim(t); t['velocity'] = float(rnd.two(stream, tdiv(abs(reasonable - current), t['steps'])))
    return t


def progress(t):
    t['acceleration'] = float(tdiv(t['turning'] - t['current'], t['steps']))
    before = t['velocity']; t['velocity'] = before + t['acceleration']
    if before * t['velocity'] <= 0: aim(t)
    t['current'] = trunc(t['current'] + t['velocity'])


def apply_level(level, value, intense=None):
    level = level if intense is None else trunc(intense * level)
    return trunc(value * (1.0 + level / (100000 * 4.0)))


def stock_trends(i):
    k = i['kind']
    if k == 'create':
        rnd = Stream({'stock-economy': i['draws']}); h = i['halfRange']
        c = rnd.two('stock-economy', h); r = rnd.two('stock-economy', h); t = make_trend(rnd, c, r, i['days'])
        return dict(random=rnd.finish(), trend=t)
    if k == 'apply':
        return dict(result=apply_level(i['level'], i['value'], i['intense']))
    t = dict(acceleration=0.0, **i['state']); t['velocity'] = float(t['velocity'])
    if k == 'gap':
        t.update(target=0, current=clamp_level(t['current'] - i['gap']), steps=steps_for(i['days']))
        return dict(trend=t)
    trace = []
    for _ in range(i['steps']):
        progress(t); trace.append(dict(t))
    return dict(trace=trace)


@cache
def stock_data(source_root=None):
    reviews = {r['path']: r for r in read('economy-review.json')['sourceReviews']}
    out = {}
    for name in DATA:
        path = STOCK + name
        if source_root:
            raw = git(source_root, 'show', f"{read('economy-review.json')['authority']['revision']}:trunk/{path}")
        else:
            raw = (ROOT / path if path.startswith('plugins/') else ROOT / 'content/bundled-v2/source/trunk' / path).read_bytes()
        require(hashlib.sha256(raw).hexdigest() == reviews[path]['sha256'], 'Stock data hash drift: ' + name)
        out[name] = ET.fromstring(raw.decode('cp932').split('?>', 1)[1])
    num = lambda e, k: int(e.get(k))
    types = [dict(id=b.get('id'), fixed=float(b.find('account').get('fixed')),
                  **{k: num(b.find('market'), a) for k, a in (('scale', 'scale'), ('cycle', 'cycle'), ('amp', 'amplitude'),
                                                              ('depend', 'ex_dependency'), ('progress', 'progressivity'))},
                  wb=num(b.find('weight'), 'brand'), wm=num(b.find('weight'), 'marketing'), wq=num(b.find('weight'), 'quality'))
             for b in out['typelist.xml'].iter('business')]
    companies = [dict(id=c.get('id'), type=c.get('type'), sales=num(c.find('performance'), 'sales'),
                      **{k: num(c.find('capacity'), k) for k in ('brand', 'marketing', 'quality', 'rationality', 'development')},
                      total=num(c.find('stock'), 'total'), share=num(c.find('stock'), 'share')) for c in out['companies.xml'].iter('company')]
    return types, companies, out['events.xml']


def company_score(c, t):
    weight = t['wb'] + t['wm'] + t['wq'] or 1
    return float(t['wb'] * c['brand'] ** 2 + t['wm'] * c['marketing'] ** 2 + t['wq'] * c['quality'] ** 2) / weight / 100


def company_accounts(c, t, supplied, scores, levels, prev, adapted):
    s = company_score(c, t); zero = scores == 0
    if t['scale'] > supplied:
        real = trunc(c['sales'] * (s + 3.5) / 4)
    elif zero:
        if not adapted: return dict(error='DivideByZeroException')
        real = 0
    else:
        real = tdiv(trunc(t['scale'] * s * trunc(c['sales'] * (s + 1.5) / 2)), scores)
    fixed = trunc(c['sales'] * t['fixed']); benefit = tdiv((real - fixed) * c['rationality'], 10); invest = 0; dividend = 0.0
    if benefit > 0:
        invest = trunc(benefit * (c['development'] / 10.0)); benefit -= invest; dividend = benefit / (100 * c['total'])
    future = (s * c['development'] / 10 * t['progress'] + s * (10 - t['progress'])) / 10
    if zero and not adapted: return dict(error='NaN-or-Infinity-share', salesReal=real)
    share = 0.0 if zero else future * c['sales'] / scores
    sales_future = 0 if zero else trunc(t['scale'] * share)
    proper = wrap(tdiv(sales_future, 100 * c['total']))
    price = wrap(apply_level(levels['economy'], apply_level(levels['type'], apply_level(levels['company'], proper)), t['depend'] / 10.0))
    return dict(score=s, salesReal=real, fixedExpense=fixed, benefit=benefit, invest=invest, dividendU=dividend, scoreFuture=future,
                share=share, salesFuture=sales_future, properPriceU=proper, priceU=price, gap=price - prev)


def aggregates(companies, types):
    agg = {}
    for c in companies:
        t = types[c['type']]; a = agg.setdefault(c['type'], [0, 0])
        a[0] += c['sales']; a[1] += trunc(c['sales'] * company_score(c, t))
    return agg


def stock_companies(i, source_root=None):
    types, companies, _ = stock_data(source_root); types = {t['id']: t for t in types}
    agg = aggregates(companies, types); c = next(x for x in companies if x['id'] == i['company']); t = types[c['type']]
    r = company_accounts(c, t, *agg[c['type']], i['levels'], 10000, False); p = r['priceU']
    float_ = c['total'] - min(c['share'], c['total']); most = min(float_, i['cash'] * 99 // p // 100) if p else 0
    need = -(-INT32 // p) if p else None
    src = wrap(wrap(most * p) + tdiv(wrap(p * most), 100)); adp = most * p + most * p // 100
    return dict(type=c['type'], supplied=agg[c['type']][0], totalScore=agg[c['type']][1], undersupplied=t['scale'] > agg[c['type']][0],
                **{k: r[k] for k in ('score', 'salesReal', 'fixedExpense', 'benefit', 'dividendU', 'properPriceU', 'priceU')},
                perShare=p // 100, numInMarket=float_, maxBuy=most, product=most * p, sourceSpend=src, adaptedSpend=adp,
                productExceedsInt32=most * p >= INT32, spendExceedsInt32=adp >= INT32,
                int32CrossingCapital=-(-(100 * need * p) // 99) if p and need <= float_ else None)


def stock_accounting(i):
    t = i['type']; cs = i['companies']
    supplied = sum(c['sales'] for c in cs); scores = sum(trunc(c['sales'] * company_score(c, t)) for c in cs)
    run = lambda adapted: [company_accounts(c, t, supplied, scores, i['levels'], i['prevPriceU'], adapted) for c in cs]
    return dict(supplied=supplied, totalScore=scores, source=run(False), adapted=run(True))


def stock_schedule(i):
    t0, end = minute(i['createdAt']), minute(i['until']); start = minute(i['reportFrom']) if i['reportFrom'] else t0
    rows = []
    for t in range(t0 - t0 % 60 + 60 * (t0 % 60 > 0), end + 1, 60):
        h = hour(t)
        if h % 6 not in (1, 4) or t < start: continue
        major = h % 6 == 1; new_day = major and h == 1
        rows.append(dict(at=text(t), kind='major' if major else 'minor', newDay=new_day, events=new_day,
                         monthlyAccounts=new_day and date(t)[2] == 1, progress=True,
                         uiRefresh=major or (not weekend(t) and 9 < h < 17), marketStatus=bank_status(t)))
    return dict(updates=rows)


def spans(text_):
    slots = [0, 30, 20, 10, 8, 4, 2, 1]
    for k, term in enumerate(reversed(text_.strip().split(',')[-6:] if text_.strip() else [])):
        scale = {'y': 365, 'm': 30, 'd': 1}.get(term[-1].lower())
        slots[k + 1] = int(term[:-1] if scale else term) * (scale or 1)
    return slots


def stock_events(i):
    if i['kind'] == 'spans':
        return dict(spans=spans(i['text']))
    rnd = Stream({'stock-economy': i['draws']}); sp, counts = i['spans'], i['counts']
    nxt = [i['dayOfMonth'] + rnd.int('stock-economy', sp[k]) for k in range(8)]; first = list(nxt); fired = []
    for day in i['elapsedDays']:
        for f in range(1, 8):
            if counts[f] and nxt[f] <= day:
                e = rnd.int('stock-economy', counts[f]); nxt[f] += sp[f] + rnd.two('stock-economy', sp[f] // 2)
                fired.append(dict(elapsedDay=day, frequency=f, event=e, next=nxt[f]))
    return dict(random=rnd.finish(), initial=first, fired=fired, final=nxt)


def stock_effects(i):
    rnd = Stream({'stock-effects': i['draws']}); v = i['value'] + rnd.two('stock-effects', 100) * i['dispersion'] / 100
    if i['field'] == 'trend':
        t = dict(acceleration=0.0, **i['current']); t['velocity'] = float(t['velocity']); base = t['target'] + 100000
        n = trunc(v * base) if i['byRatio'] else trunc(v + base)
        t.update(target=clamp_level(n - 100000), steps=steps_for(i['days'])); aim(t); result = t
    else:
        result = trunc(i['current'] * v) if i['byRatio'] else trunc(i['current'] + v)
    return dict(random=rnd.finish(), v=v, result=result)


def pick_branch(weights, r):
    for k, w in enumerate(weights):
        if r < w: return k
        r -= w
    raise ValueError('Branch walk overflow')


def stock_tables(i):
    rnd = Stream({'stock-tables': [i['draw']]})
    if i['kind'] == 'forEach':
        k = rnd.int('stock-tables', i['count'])
    else:
        k = pick_branch(i['weights'], rnd.int('stock-tables', sum(i['weights'])))
    return dict(random=rnd.finish(), index=k)


def stock_event_flows(i, source_root=None):
    types, companies, events = stock_data(source_root)
    node = next(d for d in events.iter('define') if d.get('id') == i['event']); rnd = Stream(i['draws']); apps = []

    def targets_of(action):
        return [c for c in action if c.tag == 'target' or (c.tag == 'randomize' and c.get('type') == 'target')]

    def resolve(target):
        if target.tag == 'target':
            return ('economy', None) if target.get('type') == 'economy' else (target.get('type'), target.get('rid'))
        pool = companies if target.get('for_each') == 'company' else types
        require(target.get('for_each') in ('company', 'business'), 'Unbundled branched target table')
        return ('company' if pool is companies else 'business', pool[rnd.int('stock-tables', len(pool))]['id'])

    def apply(effect, targets):
        if effect.tag == 'randomize':
            branches = [b for b in effect if b.tag == 'branch']
            chosen = branches[pick_branch([int(b.get('weight', '1')) for b in branches], rnd.int('stock-tables', sum(int(b.get('weight', '1')) for b in branches)))]
            (inner,) = [c for c in chosen if c.tag in ('effect', 'randomize')]
            return apply(inner, targets)
        resolved = [resolve(t) for t in targets]   # every effect enumerates its target again
        v = float(effect.get('value')) + rnd.two('stock-effects', 100) * float(effect.get('dispersion')) / 100
        for kind, rid in resolved:
            apps.append(dict(target=kind, rid=rid, field=effect.get('on'), by=effect.get('by'), v=v,
                             days=int(effect.get('days')) if effect.get('on') == 'trend' else None))

    for action in node.findall('action'):
        for effect in [c for c in action if c.tag == 'effect' or (c.tag == 'randomize' and c.get('type') == 'effect')]:
            apply(effect, targets_of(action))
    require(not node.findall('randomize') and node.find('follow_events') is None, 'Unbundled event structure')
    return dict(random=rnd.finish(), applications=apps)


def stock_creation(i, source_root=None):
    types = stock_data(source_root)[0] if i['types'] == 'bundled' else i['types']
    rnd = Stream({'stock-economy': i['draws']})
    c = rnd.two('stock-economy', 500); r = rnd.two('stock-economy', 500); economy = make_trend(rnd, c, r, 90)
    sp = spans('1,2,4,8,10,20,30'); nxt = [1 + rnd.int('stock-economy', sp[k]) for k in range(8)]; out = []
    for t in types:
        h = t['amp'] * 100000 // 2; c = rnd.two('stock-economy', h); r = rnd.two('stock-economy', h)
        out.append(dict(id=t['id'], **make_trend(rnd, c, r, t['cycle'] // 2)))
    return dict(random=rnd.finish(), businessTrend=economy, eventNext=nxt, types=out)


def stock_log(i):
    candle = lambda v: dict(start=v, high=v, low=v, end=v)
    def merge(c, o): c.update(end=o['end'], high=max(c['high'], o['high']), low=min(c['low'], o['low']))
    today, daily, monthly = candle(0), [candle(0) for _ in range(31)], [candle(0) for _ in range(31)]
    for op in i['operations']:
        if op['kind'] == 'price':
            merge(today, candle(op['value'] // 100))
        else:
            start = today['end']; merge(daily[0], today); merge(monthly[0], today); today = candle(start)
            daily = [candle(start)] + daily[:-1]
            if op['value'] == 1: monthly = [candle(start)] + monthly[:-1]
    shown = [dict(c) for c in daily]; merge(shown[0], today); months = [dict(c) for c in monthly]; merge(months[0], today)
    k = i['rows']
    return dict(today=today, daily=shown[:k], monthly=months[:k], priceChange=today['end'] - shown[1]['end'])


# --- Stadium --------------------------------------------------------------------
TEAM = '{2669F15B-66F2-4c77-8A48-1A20783EB9F5}'


@cache
def stadium_constants():
    row = next(r for r in read('economy-review.json')['contributions'] if r['sourceContribution']['contributionType'] == 'anonymous')
    e = ET.fromstring(row['declarationXml'])
    return int(e.findtext('price')), int(e.findtext('capacity'))


def opponents(doc):
    rows = [re.search(r'new OpponentTeam\("([^"]+)",(\d+),(\d+)\)', a['text']) for a in doc['sourceAnchors']
            if a['path'].endswith('OpponentTeam.cs')]
    return [(m.group(1), int(m.group(2)), int(m.group(3))) for m in rows]


def first_fixtures(t, rnd):
    y, m, _ = date(t); w = t + (max(0, 3 - m) * 30 * DAY)
    w += max(0, 5 - wday(w)) * DAY
    offset = DAY - (w - START) % DAY + (w - t) + 360; games = []
    for k in range(4):
        night = rnd.int('stadium', 2) != 1; g = t + offset + 7 * k * DAY + 300 * night
        games.append(dict(at=text(g), dow=wday(g), night=night, opponent=rnd.int('stadium', 18)))
    return games


def stadium_schedule(i):
    t = minute(i['builtAt']); rnd = Stream({'stadium': i['draws']}); games = first_fixtures(t, rnd); price, _ = stadium_constants()
    return dict(random=rnd.finish(), booking=dict(kind='spend', genre=TEAM, amount=price), decayAt=text(t + 30 * DAY),
                newYearAt=text(t + ((13 - date(t)[1]) * 30 + 5) * DAY), games=games)


def play(state, t, opp, rnd, table):
    cap = max(10000, state['capacity']); name, strength, pop = table[opp]
    m, w, d = state['matches'], state['wins'], state['draws']
    if m == 0:
        branch = 'first'; raw = rnd.int('stadium', (cap - 9000) * 3 // 8) + (cap - 9000) * 5 // 8 + state['popularity'] * 50 + pop * 40
    elif m == d:
        branch = 'allDraws'; raw = rnd.int('stadium', (cap - 7000) // 2) + (cap - 7000) // 2 + state['popularity'] * 50 + pop * 20
    else:
        branch = 'record'
        raw = tdiv(wrap(rnd.int('stadium', cap - 7000) * w), m - d) + (cap - 7000) // 3 + state['popularity'] * 50 + pop * 20
    audience = min(cap, raw); state['matches'] = m + 1
    hi, lo = sorted(math.floor(6.0 * rnd.unit('stadium') ** 1.4) for _ in range(2))[::-1]
    bar = tdiv(state['strength'] - strength, 5) + 50
    if hi == lo: result = 'draw'
    else: result = 'win' if rnd.int('stadium', 100) < bar else 'loss'
    state['popularity'] = {'win': min(100, state['popularity'] + 1), 'loss': max(0, state['popularity'] - 1)}.get(result, state['popularity'])
    later = t + (91 if date(t)[1] == 12 else 28) * DAY; follow = rnd.int('stadium', 18)
    state['wins'] += result == 'win'; state['draws'] += result == 'draw'
    return dict(branch=branch, rawAudience=raw, audience=audience, entering=audience // 3, scores=[hi, lo], threshold=bar, result=result,
                score=f'{lo}-{hi}' if result == 'loss' else f'{hi}-{lo}', popularity=state['popularity'],
                record=dict(matches=state['matches'], wins=state['wins'], draws=state['draws'],
                            losses=state['matches'] - state['wins'] - state['draws']),
                receipts=[dict(kind='spend', genre=TEAM, amount=cap * 1000), dict(kind='earn', genre=TEAM, amount=audience * 2000)],
                nextGame=dict(at=text(later), opponent=follow),
                population=[dict(at=text(t), populs=None, enters=audience // 3), dict(at=text(t + 60), populs=audience // 3, enters=10),
                            dict(at=text(t + 180), populs=10, enters=10)], timeoutAt=text(t + 28 * DAY))


def stadium_games(i, doc):
    rnd = Stream({'stadium': i['draws']}); st = dict(i['stadium'])
    r = play(st, minute(i['at']), i['opponent'], rnd, opponents(doc)); r['random'] = rnd.finish()
    return r


def stadium_upkeep(i):
    k, st = i['kind'], i.get('state'); spend = [dict(kind='spend', genre=TEAM, amount=10_000_000)]
    if k == 'decay': return dict(strength=max(0, st['strength'] - 2), popularity=max(0, st['popularity'] - 2), receipts=[])
    if k == 'reinforce': return dict(strength=min(100, st['strength'] + 10), popularity=st['popularity'], receipts=spend)
    if k == 'pr': return dict(strength=st['strength'], popularity=min(100, st['popularity'] + 10), receipts=spend)
    if k == 'newYear':
        return dict(record=dict(matches=0, wins=0, draws=0, losses=0),
                    label=dict(wins=st['wins'], losses=st['matches'] - st['wins'] - st['draws'], draws=st['draws']),
                    nextAt=text(minute(i['at']) + 365 * DAY))
    survivors = [p for p in i['pending'] if p['kind'] not in ('gameDate', 'decay', 'newYear')]
    # StadiumStructure.remove calls base.remove(): PThreeDimStructure.remove spends
    # STRUCTURE_DESTRUCTION_UNIT_COST * size.x * size.y = 500000 * 10 * 6 under
    # SUBSIDIARIES (P8-17 finding ECON-F006; P8-02 recorded no booking).
    booking = dict(kind='spend', genre=GENRE_ORDER[2], amount=500_000 * 10 * 6)
    return dict(source=dict(remaining=survivors, booking=booking), adapted=dict(remaining=[], booking=booking))


def stadium_season(i, doc):
    t0, end = minute(i['builtAt']), minute(i['until']); rnd = Stream({'stadium': i['draws']}); table = opponents(doc)
    price, cap = stadium_constants(); q = []; n = 0
    for g in first_fixtures(t0, rnd):
        heapq.heappush(q, (minute(g['at']), n, 'game', g['opponent'])); n += 1
    heapq.heappush(q, (t0 + 30 * DAY, n, 'decay', None)); heapq.heappush(q, (t0 + ((13 - date(t0)[1]) * 30 + 5) * DAY, n + 1, 'newYear', None)); n += 2
    st = dict(strength=30, popularity=30, matches=0, wins=0, draws=0, capacity=cap)
    out = [dict(at=i['builtAt'], event='built', receipts=[dict(kind='spend', genre=TEAM, amount=price)])]
    while q and q[0][0] <= end:
        t, _, kind, x = heapq.heappop(q)
        if kind == 'game':
            r = play(st, t, x, rnd, table); heapq.heappush(q, (minute(r['nextGame']['at']), n, 'game', r['nextGame']['opponent']))
            out.append(dict(at=text(t), event='game', opponent=x, audience=r['audience'], score=r['score'], result=r['result'],
                            popularity=st['popularity'], record=r['record'], receipts=r['receipts'], next=r['nextGame']['at']))
        elif kind == 'decay':
            st['popularity'], st['strength'] = max(0, st['popularity'] - 2), max(0, st['strength'] - 2)
            heapq.heappush(q, (t + 30 * DAY, n, 'decay', None))
            out.append(dict(at=text(t), event='decay', strength=st['strength'], popularity=st['popularity']))
        else:
            st.update(matches=0, wins=0, draws=0); heapq.heappush(q, (t + 365 * DAY, n, 'newYear', None)); out.append(dict(at=text(t), event='newYear'))
        n += 1
    return dict(random=rnd.finish(), events=out)


EVALUATORS = dict(genres=genres, ledger=ledger, bankruptcySettings=bankruptcy_settings, recorders=recorders, reports=reports,
                  subsidiaryParameters=subsidiary_parameters, subsidiaryMarket=subsidiary_market,
                  bankTerms=bank_terms, bankHours=bank_hours, bankSettings=bank_settings, bankTraces=bank_traces,
                  stockTrades=stock_trades, stockTrends=stock_trends, stockCompanies=stock_companies,
                  stockAccounting=stock_accounting, stockSchedule=stock_schedule, stockEvents=stock_events,
                  stockEffects=stock_effects, stockTables=stock_tables, stockEventFlows=stock_event_flows,
                  stockCreation=stock_creation, stockLog=stock_log, stadiumSchedule=stadium_schedule,
                  stadiumGames=stadium_games, stadiumUpkeep=stadium_upkeep, stadiumSeason=stadium_season)
DATA_FAMILIES = {'stockCompanies', 'stockEventFlows', 'stockCreation'}
DOC_FAMILIES = {'stadiumGames', 'stadiumSeason'}


def evaluate(family, case_input, doc, source_root=None):
    if family in DATA_FAMILIES:
        return EVALUATORS[family](case_input, source_root)
    if family in DOC_FAMILIES:
        return EVALUATORS[family](case_input, doc)
    return EVALUATORS[family](case_input)


def matrix(doc):
    return {k: v for k, v in doc.items() if k not in ('sha256', 'groups')} | {
        'groups': {k: {a: b for a, b in g.items() if a != 'cases'} | {
            'cases': [{a: b for a, b in c.items() if a != 'expected'} for c in g['cases']]} for k, g in doc['groups'].items()}}


def equal(a, b):
    if type(a) is not type(b): return False
    if isinstance(a, dict): return a.keys() == b.keys() and all(equal(a[k], b[k]) for k in a)
    if isinstance(a, list): return len(a) == len(b) and all(equal(x, y) for x, y in zip(a, b))
    return a == b


def validate(doc, source_root=None):
    original = deepcopy(doc); review = read('economy-review.json')
    require(doc['slice'] == 'P8-02' and doc['status'] == 'independent-source-fixtures' and
            doc['runtimeStatus'] == 'economy-gameplay-unimplemented', 'Overclaimed fixture scope')
    require(doc['authority'] == review['authority'], 'Authority drift')
    require(doc['sha256'] == digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Fixture digest drift')
    require(digest(matrix(doc)) == MATRIX_SHA256, 'Reviewed input/mapping matrix drift')
    for name, sha in doc['inputs'].items():
        require(hashlib.sha256((ROOT / 'doc/parity' / name).read_bytes()).hexdigest() == sha, 'Prerequisite hash drift: ' + name)
    require(doc['sources'] == review['sourceReviews'], 'Source binding drift')
    sources = {r['path']: r for r in doc['sources']}
    bound = {(p, b['line']): b['text'] for p, r in sources.items() for b in r['bindings']}
    for a in doc['sourceAnchors']:
        require(a['path'] in sources and a['text'].strip() and bound.get((a['path'], a['line']), a['text']) == a['text'],
                'Anchor disagrees with pinned excerpt')
    require(len(opponents(doc)) == 18 and [o['name'] for o in doc['stadiumOpponents']] == [o[0] for o in opponents(doc)],
            'Opponent table drift')
    if source_root:
        rev = doc['authority']['revision']
        for path, row in sources.items():
            raw = git(source_root, 'show', f'{rev}:trunk/{path}')
            require(hashlib.sha256(raw).hexdigest() == row['sha256'], 'Pinned source drift: ' + path)
            lines = raw.decode(row['encoding']).splitlines()
            require(all(lines[b['line'] - 1] == b['text'] for b in row['bindings']), 'Pinned excerpt drift: ' + path)
            require(all(lines[a['line'] - 1] == a['text'] for a in doc['sourceAnchors'] if a['path'] == path),
                    'Derivation anchor drift: ' + path)
    require(doc['groups'].keys() == EVALUATORS.keys(), 'Fixture family drift')
    decisions = {d['id']: d for d in review['decisions']}
    ids = {}; count = 0
    for family, g in doc['groups'].items():
        require(g['sources'] and set(g['sources']) <= sources.keys() and g['runtimeOwner'] and g['derivation'] and g['acceptance'],
                'Unbound fixture family')
        for c in g['cases']:
            require(c['id'] not in ids and c['classification'] in CLASSIFICATIONS and
                    set(c.get('decisions', [])) <= decisions.keys(), 'Duplicate/unclassified fixture')
            ids[c['id']] = (family, c); count += 1
            try:
                result = evaluate(family, c['input'], doc, source_root)
            except OverflowError as e:
                result = dict(error=str(e))
            require(equal(result, c['expected']), f'Expectation mismatch: {family}/{c["id"]}\nactual={result}\nexpected={c["expected"]}')
    corrections = {d for d, r in decisions.items() if r['status'] == 'owner-directed-correction'}
    require({r['decision'] for r in doc['corrections']} == corrections, 'Correction coverage drift (ECON-F001)')
    for r in doc['corrections']:
        require(r['fixtures'] and r['source'] and r['adapted'] and all(
            f in ids and ids[f][1]['classification'] == 'source-and-correction' for f in r['fixtures']), 'Unbound correction fixture')
    scenarios = {s['id']: s for s in read('exav-scenarios.json')['scenarios']}
    differences = {s['id']: s for s in read('exav-scenarios.json')['differences']}
    require({b['id'] for b in doc['scenarioBindings']} == {f'EXAV-SCN-{k:03}' for k in range(25, 30)} and all(
        b['expectedSha256'] == digest(scenarios[b['id']]['expected']) and b['fixtures'] and set(b['fixtures']) <= ids.keys() and b['acceptance']
        for b in doc['scenarioBindings']), 'Scenario binding drift')
    require({b['id'] for b in doc['differenceBindings']} == {'EXAV-SCN-D02', 'EXAV-SCN-D04'} and all(
        b['findingSha256'] == digest(differences[b['id']]['finding']) and set(b['fixtures']) <= ids.keys() and b['acceptance']
        for b in doc['differenceBindings']), 'Difference binding drift')
    streams = {s['id'] for s in review['streams']}
    require({r['stream'] for r in doc['randomContracts']} == streams and all(
        r['order'] and r['noDraw'] and set(r['sources']) <= sources.keys() and set(r['decisions']) <= decisions.keys()
        for r in doc['randomContracts']), 'Random contract drift')
    used = {d['stream'] for _, c in ids.values() for d in c['expected'].get('random', [])}
    require(used <= streams, 'Undeclared random stream')
    questions = {q['id']: q for q in doc['ownerQuestions']}
    for q in questions.values():
        require(q['owner'] and q['finding'] and q['recommendation'] and q['status'].startswith('open-') and
                set(q['decisions']) <= decisions.keys() and q['fixtures'] and set(q['fixtures']) <= ids.keys(), 'Unbound owner question')
    for f, c in ids.values():
        require(set(c.get('ownerQuestions', [])) == {q for q, r in questions.items() if c['id'] in r['fixtures']},
                'Nonreciprocal owner question')
    require(doc == original, 'Evaluator mutated input')
    return dict(cases=count, families=len(doc['groups']), sources=len(sources), anchors=len(doc['sourceAnchors']),
                corrections=len(doc['corrections']), randomContracts=len(doc['randomContracts']),
                ownerQuestions=len(questions), runtimeAcceptance=False)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.add_argument('--source-root', type=Path)
    args = p.parse_args()
    print(json.dumps(validate(json.loads(FIXTURES.read_text()), args.source_root), sort_keys=True))


if __name__ == '__main__':
    main()
