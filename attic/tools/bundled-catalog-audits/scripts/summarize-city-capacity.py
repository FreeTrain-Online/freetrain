#!/usr/bin/env python3
"""Validate and summarize P7-32 city capacity evidence; report misses without waivers."""
import argparse
import hashlib
import json
import math
import platform
import re
import subprocess
from pathlib import Path

MODES = ('small', 'medium', 'large', 'extent')
PROPOSED = {  # EXAV-CITY-S/M/L, doc/parity/exav-scenarios.json
    'small': dict(dimensions=[64, 64, 16], trains=8, cars=32, stations=8, structures=200),
    'medium': dict(dimensions=[128, 128, 32], trains=32, cars=256, stations=32, structures=2000),
    'large': dict(dimensions=[256, 256, 64], trains=128, cars=1024, stations=128, structures=10000),
    'extent': dict(dimensions=[1500, 1090, 45], trains=128, cars=1024, stations=128, structures=10000),
}
LIMITS = dict(railwayVoxels=8192, pendingCallbacks=65536, fleetTrains=128, fleetCars=1024,
              mixedBytes=16 * 1024 * 1024, stateBytes=256 * 1024 * 1024)
NOMINAL_MS_PER_MINUTE_AT_SLOWEST = 400


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def stats(values):
    a = sorted(values)
    return dict(count=len(a), p50=a[math.ceil(.5*len(a))-1], p95=a[math.ceil(.95*len(a))-1], max=a[-1]) if a else dict(count=0)


def command(*args):
    return subprocess.check_output(args, text=True).strip()


def environment():
    result = dict(os=platform.platform(), architecture=platform.machine(),
                  dotnet=command('dotnet', '--version'), deno=command('deno', '--version').splitlines()[0])
    if platform.system() == 'Darwin':
        result['hardware'] = {key: command('sysctl', '-n', key) for key in ('hw.model', 'machdep.cpu.brand_string', 'hw.memsize', 'hw.logicalcpu')}
        result['macOS'] = command('sw_vers', '-productVersion')
    return result


def section_bytes(world):
    mixed = world['mixed']
    sizes = {key: len(json.dumps(value, separators=(',', ':')).encode()) for key, value in mixed.items()}
    city = mixed.get('city') or {}
    sizes['city.sections'] = {key: len(json.dumps(value, separators=(',', ':')).encode()) for key, value in city.items()}
    return sizes


