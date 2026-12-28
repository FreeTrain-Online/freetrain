#!/usr/bin/env python3
"""Validate and summarize P8-26 economy capacity evidence; report misses without waivers.

Reads the probe's `measurement.json` (`TerrainTransportProbe --economy-capacity`), checks it
against the ECON-CAP budgets of doc/parity/parity-economy-capacity.md and writes the condensed
results with every miss carrying an owner. No limit is raised and nothing is waived.
"""
import argparse
import hashlib
import json
import platform
import subprocess
from pathlib import Path

SLOWEST_MS = 400                 # slowest nominal clock: 24 s per simulated hour
LIMITS = dict(mixedBytes=16 * 1024 * 1024, pendingCallbacks=65536, bankAssets=8192, stadiums=256, accountWindow=8192)
BUDGETS = dict(
    minuteMs=SLOWEST_MS,         # ECON-CAP-TICK: every minute class p95 and the maximum
    plainFactor=1.25,            # ECON-CAP-TICK: loaded plain-minute p50 against the unloaded city
    commandP95Ms=100,            # ECON-CAP-COMMAND: owner command, server side
    reportP95Ms=100,             # ECON-CAP-REPORT
    saveBytes=16 * 1024 * 1024,  # ECON-CAP-SIZE: save and join packet
    frameP95Ms=1000 / 30, localFeedbackP95Ms=100, rtt100FeedbackP95Ms=250, minimumClockProgressFraction=.9,
    budgetLoad=dict(stadiums=8, counterInstruments=32, burstInstruments=256, held=71, subsidiariesBought=64),
)


def command(*args):
    return subprocess.check_output(args, text=True).strip()


def environment():
    result = dict(os=platform.platform(), architecture=platform.machine(),
                  dotnet=command('dotnet', '--version'), deno=command('deno', '--version').splitlines()[0])
    if platform.system() == 'Darwin':
        result['hardware'] = {key: command('sysctl', '-n', key) for key in ('hw.model', 'machdep.cpu.brand_string', 'hw.memsize', 'hw.logicalcpu')}
        result['macOS'] = command('sw_vers', '-productVersion')
    return result


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def cls(report, name):
    return report['classes'].get(name)


