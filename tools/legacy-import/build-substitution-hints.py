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

# Curated fallback hints for historical or separately distributed plugins not present in the
# pinned archives above (applied via setdefault, so any live manifest in --additional-root or
# --extra-root takes precedence).
CURATED_HINTS = {
    'trains': {
        # Horitake (horitake11): Horitake Railway (Fictional)
        '{607DACC8-4508-45A5-806D-61AE0EE0AADB}': [1, 10000000, 400, 'ホリタケ鉄道 １０００型 基本', 'Horitake Railway 1000 Series Standard'],
        '{6A85196A-7702-4CDD-83F8-E559FDAC6100}': [1, 10000000, 400, 'ホリタケ鉄道 １０００型 帯あり', 'Horitake Railway 1000 Series With Stripe'],
        '{A31A4C0E-A612-4A32-B2B4-C24906D775DB}': [2, 15500000, 400, 'ホリタケ鉄道 １１０００型 基本', 'Horitake Railway 11000 Series Standard'],
        '{AAAE48D8-FC0B-45C6-BBB5-D5FF32EE89D3}': [2, 15000000, 400, 'ホリタケ鉄道 １００００型 基本', 'Horitake Railway 10000 Series Standard'],
    },
    'objects': {
        # Horitake (horitake7 / snowmanset.zip): Snowman Set
        '{12CA8CE9-7D92-44CA-BB96-47C4A60A831}': ['5031', '', 2000000, 2, 2, 4, 4, '雪だるま 1', 'Snowman Plain'],
        '{12CA8CE9-7D92-44CA-BB96-47C4A60A835}': ['5031', '', 2000000, 2, 2, 4, 4, '雪だるま 3', 'Snowman With Hat and Buttons'],
        '{12CA8CE9-7D92-44CA-BB96-47C4A60A839}': ['5031', '', 2000000, 2, 2, 4, 4, '雪だるま 標準', 'Snowman Standard (With Hat)'],
        '{12CA8CE9-7D92-44CA-BB96-47C4A60A83TDR}': ['5031', '', 2000000, 2, 2, 4, 4, '雪だるま 4', 'Snowman With Buttons'],
        # Hermes / 白川郷の人 (pre-2009 standalone Gassho-zukuri house, predecessor of gassho.Hermes)
        '{1CDCD81D-8368-4CBC-HERM-0F1FDBD1E996}': ['0101', 'Residential', 500000, 1, 1, 1, 1, '合掌造り', 'Gassho-zukuri House'],
        # Horitake (horitake12): Shop-Houses
        '{55FFDE0B-C94E-40AE-996D-EBC0C0942B4F}': ['1001,0101,4001', 'Residential', 500000, 1, 1, 1, 1, '店舗付き住宅', 'Shop-Houses'],
        # Horitake (horitake8 / horitake9 / horitake10): Simple Station Buildings (Brown / Green / Blue)
        '{6D9891CA-FA39-48DE-B271-6AE312DEDF}': ['80', '', 7000000, 1, 1, 1, 1, '青色の駅舎 (3)', 'Blue Station Building (3)'],
        '{6D9891CA-FA39-48DE-B271-6AE312DEDF9}': ['80', '', 7000000, 1, 1, 1, 1, '緑色の駅舎 (3)', 'Green Station Building (3)'],
        '{6D9891CA-FA39-48DE-B271-6AE312DEDF9B}': ['80', '', 7000000, 1, 1, 1, 1, '茶色の駅舎 (3)', 'Brown Station Building (3)'],
        '{8A3F6CB3-6B06-49C4-848C-3982D74BB3}': ['80', '', 7000000, 1, 1, 1, 1, '青色の駅舎 (2)', 'Blue Station Building (2)'],
        '{8A3F6CB3-6B06-49C4-848C-3982D74BB3D}': ['80', '', 7000000, 1, 1, 1, 1, '緑色の駅舎 (2)', 'Green Station Building (2)'],
        '{8A3F6CB3-6B06-49C4-848C-3982D74BB3D1}': ['80', '', 7000000, 1, 1, 1, 1, '茶色の駅舎 (2)', 'Brown Station Building (2)'],
        '{97AC9A93-225D-421C-842B-51E70525A}': ['80', '', 7000000, 1, 1, 1, 1, '青色の駅舎 (4)', 'Blue Station Building (4)'],
        '{97AC9A93-225D-421C-842B-51E70525AB9}': ['80', '', 7000000, 1, 1, 1, 1, '緑色の駅舎 (4)', 'Green Station Building (4)'],
        '{97AC9A93-225D-421C-842B-51E70525AB94}': ['80', '', 7000000, 1, 1, 1, 1, '茶色の駅舎 (4)', 'Brown Station Building (4)'],
        '{DB312B67-7C80-4C60-B252-7FAE4D3745}': ['80', '', 7000000, 1, 1, 1, 1, '青色の駅舎 (1)', 'Blue Station Building (1)'],
        '{DB312B67-7C80-4C60-B252-7FAE4D37458}': ['80', '', 7000000, 1, 1, 1, 1, '緑色の駅舎 (1)', 'Green Station Building (1)'],
        '{DB312B67-7C80-4C60-B252-7FAE4D374583}': ['80', '', 7000000, 1, 1, 1, 1, '茶色の駅舎 (1)', 'Brown Station Building (1)'],
        # Horitake (horitake.HM / HM.zip): Haunted Mansion (TDR 25th Anniversary)
        '{A92EF375-E1DF-4E0C-BB77-B206A7F7DC}': ['5031', 'LeisureLand', 100000000, 2, 2, 3, 3, 'ホーンテッド・マンション', 'Haunted Mansion'],
    },
}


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
    parser.add_argument('--extra-root', action='append', default=[],
                        help='additional plugin-set root (e.g. NoveltyPluginSet); may be repeated')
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
        for extra in args.extra_root:
            yield from directory_manifests(Path(extra).expanduser() / 'plugins')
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

    for table, curated in CURATED_HINTS.items():
        for identifier, row in curated.items():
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