def summarize(root, browser_modes):
    result = dict(schemaVersion=1, date='2026-12-01',
                  scope='P7-32 legal mixed-city capacity and resource measurements; P8 economy and P11 performance/soak/device acceptance remain open',
                  environment=environment(), limits=LIMITS,
                  budgets=dict(frameP95Ms=1000/30, localFeedbackP95Ms=100, rtt100FeedbackP95Ms=250, minimumClockProgressFraction=.9,
                               slowestNominalMsPerMinute=NOMINAL_MS_PER_MINUTE_AT_SLOWEST),
                  reconciliation={}, fixtures={}, browser={}, misses=[])

    def miss(identifier, mode, reason, actual, target, owner='P11 integrated city/resource performance'):
        result['misses'].append(dict(id=identifier, scene=mode, owner=owner, reason=reason, actual=actual, target=target))

    for mode in MODES:
        folder = root / mode
        path = folder / 'measurement.json'
        if not path.exists():
            log = root / f'{mode}.log'
            entry = dict(id='CITY-CAP-BUDGET', scene=mode, owner='P11 integrated city/resource performance',
                         reason='No accepted fixture: the production construction lifecycle did not reach the accepted minute in the bounded run',
                         actual=None, target=PROPOSED[mode]['structures'])
            if mode in ('large', 'extent'):
                # Owner decision 1 Dec 2026: recorded infeasible, budget not revised.
                entry['reason'] = ('Inadmissible under protocol 13: CityWire.ValidateLimits caps city owners (properties, structures, '
                                   'ground, fence hosts) and total construction cells at 8,192; a 10,000-structure city fails save admission')
                entry['limit'] = LIMITS['railwayVoxels']
            elif not log.exists():
                entry['reason'] = ('Not attempted: medium construction already ran below the slowest nominal clock and per-callback '
                                   'and placement costs grow with world entity count; projected build time is hours on this host')
            else:
                lines = [l for l in log.read_text().splitlines() if re.match(r'\s+\d+: sites', l)]
                points = [(int(re.search(r'(\d+):', l)[1]), int(re.search(r'sites (\d+)', l)[1]), float(re.search(r'([\d.]+)s$', l.strip())[1])) for l in lines]
                hours = [b[2]-a[2] for a, b in zip(points, points[1:])]
                placed = [int(m) for m in re.findall(r'total (\d+)\)', log.read_text())]
                entry.update(log=str(log), logSha256=digest(log), placedStructures=max(placed, default=0),
                             stoppedAtMinute=points[-1][0] if points else None, openSitesAtStop=points[-1][1] if points else None,
                             maximumOpenSites=max((x[1] for x in points), default=0),
                             wallSecondsPerSimulatedHour=stats(hours),
                             hoursSlowerThanSlowestNominal=sum(h > 60*NOMINAL_MS_PER_MINUTE_AT_SLOWEST/1000 for h in hours))
            result['misses'].append(entry)
            continue
        f = json.loads(path.read_text())
        assert digest(folder/'world.json') == f['saveSha256']
        assert digest(folder/'railway/world.json') == f['railwaySha256']
        assert digest(folder/'world.json.expected') == f['expectedSha256']
        assert digest(Path('src/FreeTrain.Online.Content/bundled-v2.json')) == f['contentSha256']
        a, b = f['accepted'], f['build']
        assert a['sites'] == 0 and a['structures'] == b['structures']
        assert len(f['ticks']) == 24*60
        world = json.loads((folder/'world.json').read_text())
        proposed = PROPOSED[mode]
        actual = dict(dimensions=[f['dimensions'][k] for k in ('h', 'v', 'z')], trains=f['trains'], cars=f['cars'],
                      stations=f['stations'], structures=a['structures'])
        result['reconciliation'][mode] = dict(
            proposed=proposed, instantiated=actual,
            structureKinds=a['kinds'], placeableDefinitions=b['placeableDefinitions'], instantiatedDefinitions=b['instantiatedDefinitions'],
            roadCells=a['roadCells'], crossings=a['crossings'], parcels=b['parcels'], farms=b['farms'], forests=b['forests'],
            ground=a['ground'], properties=a['properties'], fences=a['fences'], producers=a['producers'], listeners=a['listeners'],
            railwayVoxels=a['railwayVoxels'], entities=a['entities'], pendingCallbacks=a['pending'],
            rejected=b['rejected'],
            headroom=dict(railwayVoxels=LIMITS['railwayVoxels']-a['railwayVoxels'], pendingCallbacks=LIMITS['pendingCallbacks']-a['pending'],
                          trains=LIMITS['fleetTrains']-f['trains'], cars=LIMITS['fleetCars']-f['cars']),
            sectionBytes=section_bytes(world))
        for key in ('trains', 'cars', 'stations', 'structures'):
            if actual[key] < proposed[key]:
                result['misses'].append(dict(id='CITY-CAP-BUDGET', scene=mode, owner='P7-32 recorded budget revision / P11',
                                             reason=f'Instantiated {key} below the EXAV-CITY proposal', actual=actual[key], target=proposed[key]))
        ticks = f.pop('ticks')
        f['tickMs'] = stats([t['ms'] for t in ticks])
        f['ordinaryTickMs'] = stats([t['ms'] for t in ticks if not t['hour']])
        f['hourBurstMs'] = stats([t['ms'] for t in ticks if t['hour'] and not t['midnight']])
        f['midnightBurstMs'] = stats([t['ms'] for t in ticks if t['midnight']])
        f['developmentBurstMs'] = stats([t['ms'] for t in ticks if t['development']])
        f['heatDiffusionMs'] = stats([t['ms'] for t in ticks if t['heat']])
        f['constructionTickMs'] = stats([t['ms'] for t in ticks if t['construction']])
        f['maximumDueCallbacks'] = max(t['due'] for t in ticks)
        f['twentyFourHourCpuSeconds'] = sum(t['ms'] for t in ticks)/1000
        f['domainRealTimeFactorAtSlowest'] = sum(t['ms'] for t in ticks)/(len(ticks)*NOMINAL_MS_PER_MINUTE_AT_SLOWEST)
        build_ticks = b.pop('buildTicks')
        construction = [t for t in build_ticks if t['construction']]
        callbacks = sum(t['construction'] for t in build_ticks)
        b['construction'] = dict(
            minutes=len(build_ticks), callbacks=callbacks, completed=sum(t['completed'] for t in build_ticks),
            cpuSeconds=sum(t['ms'] for t in build_ticks)/1000,
            msPerCallback=(sum(t['ms'] for t in construction)/callbacks) if callbacks else None,
            maximumOpenSites=max((t['sites'] for t in build_ticks), default=0),
            tickMs=stats([t['ms'] for t in build_ticks]), constructionTickMs=stats([t['ms'] for t in construction]),
            )
        hours = {}
        for t in build_ticks:
            hours.setdefault(int(t['minute'])//60, 0)
            hours[int(t['minute'])//60] += t['ms']
        b['construction']['worstSimulatedHourCpuSeconds'] = max(hours.values())/1000 if hours else 0
        b['placementMs'] = stats(b['placementMs'])
        b['stationMs'] = stats(b['stationMs'])
        b['roadPreviewMs'] = stats(b['roadPreviewMs'])
        for key in ('candidateMs', 'removalPreviewMs', 'editMs'):
            f[key] = stats(f[key])
        f.update(rawReport=str(path), rawReportSha256=digest(path))
        result['fixtures'][mode] = f
        if b['construction']['worstSimulatedHourCpuSeconds']*1000/60 > NOMINAL_MS_PER_MINUTE_AT_SLOWEST:
            miss('CITY-CAP-001', mode, 'Construction-wave simulated hour exceeds the slowest nominal clock (domain CPU only)',
                 b['construction']['worstSimulatedHourCpuSeconds'], 60*NOMINAL_MS_PER_MINUTE_AT_SLOWEST/1000)
        if f['midnightBurstMs'].get('max', 0) > 1000:
            miss('CITY-CAP-002', mode, 'Midnight burst over one second (domain CPU only)', f['midnightBurstMs']['max'], 1000)

    for mode in browser_modes:
        path = root/'browser'/f'{mode}.json'
        if not path.exists():
            continue
        f = result['fixtures'][mode]
        b = json.loads(path.read_text())
        assert b['fixtureSha256'] == f['saveSha256'] and not b['errors']
        assert len(b['windows']) == 2 and len(b['coldMs']) == 3
        world = json.loads((root/mode/'world.json').read_text())
        initial_tick = int(world['clock']['absoluteMinute'])
        for w in b['windows']:
            assert w['elapsedMs'] >= 60000 and w['frameMs']['count'] > 0
            entries = w.pop('stationStats')
            w['stationCount'] = len(entries)
            w['stationCounterTotals'] = {group: {key: sum(e[group][key] for e in entries) for key in entries[0][group]}
                                         for group in ('passengers', 'exports', 'imports', 'trains')}
            wire = w.pop('trace')['wire']
            ticks = [(e['at'], int(e['tick'])) for e in wire if e['type'] == 'delta' and e.get('tick') is not None]
            changed = [t for i, t in enumerate(ticks) if not i or t[1] != ticks[i-1][1]]
            w['tickDeliveryIntervalMs'] = stats([y[0]-x[0] for x, y in zip(changed, changed[1:])])
            incoming = [e for e in wire if e['type'] != 'sent']
            w['receivedWebSocketBytes'] = sum(e['bytes'] for e in incoming)
            w['receivedBytesPerSecond'] = w['receivedWebSocketBytes']/(w['elapsedMs']/1000)
            w['largestMessageBytes'] = max((e['bytes'] for e in incoming), default=0)
            w['advancedMinutes'] = int(w['finalTick'])-initial_tick
            w['nominalMinutesAtSlowestRate'] = w['elapsedMs']/NOMINAL_MS_PER_MINUTE_AT_SLOWEST if w['running'] else 0
            if w['running']:
                assert min(w['moves']) > 0 and w['advancedMinutes'] > 3
                if w['advancedMinutes'] < .9*w['nominalMinutesAtSlowestRate']:
                    miss('CITY-CAP-003', mode, 'Browser-observed progress below 90% of slowest nominal rate', w['advancedMinutes'], w['nominalMinutesAtSlowestRate'])
            else:
                assert not any(w['moves']) and w['advancedMinutes'] == 0
            if w['frameMs']['p95'] > 1000/30:
                miss('CITY-CAP-004', mode, f'Frame interval p95 (running={w["running"]})', w['frameMs']['p95'], 1000/30)
        b['feedbackCoverage'] = {}
        for network, limit in (('local', 100), ('rtt100', 250)):
            succeeded = b['feedback'][network]['count']
            failed = sum(e['network'] == network for e in b.get('feedbackFailures', []))
            b['feedbackCoverage'][network] = dict(requested=30, succeeded=succeeded, failed=failed, unmeasured=30-succeeded-failed)
            assert 0 <= succeeded+failed <= 30
            if b['feedback'][network].get('p95', 0) >= limit:
                miss('CITY-CAP-005', mode, f'{network} feedback p95 includes driver overhead', b['feedback'][network]['p95'], limit)
        for failure in b.get('feedbackFailures', []):
            miss('CITY-CAP-006', mode, 'Feedback unresolved/timed out; phase aborted and accepted paused scene restored', failure['elapsedMs'], 15000)
            failure.pop('wire', None)
        memory = b.pop('memorySamples')
        b['sampledServerPeakRss'] = max(m['serverRss'] for m in memory)
        b['heapAfterGC'] = memory[-1]['metrics'].get('JSHeapUsedSize')
        b['coldMs'] = stats(b['coldMs'])
        b['stationPreviewMs'] = stats(b['stationPreviewMs'])
        b['feedback'].pop('raw')
        b.pop('images')
        b.update(rawReport=str(path), rawReportSha256=digest(path), screenshotSha256=digest(root/'browser'/f'{mode}.png'))
        result['browser'][mode] = b

    files = [Path('tools/TerrainTransportProbe/CityCapacity.cs'), Path('tools/TerrainTransportProbe/RailwayCapacity.cs'),
             Path('web/tests/browser/capacity-harness.ts'), Path('web/tests/browser/city-capacity.spec.ts'),
             Path('web/playwright.city-capacity.config.ts'), Path('tests/FreeTrain.Online.Tests/CityCapacityTests.cs'),
             Path('scripts/summarize-city-capacity.py'), Path('web/public/content/bundled-v2/catalog.json')]
    files += sorted(Path('src/FreeTrain.Online.Server/bin/Release/net10.0').glob('FreeTrain*.dll'))
    files += [Path('web/dist/index.html')] + sorted(Path('web/dist/assets').glob('*'))
    result['validation'] = {}
    for key, name, pattern in (('dotnetCapacity', 'p7-32-capacity-test.log', r'Failed:\s+0, Passed:\s+(\d+), Skipped:\s+0'),
                               ('dotnetCityRegression', 'p7-32-regression.log', r'Failed:\s+0, Passed:\s+(\d+), Skipped:\s+0')):
        path = Path('tmp')/name
        if path.exists():
            matched = re.search(pattern, path.read_text())
            assert matched, f'No clean passing count in {path}'
            result['validation'][key] = dict(passed=int(matched[1]), log=str(path), sha256=digest(path))
    result['validation']['chromiumReports'] = len(result['browser'])
    result['buildAndHarnessHashes'] = {str(p): digest(p) for p in files if p.is_file()}
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=Path('tmp/p7-32-capacity'))
    parser.add_argument('--output', type=Path, default=Path('doc/parity/city-capacity-results.json'))
    parser.add_argument('--browser', default='small,medium,large,extent')
    args = parser.parse_args()
    args.output.write_text(json.dumps(summarize(args.root, args.browser.split(',')), indent=2)+'\n')