def summarize(root, mode, browser):
    m = json.loads((root / mode / 'measurement.json').read_text())
    misses = []

    def miss(id, text, owner='P11'):
        misses.append(dict(id=id, owner=owner, finding=text))

    base, loaded = m['baseline'], m['loaded']
    plain_base = cls(base, 'plain')['p50'] if cls(base, 'plain') else None
    plain_loaded = cls(loaded, 'plain')['p50'] if cls(loaded, 'plain') else None
    factor = plain_loaded / plain_base if plain_base and plain_loaded else None

    classes = {}
    for name in sorted(set(base['classes']) | set(loaded['classes'])):
        b, l = cls(base, name), cls(loaded, name)
        classes[name] = dict(baseline=b, loaded=l)
        if l and (l['p95'] > BUDGETS['minuteMs'] or l['max'] > BUDGETS['minuteMs']):
            miss('ECON-CAP-TICK-' + name, f"loaded {name} minutes: p95 {l['p95']:.0f} ms, max {l['max']:.0f} ms against {BUDGETS['minuteMs']} ms"
                 + (f" (unloaded {b['p95']:.0f}/{b['max']:.0f} ms)" if b else ' (no unloaded sample)'))
    if factor and factor > BUDGETS['plainFactor']:
        miss('ECON-CAP-TICK-plain-factor', f'loaded plain-minute p50 is {factor:.2f}x the unloaded city')

    sizes = dict(fixture=m['fixture']['census']['saveBytes'], preFill=m['preFill']['saveBytes'], filled=m['fill']['census']['saveBytes'],
                 final=m['final']['saveBytes'], packet=m['final']['packetBytes'])
    if max(sizes['final'], sizes['packet']) > BUDGETS['saveBytes']:
        miss('ECON-CAP-SIZE', f"loaded save {sizes['final']} / packet {sizes['packet']} bytes exceed {BUDGETS['saveBytes']}")

    days = m['days']
    growth = None
    if len(days) >= 2:
        first, last = days[0]['census'], days[-1]['census']
        span = int(days[-1]['day']) - int(days[0]['day'])
        growth = dict(days=span, bytesPerDay=(last['saveBytes'] - first['saveBytes']) / span,
                      projectedYearBytes=last['saveBytes'] + 365 * (last['saveBytes'] - first['saveBytes']) / span)
        if growth['projectedYearBytes'] > BUDGETS['saveBytes']:
            miss('ECON-CAP-GROWTH', f"projected one-year save {growth['projectedYearBytes']:.0f} bytes exceeds {BUDGETS['saveBytes']}")

    commands = {k: v['ms'] for k, v in m['commands'].items() if isinstance(v, dict) and 'results' in v}
    for k, v in commands.items():
        if v['p95'] > BUDGETS['commandP95Ms']:
            miss('ECON-CAP-COMMAND-' + k, f"{k} p95 {v['p95']:.0f} ms against {BUDGETS['commandP95Ms']} ms")
    for k, v in m['commands'].items():
        if isinstance(v, dict) and 'results' in v and any(x != 'accepted' for x in v['results']):
            miss('ECON-CAP-COMMAND-refused-' + k, f"{k} was refused during measurement: {v['results']}", 'P8-26')
    reports = {k: v for k, v in m['commands'].items() if isinstance(v, dict) and 'first' in v}
    for k, v in reports.items():
        if v['first'] > BUDGETS['reportP95Ms']:
            miss('ECON-CAP-REPORT-' + k, f"{k} cold read {v['first']:.0f} ms against {BUDGETS['reportP95Ms']} ms")

    scale = m.get('scale')
    scale_summary = None
    if scale:
        scale_summary = dict(steps=[dict(instruments=s['instruments'], openMsPerInstrument=s['openMsPerInstrument']['p50'], saveBytes=s['saveBytes'],
                                         reopenMs=s['reopenMs'], packetBytes=s['packetBytes'], bankQuoteColdMs=s['bankQuote']['first'],
                                         balanceSheetColdMs=s['balanceSheet']['first'], plainMinuteP50=s['plainMinutes']['all']['p50'],
                                         plainMinuteMax=s['plainMinutes']['all']['max'], repayP50=s['repay']['ms']['p50']) for s in scale['steps']],
                             overflow=scale['overflow'],
                             bursts=[dict(from_=b['from'], through=b['through'], slowest=b['minutes']['slowest'][:3], classes=b['minutes']['classes']) for b in scale['bursts']],
                             loanDue=None if not scale.get('loanDue') else dict(loans=scale['loanDue']['loans'], all=scale['loanDue']['minutes']['all'],
                                                                                  slowest=scale['loanDue']['minutes']['slowest'][:3]))
        top = scale['steps'][-1]
        if top['plainMinutes']['all']['p50'] > BUDGETS['minuteMs']:
            miss('ECON-CAP-BANK-minute', f"plain minute p50 {top['plainMinutes']['all']['p50']:.0f} ms at {top['instruments']} instruments")
        for b in scale['bursts']:
            for s in b['minutes']['slowest'][:2]:
                if s['ms'] > BUDGETS['minuteMs']:
                    miss('ECON-CAP-BURST', f"{s['cls']} burst minute {s['at']}: {s['ms']:.0f} ms with {top['instruments']} instruments")
        if top['saveBytes'] > BUDGETS['saveBytes'] or top['packetBytes'] > BUDGETS['saveBytes']:
            miss('ECON-CAP-SIZE-bank', f"{top['instruments']} instruments: save {top['saveBytes']}, packet {top['packetBytes']} bytes")
        if scale.get('loanDue'):
            for s in scale['loanDue']['minutes']['slowest'][:2]:
                if s['ms'] > BUDGETS['minuteMs']:
                    miss('ECON-CAP-BURST-loans-' + s['cls'], f"{s['cls']} minute {s['at']} of the loan-only run: {s['ms']:.0f} ms with {scale['loanDue']['loans']} loans")

    if not all(t['exact'] for t in m['twinChecks']) or not m['twinChecks']:
        miss('ECON-CAP-CONTINUATION', 'a reopened twin did not match, or none ran', 'P8-26')

    result = dict(schemaVersion=1, scope=m['scope'], mode=mode, environment=environment(), limits=LIMITS, budgets=BUDGETS,
                  fixtureSha256=m['fixtureSha256'], filledSha256=m['filledSha256'], finalSha256=m['finalSha256'], contentSha256=m['contentSha256'],
                  horizon=m['horizon'], seconds=m['seconds'], load=dict(fill=m['fill'], census=m['final']['census']),
                  minutes=dict(baseline=base['all'], loaded=loaded['all'], overSlowestClock=loaded['overSlowestClock'], plainFactor=factor, classes=classes,
                               slowest=loaded['slowest']),
                  sizes=sizes, growth=growth, twinChecks=m['twinChecks'], subsidiaryTrades=m['subsidiaryTrades'],
                  commands=dict(latency=commands, reports=reports, snapshot=m['commands']['snapshot'], checkpoint=m['commands']['checkpoint']),
                  scale=scale_summary, final=dict(reopenMs=m['final']['reopenMs'], packetMs=m['final']['packetMs'], managedRetainedBytes=m['final']['managedRetainedBytes']),
                  browser=browser, misses=misses)
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('root', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--mode', default='medium')
    parser.add_argument('--browser', type=Path, help='directory of the Playwright evidence (<mode>.json, <mode>-economy-panels.json)')
    args = parser.parse_args()
    browser = {}
    if args.browser:
        for name in (args.mode, args.mode + '-economy-panels'):
            path = args.browser / (name + '.json')
            if path.exists():
                browser[name] = json.loads(path.read_text())
    result = summarize(args.root, args.mode, browser)
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    print(f"{len(result['misses'])} recorded misses")
    for m in result['misses']:
        print(f"  {m['id']} [{m['owner']}]: {m['finding']}")


if __name__ == '__main__':
    main()
