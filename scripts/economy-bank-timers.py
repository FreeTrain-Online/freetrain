#!/usr/bin/env python3
"""Read-only P8-25 check of the bank-timer prediction (loan warning, loan due, deposit due).

The P8-23 city cannot reach a bank timer inside its 100-day horizon: the counter only
offers terms of 1, 3 or 5 years. P8-25 therefore runs the three timers on the P8-24
economy world, which opens one loan and one deposit with explicit terms. This model
re-derives, from those inputs and the P8-11 decided rules (ECON-D011/D012/D035/D036 of
scripts/economy-fixtures.py), every timer event, its bank bookings and the bank's state
after it. It imports no production, client or content-compiler code.

* the loan warning is a no-op for the books: it fires `term - 30 days` into the loan and
  only clears its callback;
* the loan due spends `amountDue - fixedInterest` under `bankLoanDue`, removes the loan and
  recalculates both running totals from the remaining instruments (ECON-D011);
* the deposit due renews by compounding: the principal becomes the amount due, the start
  becomes the due minute, the due moves on by one term, nothing is booked and the running
  totals are not recalculated (FixedDeposit STATUS_UPDATING).

Interest is `trunc(corpus * rate * whole_years_of_term)`: the source divides two integers,
so a term under a year earns none. The record's inputs are only the world's clock minute,
the two instruments and the horizon; the C# test asserts each against the production world
and compares every event. It never writes expectations: the checked-in record is authored
separately and only compared here.
"""
import argparse
import heapq
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-bank-timers.json'
SPEC = importlib.util.spec_from_file_location('economy_fixtures', ROOT / 'scripts/economy-fixtures.py')
oracle = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(oracle)
require, trunc, text, DAY, YEAR = oracle.require, oracle.trunc, oracle.text, oracle.DAY, oracle.YEAR
WARNING_LEAD = 30 * DAY


def due_amount(a):
    return a['corpus'] + trunc(a['corpus'] * a['rate'] * float(a['term'] // YEAR)) + a.get('fixed', 0)


def state(loans, deposits, debt, deposit):
    return dict(loans=[[a['id'], a['corpus'], text(a['begin']), text(a['due']), a['fixed']] for a in loans],
                deposits=[[a['id'], a['corpus'], text(a['begin']), text(a['due']), True] for a in deposits],
                totalDebt=debt, totalDeposit=deposit)


def predict(i):
    t0, until = i['builtMinute'], i['untilMinute']
    require(text(t0) == i['built'] and text(until) == i['until'], 'Input minute drift')
    l, d = i['loan'], i['deposit']
    require(l['termMinutes'] > WARNING_LEAD, 'A loan term must exceed the warning lead')
    loans = [dict(id=l['id'], corpus=l['principal'], rate=oracle.loan_rate(l['termMinutes']), term=l['termMinutes'],
                  begin=t0, due=t0 + l['termMinutes'], fixed=0)]
    deposits = [dict(id=d['id'], corpus=d['principal'], rate=oracle.deposit_rate(d['termMinutes']), term=d['termMinutes'],
                     begin=t0, due=t0 + d['termMinutes'], fixed=0)]
    debt, deposited = l['principal'], d['principal']
    # Registration order breaks ties: the loan's due, its warning, then the deposit's due.
    queue = [(loans[0]['due'], 0, 'LoanDue'), (loans[0]['due'] - WARNING_LEAD, 1, 'LoanWarning'), (deposits[0]['due'], 2, 'DepositDue')]
    heapq.heapify(queue)
    events = []
    while queue and queue[0][0] <= until:
        t, order, kind = heapq.heappop(queue)
        bookings = []
        if kind == 'LoanDue':
            loan = loans.pop()
            bookings.append(['bankLoanDue', 0, due_amount(loan) - loan['fixed']])
            debt = sum(map(due_amount, loans)); deposited = sum(map(due_amount, deposits))
        elif kind == 'DepositDue':
            a = deposits[0]
            a.update(corpus=due_amount(a), begin=t, due=a['due'] + a['term'])
            heapq.heappush(queue, (a['due'], order + 10, 'DepositDue'))
        events.append(dict(at=text(t), kind=kind, bookings=bookings, bank=state(loans, deposits, debt, deposited)))
    return events


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-25' and doc['status'] == 'independent-bank-timer-prediction', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    events = predict(doc['inputs'])
    require(oracle.equal(events, doc['events']), f'Bank timer prediction drift\nactual={events}')
    kinds = [e['kind'] for e in events]
    require(kinds.count('LoanWarning') == 1 and kinds.count('LoanDue') == 1 and kinds.count('DepositDue') >= 1,
            'The record must cover the loan warning, the loan due and a deposit due')
    require(doc == original, 'Evaluator mutated input')
    return dict(events=len(events), kinds=sorted(set(kinds)))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
