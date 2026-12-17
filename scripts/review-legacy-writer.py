#!/usr/bin/env python3
"""P10-02a tier 1: the test-only NRBF writer reproduces every real binary ExAV sample.

For each known binary sample (scripts/review-legacy-import.py KNOWN_SAMPLES) this decodes the
file with scripts/parity_nrbf_writer.py, re-encodes the record tree, and requires the original
bytes exactly. It also checks that the tree holds the same objects as the review reader
(scripts/parity_nrbf.py), so the round trip goes through decoded values, not copied bytes.

It then compares the class layouts of the 0.4 sample with those of the stable 2.1.1.12
samples. Tier 2 (synthetic stable fixtures) copies layouts from the stable samples where a
family appears there, and otherwise from the 0.4 sample adjusted by these measured
differences. Every differing type carries a reviewed explanation below; a new difference
fails the check until it is reviewed.

Results go to doc/parity/legacy-import-writer.json. Samples are found by SHA-256 at their
recorded paths and skipped when absent; the committed 2.1.1.12 samples always run.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

import parity_nrbf
import parity_nrbf_writer as writer

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/legacy-import-writer.json'
_spec = importlib.util.spec_from_file_location('legacy_import_review', Path(__file__).with_name('review-legacy-import.py'))
_review = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_review)
KNOWN_SAMPLES = _review.KNOWN_SAMPLES

BASELINE_04 = 'exav-0.4'
STABLE = ('exav-2.1.1.12', 'exav-2.1.1.12-buildings', 'exav-2.1.1.12-stadium')

# Reviewed explanations of every type whose layout differs between the 0.4 sample and the
# stable samples. 'field' rows change the stable layout itself; 'runtime-type' rows only show
# that NRBF records a member's type from the first instance written (its runtime type, or
# the declared type when that value is null), so the layout a fixture writes depends on its
# own first instance.
LAYOUT_DIFFERENCES = {
    'System.DelegateSerializationHolder': ('runtime-type',
        'target0 names the class of the first delegate target written (SubsidiaryCompany in 0.4; FatPlatform, or StadiumStructure in the stadium sample, in stable)'),
    'freetrain.finance.stock.Economy': ('field',
        'stable adds repeatHandlerMajorUpdateEvent and repeatHandlerMinorUpdateEvent (0.4 and 0.6 lack the repeat handles)'),
    'freetrain.world.World+StationCollection': ('field', 'stable drops the OnStationConstruction event field'),
    'freetrain.world.accounting.TransactionHistory': ('field',
        'stable adds yesterday, lastmonth, lastyear, dayAgo and monthAgo (the [OnDeserialized] repair defaults them)'),
    'freetrain.world.accounting.TransactionHistory+Recorder': ('field',
        'stable adds _yesterdayTotal, _lastmonthTotal, _lastyearTotal, _dayAgoTotal and _monthAgoTotal'),
    'freetrain.world.rail.FatPlatform': ('field', 'stable adds the inherited Platform+repeatHandler'),
    'freetrain.world.rail.Station': ('field',
        'stable adds repeatHandler1, repeatHandler24, repeatHandler1just, repeatHandler24just and speciallisteners; drops OnStationChanged'),
    'freetrain.world.rail.Train': ('field', 'stable adds boughtThisTrain'),
    'freetrain.world.rail.TrainGroup': ('runtime-type',
        'controller is a DelegationTrainControllerImpl reference in 0.4 and null in stable, so stable records the declared TrainController'),
    'freetrain.world.rail.TransportLog': ('field', 'lastweek is renamed lastweekperday'),
    'freetrain.world.structs.ConstructionSite': ('runtime-type',
        'completionHandler is null in 0.4 (declared EventHandler) and a delegate in stable (DelegateSerializationHolder)'),
    'freetrain.world.structs.PThreeDimStructure+VoxelImpl': ('runtime-type',
        'owner names the first structure written (Station in 0.4, Commercial in stable)'),
    'freetrain.world.structs.StationListenerImpl': ('field', 'stable adds XYSize and ZSize'),
    'freetrain.world.terrain.MountainVoxel': ('field',
        'treePrice widens from Int32 to Int64 (pinned stable source: private long treePrice)'),
    'freetrain.world.development.SearchPlan': ('field',
        'finalPrice widens from Int32 to Int64 (pinned stable source: private long finalPrice; measured in the stadium sample)'),
}


def require(value, message):
    if not value:
        raise ValueError(message)


def walk(record, visit):
    """Visit every record of a stream depth first, in written order."""
    stack = [record]
    while stack:
        item = stack.pop()
        visit(item)
        if isinstance(item, writer.ClassRecord):
            stack.extend(reversed([v for v in item.values if isinstance(v, RECORDS)]))
        elif isinstance(item, writer.ArrayRecord) and item.element_type != writer.PRIMITIVE:
            stack.extend(reversed(item.values))


RECORDS = (writer.ClassRecord, writer.ArrayRecord, writer.StringRecord, writer.Ref, writer.Null,
           writer.NullRun, writer.Boxed)


def objects(stream):
    """Object ID → (kind, type) of a decoded stream, in parity_nrbf's terms."""
    found, metadata, libraries = {}, {}, {}

    def visit(item):
        for library in item.libraries:
            libraries[library.library_id] = library.name
        if isinstance(item, writer.ClassRecord):
            layout = item.layout or metadata[item.metadata_id]
            if item.layout:
                metadata[item.object_id] = item.layout
            found[item.object_id] = ('class', layout.name)
        elif isinstance(item, writer.ArrayRecord):
            found[item.object_id] = ('array', None)
        elif isinstance(item, writer.StringRecord):
            found[item.object_id] = ('string', None)
    for record in stream.records:
        walk(record, visit)
    return found, metadata, libraries


