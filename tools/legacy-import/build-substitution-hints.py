#!/usr/bin/env python3
"""Builds the substitution hints of the legacy importer.

A save names a plugin object only by its ID. To replace a missing one with something similar, the
importer (LegacySubstitution.cs) needs to know what the ID stood for. This table says so for the
trains, buildings and other placed objects of every known plugin set. It is metadata only, like the
identity index next to it: categories, population kind, price, size, speed and names. No art.

An ID takes its row from the first source that declares it:

  1. the bundled plugins of this repository;
  2. --additional-root: a clone of https://github.com/FreeTrain-Online/AdditionalPluginSet;
  3. --releases-root: the OSDN packages, newest first (see review-legacy-history.py);
  4. --freetrain-se-root: a clone of https://github.com/rdmark/FreeTrainSE, newest revision first.

All sources are read only. Output: src/FreeTrain.Online.Persistence/Legacy/legacy-substitution-hints.json
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import importlib.util
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / 'src/FreeTrain.Online.Persistence/Legacy/legacy-substitution-hints.json'

spec = importlib.util.spec_from_file_location('history', HERE / 'review-legacy-history.py')
history = importlib.util.module_from_spec(spec)
spec.loader.exec_module(history)

OBJECTS = {'commercial', 'varHeightBuilding', 'GenericStructure', 'HalfVoxelStructure', 'station', 'land', 'road',
           'railStationary', 'electricPole', 'roadAccessory', 'DummyCar', 'railSignal'}
SPEEDS = ('slow', 'medium', 'fast', 'superb')
JAPANESE = re.compile('[\u3040-\u30ff\u3400-\u9fff\uff66-\uff9f]')


def text(node, tag):
    return re.sub(r'\s+', ' ', node.findtext(tag) or '').strip()


def number(node, tag, default=0):
    try:
        return int(text(node, tag))
    except ValueError:
        return default


def localized(root):
    """{contribution ID: {field: Japanese text}} of a manifest with a localizations block."""
    result = {}
    for locale in root.iterfind('localizations/locale'):
        if locale.get('lang') == 'ja':
            for item in locale.iterfind('text'):
                if item.get('contribution'):
                    result.setdefault(item.get('contribution'), {})[item.get('field')] = (item.text or '').strip()
    return result


def names(node, fields, japanese, translated):
    """The Japanese and the English display name: the distinct texts of the fields, in order."""
    def join(values):
        return ' '.join(dict.fromkeys(v for v in values if v))
    source = [text(node, f) for f in fields]
    if translated:
        return join(japanese.get(f) or s for f, s in zip(fields, source)), join(source)
    name = join(source)
    return (name, '') if JAPANESE.search(name) else ('', name)


def population(node):
    cls = node.find('population/class')
    return '' if cls is None else cls.get('name', '').split(',')[0].split('.')[-1].removesuffix('Population')


def rows(root):
    """(table, ID, row) of every contribution the importer can substitute."""
    japanese = localized(root)
    translated = root.find('localizations') is not None
    for node in root.findall('contribution'):
        identifier, kind = node.get('id'), node.get('type')
        if not identifier:
            continue
        own = japanese.get(identifier, {})
        if kind == 'train':
            speed = text(node, 'speed').lower()
            yield 'trains', identifier, [SPEEDS.index(speed) if speed in SPEEDS else -1, number(node, 'price'), number(node, 'fare'),
                                         *names(node, ('company', 'type', 'name'), own, translated)]
        elif kind in OBJECTS:
            size = re.match(r'\s*(\d+)\s*,\s*(\d+)', text(node, 'size')) if kind != 'land' else None
            low = number(node, 'height') or number(node, 'minHeight', 1) or 1
            categories = ','.join(dict.fromkeys(c.get('byid') for c in node.findall('category') if c.get('byid')))
            yield 'objects', identifier, [categories, population(node), number(node, 'price'),
                                          int(size[1]) if size else 1, int(size[2]) if size else 1,
                                          low, max(low, number(node, 'maxHeight')),
                                          *names(node, ('group', 'subgroup', 'name', 'design'), own, translated)]


def directory_manifests(root):
    for path in sorted(Path(root).glob('*/plugin.xml')):
        yield path.parent.name, path.read_bytes(), lambda relative, base=path.parent: (base / relative).read_bytes()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--additional-root', required=True)
    parser.add_argument('--releases-root', required=True)
    parser.add_argument('--freetrain-se-root', required=True)
    args = parser.parse_args()

    # Independent archives: one is read by git, the other here.
    pool = ThreadPoolExecutor(2)
    packages = pool.submit(history.package_manifests, Path(args.releases_root).expanduser())
    se = pool.submit(history.se_manifests, Path(args.freetrain_se_root).expanduser())

    def sources():
        yield from directory_manifests(ROOT / 'plugins')
        yield from directory_manifests(Path(args.additional_root).expanduser() / 'plugins')
        for historical in (packages, se):
            for _, _, _, directory, data, read_relative in reversed(historical.result()[1]):
                yield directory, data, read_relative

    tables = {'trains': {}, 'objects': {}}
    seen, unread = set(), 0
    for directory, data, read_relative in sources():
        # The packages repeat most manifests.
        digest = hashlib.sha256(data).digest()
        if digest in seen or directory in history.EXCLUDED_DIRECTORIES:
            continue
        seen.add(digest)
        try:
            root = history.read_root(data, directory, read_relative)
        except Exception:  # noqa: BLE001 - a manifest ExAV could not read either; its IDs get no hint
            unread += 1
            continue
        for table, identifier, row in rows(root):
            tables[table].setdefault(identifier, row)

    lines = ['{', '"generatedBy": "tools/legacy-import/build-substitution-hints.py",']
    for name, columns in (('trains', ['speed', 'price', 'fare', 'ja', 'en']),
                          ('objects', ['categories', 'population', 'price', 'sizeX', 'sizeY', 'minHeight', 'maxHeight', 'ja', 'en'])):
        lines.append(f'"{name}Columns": {json.dumps(columns)},')
        lines.append(f'"{name}": {{')
        keys = sorted(tables[name])
        lines += [f'{json.dumps(k, ensure_ascii=False)}: {json.dumps(tables[name][k], ensure_ascii=False, separators=(",", ":"))}'
                  + (',' if i < len(keys) - 1 else '') for i, k in enumerate(keys)]
        lines.append('},' if name == 'trains' else '}')
    lines.append('}')
    output = '\n'.join(lines) + '\n'
    json.loads(output)
    if args.check:
        history.require(OUTPUT.read_text(encoding='utf-8') == output, 'Substitution hints drift')
    else:
        OUTPUT.write_text(output, encoding='utf-8')
    print(json.dumps(dict(trains=len(tables['trains']), objects=len(tables['objects']), bytes=len(output.encode()),
                          manifests=len(seen), unread=unread)))


if __name__ == '__main__':
    main()
