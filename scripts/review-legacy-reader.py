#!/usr/bin/env python3
"""P10-02 cross-check: the structural summary of each owner sample under parity_nrbf.

The production C# reader (src/FreeTrain.Online.Persistence/Legacy) must produce the same
summary for the same bytes; LegacySaveReaderTests compares it with the committed record
doc/parity/legacy-import-reader.json. The record also pins the review reader's limits, which
the C# defaults must equal, and the measured use of each budget.

The canonical graph text (one line per library, class layout, object and member; strings
length-prefixed in UTF-8 bytes; floats as little-endian IEEE-754 double hex) is hashed per
graph, so the two readers agree on every decoded value, not only on counts. Large primitive
arrays are compared by byte count and SHA-256, as parity_nrbf keeps them.

Samples are found by SHA-256 at their recorded tmp/ paths and skipped when absent.
SoapFormatter samples have no Python reader: the record names each with the binary sample of
the same world, which the C# test compares it with.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import sys

import parity_nrbf

ROOT = Path(__file__).resolve().parents[1]
RECORD = ROOT / 'doc/parity/legacy-import-reader.json'
_spec = importlib.util.spec_from_file_location('legacy_import_review', Path(__file__).with_name('review-legacy-import.py'))
_review = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_review)
KNOWN_SAMPLES = _review.KNOWN_SAMPLES
SOAP_SAMPLES = _review.SOAP_SAMPLES
LIMITS = ('file_bytes', 'objects', 'records', 'string_bytes', 'total_string_bytes', 'members',
          'array_elements', 'total_array_elements', 'depth')


def text(value):
    raw = value.encode('utf-8')
    return f'{len(raw)}:{value}'


def scalar(value):
    if value is None:
        return '~'
    if isinstance(value, dict):
        return '@' + str(value['ref'])
    if isinstance(value, bool):
        raise ValueError('unexpected bool')
    if isinstance(value, int):
        return 'i:' + str(value)
    if isinstance(value, float):
        return 'd:' + struct.pack('<d', value).hex()
    if isinstance(value, str):
        # Characters, decimals and the review reader's text for non-finite floats.
        return 's:' + text(value)
    raise ValueError(f'unexpected value {value!r}')


def info(extra):
    if extra is None:
        return '~'
    if isinstance(extra, int):
        return f'p:{extra}'
    if isinstance(extra, str):
        return 's:' + text(extra)
    return f'c:{text(extra["name"])}:{extra["libraryId"]}'


def canonical(stream):
    lines = [f'graph {stream["rootId"]} {stream["offset"]} {stream["endOffset"]} {stream["referencedObjectIds"]}']
    lines += [f'lib {i} {text(n)}' for i, n in sorted(stream['libraries'].items())]
    for i, m in sorted(stream['metadata'].items()):
        lines.append(f'layout {i} {text(m["name"])} {m["libraryId"] if m["libraryId"] is not None else "~"}')
        lines += [f' {text(n)} {t} {info(e)}' for n, t, e in zip(m['names'], m['types'], m['extras'])]
    for i, n in sorted(stream['nodes'].items()):
        if n['kind'] == 'string':
            lines.append(f'string {i} {n["offset"]} {text(n["value"])}')
        elif n['kind'] == 'class':
            lines.append(f'class {i} {n["offset"]} {text(n["type"])} {n["libraryId"] if n["libraryId"] is not None else "~"}')
            lines += [f' {text(m["name"])} {scalar(m["value"])}' for m in n['members']]
        else:
            lines.append(f'array {i} {",".join(map(str, n["lengths"]))} {",".join(map(str, n["lowerBounds"]))} '
                         f'{n["elementType"]} {info(n["additional"])}')
            if 'primitiveData' in n:
                lines.append(f' raw {n["primitiveData"]["bytes"]} {n["primitiveData"]["sha256"]}')
            lines += [f' {k} {scalar(v)}' for k, v in n['values'].items()]
    return '\n'.join(lines).encode('utf-8')


def graph_summary(stream):
    nodes = stream['nodes']
    counts = {}
    for n in nodes.values():
        key = n.get('type', n['kind'])
        counts[key] = counts.get(key, 0) + 1
    return dict(offset=stream['offset'], endOffset=stream['endOffset'], rootId=stream['rootId'], objects=len(nodes),
                referencedObjectIds=stream['referencedObjectIds'], classLayouts=len(stream['metadata']),
                libraries={str(k): v for k, v in sorted(stream['libraries'].items())},
                typeCounts=dict(sorted(counts.items())), graphSha256=hashlib.sha256(canonical(stream)).hexdigest())


def measure(raw):
    reader = parity_nrbf.Reader(raw)
    streams = reader.streams()
    return dict(encoding='binary', trailingBytes=0,
                recordCounts={str(k): v for k, v in sorted(reader.record_counts.items())},
                records=sum(reader.record_counts.values()), objects=reader.object_count,
                stringBytes=reader.string_bytes, arrayElements=reader.array_elements,
                graphs=[graph_summary(s) for s in streams])


def limits():
    return {name: getattr(parity_nrbf.Limits(), name) for name in LIMITS}


def budgets(samples):
    pairs = dict(records='records', objects='objects', stringBytes='total_string_bytes', arrayElements='total_array_elements')
    lim = limits()
    return {key: dict(limit=lim[name], **{s['label']: s[key] for s in samples},
                      maximumUse=round(max(s[key] for s in samples) / lim[name], 3)) for key, name in pairs.items()}


def validate(document):
    if document.get('slice') != 'P10-02' or document.get('limits') != limits():
        raise ValueError('Reader record predates the review reader limits (re-run without --check)')
    if {s['sampleSha256'] for s in document['samples']} - set(KNOWN_SAMPLES):
        raise ValueError('Unreviewed sample in the reader record')
    for s in document['samples']:
        if len(s['graphs']) != 2 or s['objects'] != sum(g['objects'] for g in s['graphs']):
            raise ValueError('Graph arithmetic: ' + s['label'])
        if s['records'] != sum(s['recordCounts'].values()):
            raise ValueError('Record arithmetic: ' + s['label'])
        for key, name in dict(records='records', objects='objects').items():
            if s[key] > document['limits'][name]:
                raise ValueError(f'{s["label"]} exceeds {name}')
    if document['samples'] and document.get('budgets') != budgets(document['samples']):
        raise ValueError('Budget table drift')
    soap = document.get('soapSamples', [])
    if [s['sampleSha256'] for s in soap] != list(SOAP_SAMPLES):
        raise ValueError('SOAP sample set drift (re-run without --check)')
    for s in soap:
        if {k: v for k, v in s.items() if k not in ('sampleSha256', 'sampleBytes')} != SOAP_SAMPLES[s['sampleSha256']] or \
                s['pairedBinarySha256'] not in {b['sampleSha256'] for b in document['samples']}:
            raise ValueError('SOAP sample record drift: ' + s['label'])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    args = parser.parse_args()
    document = json.loads(RECORD.read_text(encoding='utf-8')) if RECORD.exists() else dict(samples=[])
    committed = {s['sampleSha256']: s for s in document.get('samples', [])}
    measured = 0
    for sha, (label, local) in KNOWN_SAMPLES.items():
        path = ROOT / local
        if not path.is_file():
            print(f'skipped: sample absent: {path}')
            continue
        raw = path.read_bytes()
        if hashlib.sha256(raw).hexdigest() != sha:
            raise ValueError(f'Sample at {local} is not the reviewed {label} sample')
        result = dict(label=label, localPath=local, sampleSha256=sha, sampleBytes=len(raw), **measure(raw))
        if args.check and committed.get(sha) != result:
            raise ValueError('Reader record drift: ' + label)
        committed[sha] = result
        measured += 1
    soap = {s['sampleSha256']: s for s in document.get('soapSamples', [])}
    for sha, entry in SOAP_SAMPLES.items():
        path = ROOT / entry['localPath']
        if not path.is_file():
            print(f'skipped: sample absent: {path}')
            continue
        raw = path.read_bytes()
        if hashlib.sha256(raw).hexdigest() != sha:
            raise ValueError(f'Sample at {entry["localPath"]} is not the reviewed {entry["label"]} sample')
        result = dict(sampleSha256=sha, sampleBytes=len(raw), **entry)
        if args.check and soap.get(sha) != result:
            raise ValueError('Reader record drift: ' + entry['label'])
        soap[sha] = result
        measured += 1
    if not args.check:
        samples = [committed[h] for h in KNOWN_SAMPLES if h in committed]
        document = dict(schemaVersion=1, slice='P10-02',
                        status='structural summaries from scripts/parity_nrbf.py; the C# production reader must match',
                        canonicalForm='scripts/review-legacy-reader.py canonical()', limits=limits(),
                        budgets=budgets(samples), samples=samples,
                        soapSamples=[soap.get(h) or dict(sampleSha256=h, sampleBytes=None, **e) for h, e in SOAP_SAMPLES.items()])
        RECORD.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    validate(document)
    print(json.dumps(dict(samples=len(document['samples']), measured=measured)))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, parity_nrbf.RecordError) as error:
        sys.exit(f'error: {error}')