def layouts(document):
    """Type → layout of the World graph, with library classes named instead of numbered."""
    _, metadata, libraries = objects(document.streams[1])
    result = {}
    for layout in metadata.values():
        extras = [e if not isinstance(e, dict) else e['name'] for e in layout.extras]
        library = libraries[layout.library_id].split(',')[0] if layout.library_id is not None else None
        result[layout.name] = dict(members=list(layout.members), types=list(layout.types), extras=extras, library=library)
    return result


def round_trip(raw):
    document = writer.decode(raw)
    encoded = writer.encode(document)
    require(encoded == raw, 'Round trip differs')
    reader = parity_nrbf.Reader(raw)
    streams = reader.streams()
    counts = {}
    for stream, review in zip(document.streams, streams):
        found, metadata, _ = objects(stream)
        require({i: (n['kind'], n.get('type')) for i, n in review['nodes'].items()} == found and
                set(metadata) == set(review['metadata']), 'Decoded tree differs from the review reader')

    def count(item):
        name = type(item).__name__
        if isinstance(item, writer.NullRun):
            name += 'Wide' if item.wide else '256'
        if isinstance(item, writer.ArrayRecord):
            name += str(item.record)
        if isinstance(item, writer.ClassRecord):
            name += '1' if item.layout is None else '4' if item.layout.library_id is None else '5'
        counts[name] = counts.get(name, 0) + 1
        counts['Library'] = counts.get('Library', 0) + len(item.libraries)
    for stream in document.streams:
        for record in stream.records:
            walk(record, count)
    return document, dict(reencodedSha256=hashlib.sha256(encoded).hexdigest(), trailingBytes=len(document.trailing),
                          recordKinds=dict(sorted(counts.items())))


