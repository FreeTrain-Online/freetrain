#!/usr/bin/env python3
"""Read-only P8-11 check of the owner-decided bank traces (ECON-D035/D036).

The P8-02 fixtures keep ECON-Q001/Q002 as they stood when the fixtures were signed:
their adapted bank literals apply ECON-D011 as worded and keep the surviving due
callbacks. The owner settled both questions on 5 December 2026. This record holds the
decided traces as checked-in literals; the check re-derives every one with the P8-02
oracle in its decided mode and compares. It never writes expectations.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/economy-bank-decisions.json'
SPEC = importlib.util.spec_from_file_location('economy_fixtures', ROOT / 'scripts/economy-fixtures.py')
oracle = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(oracle)
require = oracle.require


def validate(doc):
    original = json.loads(json.dumps(doc))
    require(doc['slice'] == 'P8-11' and doc['status'] == 'owner-decided-bank-traces', 'Overclaimed record scope')
    require(doc['sha256'] == oracle.digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Record digest drift')
    fixtures_raw = oracle.FIXTURES.read_bytes()
    require(hashlib.sha256(fixtures_raw).hexdigest() == doc['fixturesSha256'], 'P8-02 fixture hash drift')
    oracle.validate(json.loads(fixtures_raw))  # the P8-02 literals themselves still hold
    fixtures = json.loads(fixtures_raw)
    questions = {q['id']: q for q in fixtures['ownerQuestions']}
    decisions = {d['id']: d for d in doc['decisions']}
    require(set(decisions) == {'ECON-D035', 'ECON-D036'} and
            {d['question'] for d in decisions.values()} == set(questions), 'Decision/question coverage drift')
    for d in decisions.values():
        require(d['status'] == 'owner-directed-correction' and d['decidedOn'] and d['exavDiscrepancy'] and
                d['adaptedBehavior'] and d['codeComment'] and d['fixtures'] == questions[d['question']]['fixtures'],
                'Unbound decision: ' + d['id'])
    cases = {c['id']: c for c in fixtures['groups']['bankTraces']['cases']}
    require([t['id'] for t in doc['traces']] == list(cases), 'Trace coverage drift')
    differing = 0
    for t in doc['traces']:
        c = cases[t['id']]
        decided = oracle.bank_trace(c['input'], True, True)
        require(oracle.equal(decided, t['decided']), f'Decided trace mismatch: {t["id"]}\nactual={decided}')
        affected = sorted(c.get('ownerQuestions', []))
        require(t['ownerQuestions'] == affected, 'Owner question binding drift: ' + t['id'])
        # Cases without an owner question keep the P8-02 adapted literal exactly.
        require((decided != c['expected']['adapted']) == bool(affected), 'Unexpected decided difference: ' + t['id'])
        differing += bool(affected)
    require(doc == original, 'Evaluator mutated input')
    return dict(traces=len(doc['traces']), differing=differing, decisions=len(decisions))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--check', action='store_true', required=True)
    p.parse_args()
    print(json.dumps(validate(json.loads(RECORD.read_text())), sort_keys=True))


if __name__ == '__main__':
    main()
