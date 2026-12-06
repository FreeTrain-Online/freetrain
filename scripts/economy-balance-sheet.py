#!/usr/bin/env python3
"""Read-only P8-21 check of the computed balance sheet.

The balance sheet is a port adaptation of ExAV BalanceSheetForm, whose
core/res/balanceSheet.html shows literal sample values. Its lines are named ExAV
quantities (ECON-D007, amended by the owner as ECON-D041 and ECON-D042):

* cash          AccountManager.liquidAssets: the initial cash, plus every booked
                revenue, minus every expenditure, plus each rescue's increment;
* deposits      BankModule.totalDeposit (ECON-D041), counted by deposits held;
* securities    StockCompanyModule.calcTotalAssessedAmount: currentPriceU x numOwn
                summed over the retained stocks;
* subsidiaries  SubsidiaryCompany.price summed over the owned companies (fixed and
                variable owners by their owned flag, halves by ownedHalves, ECON-D008);
* land          World.landValue at each owned land parcel (what selling it earns):
                int(Q[h+1, v+1] ** landValuePower) x 10 at the parcel's storage cell
                (CITY-D001 reads the next H/V cell);
* trains        Train.sell's reimbursement price(length) / (useYears + 2) (ECON-D042),
                0 without a purchase time;
* loans         BankModule.totalDebt (ECON-D041), the only liability (ECON-D005);
* assets, liabilities and net = assets - liabilities, with no overflow.

The model reads each committed save as JSON and the bundled catalog's train prices.
It imports no production, client or content-compiler code, and it never writes
expectations: the checked-in record is authored separately and only compared here.
"""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-balance-sheet.json'
CATALOG = ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json'
YEAR = 365 * 24 * 60
LINES = ('deposits', 'securities', 'subsidiaries', 'land', 'trains')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(v):
    return hashlib.sha256(json.dumps(v, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def train_prices(catalog):
    """Per-car price of every bundled train contribution (ParamTrainImpl price)."""
    return {r['id']: int(r['fields']['price']) for r in catalog['renderRecipes']
            if r.get('handler') == 'train-composition' and 'price' in r.get('fields', {})}


def cash(accounts):
    total = int(accounts['initialCash'])
    increment = int(accounts['bankruptcyIncrement'])
    for t in accounts['transactions']:
        total += int(t.get('revenue', '0')) - int(t.get('expenditure', '0')) + int(t['topUps']) * increment
        require(total == int(t['cashAfter']), f"cash drift at journal entry {t['sequence']}")
    return total


def storage(x, y, vertical):
    """Isometric location -> (H, V): Center = (V - 1) / 2, H = (xx + y) >> 1, V = y - xx."""
    xx = x - (vertical - 1) // 2
    return (xx + y) >> 1, y - xx


def land_value(heat, power, x, y, vertical):
    h, v = storage(x, y, vertical)
    q = heat['q'][(h + 1) * (heat['verticalSize'] + 2) + (v + 1)]
    return int(float(q) ** power) * 10


def line(values):
    values = list(values)
    return dict(amount=str(sum(values)), count=len(values))


def sheet(save, prices):
    """The balance sheet of one save, from its JSON alone."""
    m = save['mixed']
    now = int(save['clock']['absoluteMinute'])
    economy = m.get('economy') or {}
    bank = economy.get('bank') or dict(loans=[], deposits=[], totalDebt='0', totalDeposit='0')
    stocks = economy.get('stocks') or dict(companies=[])
    halves = set((economy.get('subsidiaries') or {}).get('ownedHalves', []))
    city = m.get('city')
    owned = []
    if city:
        for s in city['structures']:
            if s.get('subsidiary') is None or s['construction']:
                continue
            if (s['id'] in halves) if s['halves'] else s['owned']:
                owned.append(int(s['subsidiary']['marketPrice']))
    land = []
    if city:
        power = city['settings']['landValuePower']
        land = [land_value(city['heat'], power, p['location']['x'], p['location']['y'], save['map']['height'])
                for p in city['properties']]
    trains = []
    for t in (m.get('fleet') or dict(trains=[]))['trains']:
        if t['purchaseMinute'] is None:
            trains.append(0)
            continue
        years = (now - int(t['purchaseMinute'])) // YEAR
        trains.append(prices[t['definition']['contributionId']] * len(t['cars']) // (years + 2))
    lines = dict(
        deposits=dict(amount=str(int(bank['totalDeposit'])), count=len(bank['deposits'])),
        securities=line(c['price'] * c['owned'] for c in stocks['companies'] if c['owned'] > 0),
        subsidiaries=line(owned), land=line(land), trains=line(trains))
    c = cash(m['accounts'])
    assets = c + sum(int(lines[k]['amount']) for k in LINES)
    loans = dict(amount=str(int(bank['totalDebt'])), count=len(bank['loans']))
    liabilities = int(loans['amount'])
    return dict(minute=now, cash=str(c), **lines, assets=str(assets), loans=loans,
                liabilities=str(liabilities), net=str(assets - liabilities))


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-21' and doc['status'] == 'independent-balance-sheet-prediction', 'Overclaimed record scope')
    require(doc['decisions'] == ['ECON-D007', 'ECON-D041', 'ECON-D042'], 'Decision drift')
    require(doc['sha256'] == digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    catalog_bytes = CATALOG.read_bytes()
    require(hashlib.sha256(catalog_bytes).hexdigest() == doc['catalogSha256'], 'Catalog drift')
    prices = train_prices(json.loads(catalog_bytes))
    for point in ('open', 'stepped'):
        raw = (ROOT / doc['paths'][point]).read_bytes()
        require(hashlib.sha256(raw).hexdigest() == doc['saves'][point], f'Save drift: {point}')
        require(sheet(json.loads(raw), prices) == doc['sheets'][point], f'Prediction mismatch: {point}')
    a, b = doc['sheets']['open'], doc['sheets']['stepped']
    require(b['minute'] == a['minute'] + 1, 'The stepped save is not one minute later')
    require(all(a[k]['count'] > 0 for k in LINES) and a['loans']['count'] > 0, 'Coverage gap: an empty line')
    require(a['securities'] != b['securities'] and all(a[k] == b[k] for k in ('cash', 'deposits', 'subsidiaries', 'land', 'trains', 'loans')),
            'The step must reprice the holdings and nothing else')
    require(doc == original, 'Evaluator mutated input')
    return dict(points=2, net=a['net'], steppedNet=b['net'])


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