def compare(baseline, stable):
    shared = sorted(set(baseline) & set(stable))
    differing = []
    for name in shared:
        a, b = baseline[name], stable[name]
        if a == b:
            continue
        reviewed = LAYOUT_DIFFERENCES.get(name)
        require(reviewed is not None, f'Unreviewed 0.4 → stable layout difference: {name}')
        entry = dict(type=name, kind=reviewed[0], explanation=reviewed[1])
        if a['members'] != b['members']:
            require(reviewed[0] == 'field', f'Field difference reviewed as runtime-type: {name}')
            entry.update(added=[m for m in b['members'] if m not in a['members']],
                         removed=[m for m in a['members'] if m not in b['members']],
                         renamedOrReordered=[m for m in a['members'] if m in b['members']] !=
                         [m for m in b['members'] if m in a['members']])
        else:
            entry['members'] = [dict(name=n, baseline=[t, e], stable=[u, f]) for n, t, e, u, f
                                in zip(a['members'], a['types'], a['extras'], b['types'], b['extras']) if (t, e) != (u, f)]
            # A declared type change is a field difference even when the names match.
            require(reviewed[0] == 'field' or all(m['baseline'][0] == m['stable'][0] for m in entry['members']),
                    f'Member kind change reviewed as runtime-type: {name}')
        differing.append(entry)
    require({d['type'] for d in differing} == set(LAYOUT_DIFFERENCES), 'Reviewed layout difference no longer observed')
    return dict(baseline=BASELINE_04, stable=list(STABLE), sharedTypes=len(shared),
                identical=len(shared) - len(differing), differing=differing,
                baselineOnly=sorted(set(baseline) - set(stable)), stableOnly=sorted(set(stable) - set(baseline)))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    args = parser.parse_args()
    document = json.loads(RECORD.read_text(encoding='utf-8')) if RECORD.exists() else dict(samples=[])
    committed = {s['sampleSha256']: s for s in document.get('samples', [])}
    found = {}
    for sha, (label, local) in KNOWN_SAMPLES.items():
        path = ROOT / local
        if not path.is_file():
            print(f'skipped: sample absent: {path}')
            continue
        raw = path.read_bytes()
        require(hashlib.sha256(raw).hexdigest() == sha, f'Sample at {local} is not the reviewed {label} sample')
        decoded, result = round_trip(raw)
        result = dict(label=label, localPath=local, sampleSha256=sha, sampleBytes=len(raw), roundTrip='byte-exact', **result)
        require(result['reencodedSha256'] == sha, 'Round trip hash: ' + label)
        if args.check:
            require(committed.get(sha) == result, 'Writer record drift: ' + label)
        committed[sha] = result
        found[label] = layouts(decoded)
    comparison = document.get('layoutComparison')
    if BASELINE_04 in found and all(s in found for s in STABLE):
        stable = {}
        for label in STABLE:
            stable.update(found[label])
        measured = compare(found[BASELINE_04], stable)
        if args.check:
            require(comparison == measured, 'Layout comparison drift')
        comparison = measured
    else:
        print('skipped: layout comparison needs the 0.4 sample and both stable samples')
        require(comparison is not None and {d['type'] for d in comparison['differing']} == set(LAYOUT_DIFFERENCES),
                'Layout comparison missing or unreviewed')
        for d in comparison['differing']:
            require((d['kind'], d['explanation']) == LAYOUT_DIFFERENCES[d['type']], 'Layout review drift: ' + d['type'])
    if not args.check:
        document = dict(schemaVersion=1, slice='P10-02a', writer='scripts/parity_nrbf_writer.py',
                        status='test-only lossless NRBF codec; every real binary sample re-encodes byte for byte',
                        samples=[committed[h] for h in KNOWN_SAMPLES if h in committed], layoutComparison=comparison)
        RECORD.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    require({s['sampleSha256'] for s in document['samples']} <= set(KNOWN_SAMPLES), 'Unreviewed sample in the writer record')
    require(all(s['roundTrip'] == 'byte-exact' and s['reencodedSha256'] == s['sampleSha256'] for s in document['samples']),
            'Writer record holds a sample that does not round-trip')
    print(json.dumps(dict(samples=len(document['samples']), roundTripped=len(found))))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, writer.CodecError, parity_nrbf.RecordError) as error:
        sys.exit(f'error: {error}')
