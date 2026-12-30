#!/usr/bin/env python3
"""Historical suites of the legacy identity index (follow-up to P10-05, 21 December 2026).

The P10-05 index (OWNER-IMPORT-D2) names legacy contribution IDs from four suites: the bundled
plugins, Additional plugin set V2 and V1, and PluginsExtra. Saves from early ExAV builds also
reference plugins those suites never held, such as the 0.4 city's RESOLVE-F05 pier. This script
appends four fallback suites, from older distributions, to name such IDs in the import report:

- exav-releases: the bundled plugins of every ExAV release package on the OSDN mirror
  (0.2 to 2.1.1.12, with the beta and ALPHA builds);
- plugin-sets: the plugin set packages on the mirror (2005 to 2012 snapshots);
- melodyset-2010: MelodySet20100427;
- freetrain-se: the original FreeTrain plugins in every revision of the FreeTrain SE repository.

A historical suite holds only IDs that no P10-05 suite names, explicitly or as a generated
GenericStructure child, so existing report groups and "Also in" lines do not change. A
GenericStructure parent is recorded only when its own ID is new: late FreeTrain SE revisions
redeclared bundled commercial structures as GenericStructure, which no ExAV build did.

Only files named plugin.xml count, as ExAV's PluginManager loads them. Four V2 snapshots also
carry "コピー ～ plugin.xml" backups (Go-Ro structures); ExAV never registers their 88 IDs.

Owner-excluded plugin directories (EXCLUDED_DIRECTORIES) are never read; the record lists their
manifests. The Hatsumelo rev.2 bells stay unnamed.

A plugin row takes its title and author from the newest package or revision whose manifest of
that directory declares one of the suite's IDs. Manifests the shared parser rejects are listed
in the record; each of their IDs must be named elsewhere, or the build fails.

Sources are read only and never committed:

  --releases-root  the 116 packages from https://ftp.iij.ad.jp/pub/osdn.jp/freetrain-exav/,
                   laid out as {release}/{file}, pinned by SHA-256 in the record;
  --freetrain-se-root  a clone of https://github.com/rdmark/FreeTrainSE, pinned by its revision-set hash.

Without a root, that source's suites are carried over from the committed index and record. The
four P10-05 suites are always carried over unchanged (their generator is
retired; see doc/parity/README.md).

Outputs: src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json and the suites,
index, sample naming and findings of doc/parity/legacy-import-resolution.json.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
from pathlib import Path
import posixpath
import re
import subprocess
import sys
import zipfile

import legacy_manifest

# The records keep the path these tools had when they were written (scripts/...).
ROOT = Path(__file__).resolve().parents[2]
INDEX = ROOT / 'src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json'
RECORD = ROOT / 'doc/parity/legacy-import-resolution.json'
BASE_SUITES = ['bundled', 'v2', 'v1', 'extra']
SUITES = [
    dict(id='exav-releases', english='ExAV release packages 0.2 to 2.1.1.12',
         japanese='ExAV リリースパッケージ 0.2〜2.1.1.12'),
    dict(id='plugin-sets', english='Earlier plugin set packages (2005 to 2012)',
         japanese='過去のプラグインセット（2005〜2012年）'),
    dict(id='melodyset-2010', english='MelodySet (27 April 2010)', japanese='MelodySet（2010年4月27日版）'),
    dict(id='freetrain-se', english='FreeTrain SE (original FreeTrain plugins)',
         japanese='FreeTrain SE（オリジナル FreeTrain プラグイン）'),
]
SUITE_IDS = [s['id'] for s in SUITES]
PACKAGE_SUITES = SUITE_IDS[:3]
MIRROR = 'https://ftp.iij.ad.jp/pub/osdn.jp/freetrain-exav/'
PACKAGE_COUNT = 116
# Local XML fragments declared as SYSTEM entities, by plugin directory: the P0-08 reviewed
# includes (its review script is retired; see doc/parity/README.md).
REVIEWED_INCLUDES = {
    '1703d.E233_keiyo': {'E233/E233keiyo.xml', 'E233/E233keiyo2.xml', '209/209keiyo.xml',
                         '209/209sobu.xml', '209/209kt.xml'},
    '1703d.keisei.AE': {'AE/AE.xml'},
}
# Plugin directories whose manifests are never read, by owner decision. Their IDs stay unnamed
# ("unknown plugin" in a report).
EXCLUDED_DIRECTORIES = {
    # Owner, 21 December 2026: drop all names of the Hatsumelo rev.2 bells. Its five bells
    # (oppai/oppai.xml, MelodySet20100427) are absent from the current MelodySet.
    '1703d.Hatsumelo_rev.2.general_rc': 'owner-excluded 2026-12-21',
}
# Mirrors LegacyGeneratedId (C#): plain decimals, at most nine digits.
GENERATED = re.compile(r'^(.+)-(0|[1-9][0-9]{0,8}):(0|[1-9][0-9]{0,8})$')
CONTRIBUTION_ID = re.compile(r'<contribution\b[^>]*\bid\s*=\s*["\']([^"\']+)')


def require(value, message):
    if not value:
        raise ValueError(message)


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def read_json(path):
    return json.loads(Path(path).read_text(encoding='utf-8'))


def dump(value):
    return json.dumps(value, ensure_ascii=False, indent=2) + '\n'


def decode(data):
    declared = re.search(rb'<\?xml[^>]*encoding=[\'"]([^\'"]+)', data[:200])
    order = ('cp932', 'utf-8-sig') if declared and declared[1].lower() in (b'shift_jis', b'cp932') else ('utf-8-sig', 'cp932')
    for encoding in order:
        try:
            return data.decode(encoding)
        except UnicodeDecodeError:
            pass
    raise ValueError('Unknown text encoding')


# ---------------------------------------------------------------- manifests


def read_root(data, directory, read_relative):
    """The shared bounded parser, after expanding a reviewed SYSTEM include in place."""
    if re.search(rb'<!ENTITY\s+[\w.-]+\s+SYSTEM\b', data):
        allowed = REVIEWED_INCLUDES.get(directory, set())
        text = re.sub(r'<!--.*?-->', '', decode(data), flags=re.S)
        fragments = {}

        def include(match):
            name, _, relative = match.groups()
            require(relative in allowed, f'Unreviewed local XML entity in {directory}: {relative}')
            fragment = decode(read_relative(relative))
            require(not re.search(r'<!\s*(?:DOCTYPE|ENTITY)', fragment, re.I), 'Nested entity in ' + relative)
            fragments[name] = re.sub(r'<\?xml.*?\?>', '', fragment, flags=re.S)
            return f'<!ENTITY {name} "">'
        text = re.sub(r'<!ENTITY\s+([\w.-]+)\s+SYSTEM\s+([\'"])(.*?)\2\s*>', include, text)
        end = text.index(']>') + 2
        text = text[:end] + re.sub(r'&([\w.-]+);', lambda m: fragments.get(m[1], m[0]), text[end:])
        text = re.sub(r'(<\?xml[^>]*encoding=[\'"])[^\'"]+', r'\g<1>utf-8', text)
        data = text.encode('utf-8')
    return legacy_manifest.manifest(data, allow_cp932=True)[0]


def parse(data, directory, read_relative):
    root = read_root(data, directory, read_relative)
    contributions = []
    for node in root.findall('contribution'):
        if 'id' not in node.attrib:
            continue
        recipe = None
        if node.get('type') == 'GenericStructure':
            colors, sprites = legacy_manifest.child_recipe(node)
            recipe = (colors, len(sprites))
        contributions.append((node.attrib['id'], recipe))
    text = lambda tag: (root.findtext(tag) or '').strip()
    return dict(title=text('title'), author=text('author'), contributions=contributions)


def plugin_directory(path):
    parts = path.split('/')
    require(len(parts) >= 2 and parts[-1].lower() == 'plugin.xml', 'Unexpected manifest path ' + path)
    return parts[-2]


def package_suite(file_name):
    name = file_name.lower()
    if 'melodyset' in name:
        return 'melodyset-2010'
    if 'pluginset' in name:
        return 'plugin-sets'
    return 'exav-releases'


def package_manifests(root):
    """(suite, order, label, directory, data, read_relative) for every manifest, oldest package first."""
    files = sorted((p for p in Path(root).glob('*/*.zip')), key=lambda p: (int(p.parent.name), p.name))
    require(len(files) == PACKAGE_COUNT, f'Expected {PACKAGE_COUNT} packages in {root}')
    pins, manifests = [], []
    for order, path in enumerate(files):
        raw = path.read_bytes()
        count = 0

        def walk(archive, prefix, depth):
            nonlocal count
            names = archive.namelist()
            for name in names:
                if name.lower().endswith('.zip'):
                    require(depth < 2, 'Nested archive depth in ' + prefix + name)
                    walk(zipfile.ZipFile(io.BytesIO(archive.read(name))), prefix + name + '!', depth + 1)
                elif name.lower().endswith('/plugin.xml'):
                    count += 1
                    base = posixpath.dirname(name)
                    by_fold = {n.casefold(): n for n in names}

                    def read_relative(relative, base=base, archive=archive, by_fold=by_fold):
                        target = posixpath.normpath(posixpath.join(base, relative))
                        return archive.read(by_fold[target.casefold()])
                    manifests.append((package_suite(path.name), order, prefix + name, plugin_directory(name),
                                      archive.read(name), read_relative))
        walk(zipfile.ZipFile(io.BytesIO(raw)), f'{path.parent.name}/{path.name}!', 0)
        pins.append(dict(release=path.parent.name, file=path.name, sha256=sha(raw), bytes=len(raw), manifests=count,
                         suite=package_suite(path.name)))
    return pins, manifests


def git(repo, *args):
    return subprocess.run(['git', '-C', str(repo), *args], check=True, capture_output=True).stdout


def git_blobs(repo, blobs):
    """{blob: content}, read by one git process."""
    raw = subprocess.run(['git', '-C', str(repo), 'cat-file', '--batch'], input='\n'.join(blobs).encode(),
                         check=True, capture_output=True).stdout
    result, at = {}, 0
    for blob in blobs:
        end = raw.index(b'\n', at)
        name, kind, size = raw[at:end].decode().split()
        require(name == blob and kind == 'blob', 'Unexpected git object ' + blob)
        result[blob] = raw[end + 1:end + 1 + int(size)]
        at = end + 2 + int(size)
    return result


def se_manifests(repo):
    commits = git(repo, 'rev-list', '--all', '--topo-order', '--reverse').decode().split()
    seen = {}
    with ThreadPoolExecutor(4) as pool:
        trees = pool.map(lambda commit: git(repo, 'ls-tree', '-r', '-z', commit).decode('utf-8'), commits)
        for order, (commit, tree) in enumerate(zip(commits, trees)):
            for line in tree.split('\0'):
                if not line:
                    continue
                meta, path = line.split('\t', 1)
                if path.lower().endswith('/plugin.xml'):
                    seen.setdefault((meta.split()[2], path), (order, commit))
    contents = git_blobs(repo, list(dict.fromkeys(blob for blob, _ in seen)))
    manifests = []
    for (blob, path), (order, commit) in seen.items():
        def read_relative(relative, commit=commit, path=path):
            return git(repo, 'show', f'{commit}:{posixpath.normpath(posixpath.join(posixpath.dirname(path), relative))}')
        manifests.append(('freetrain-se', order, f'{commit[:10]}:{path}', plugin_directory(path), contents[blob], read_relative))
    heads = sorted(git(repo, 'for-each-ref', '--format=%(refname) %(objectname)').decode().splitlines())
    pin = dict(repository='FreeTrainSE', refs=heads, revisions=len(commits),
               revisionSetSha256=sha('\n'.join(sorted(commits)).encode()), manifestVersions=len(manifests))
    return pin, manifests


# ---------------------------------------------------------------- suites


class BaseIndex:
    def __init__(self, index):
        base = {i for i, row in enumerate(index['plugins']) if row[0] in BASE_SUITES}
        self.plugins = [row for i, row in enumerate(index['plugins']) if i in base]
        require(len(self.plugins) == len(base) and all(i in base for i in range(len(base))),
                'P10-05 plugin rows must precede the historical rows')
        self.suites = [s for s in index['suites'] if s['id'] in BASE_SUITES]
        require([s['id'] for s in self.suites] == BASE_SUITES, 'Unexpected P10-05 suites')
        self.ids = {k: [o for o in v if o in base] for k, v in index['ids'].items()}
        self.ids = {k: v for k, v in self.ids.items() if v}
        self.generators = {k: [r for r in v if r[0] in base] for k, v in index['generators'].items()}
        self.generators = {k: v for k, v in self.generators.items() if v}

    def names(self, identifier):
        if identifier in self.ids:
            return True
        m = GENERATED.match(identifier)
        return bool(m) and any(int(m[2]) < c and int(m[3]) < s for _, c, s in self.generators.get(m[1], ()))


def build_suites(base, manifests):
    """Per suite: {directory: metadata}, {id: {directories}}, {parent: {directory: recipe}}, skipped."""
    suites = {s: dict(plugins={}, ids={}, generators={}, skipped=[], excluded=[]) for s in {m[0] for m in manifests}}
    parsed_ids = set()
    failures = []
    for suite, order, label, directory, data, read_relative in manifests:
        if directory in EXCLUDED_DIRECTORIES:
            suites[suite]['excluded'].append(dict(manifest=label, reason=EXCLUDED_DIRECTORIES[directory]))
            continue
        try:
            parsed = parse(data, directory, read_relative)
        except Exception as error:  # noqa: BLE001 - recorded and covered below
            failures.append((suite, label, directory, data, f'{type(error).__name__}: {error}'[:160]))
            continue
        target = suites[suite]
        declared = False
        for identifier, recipe in parsed['contributions']:
            parsed_ids.add(identifier)
            if base.names(identifier):
                continue
            declared = True
            target['ids'].setdefault(identifier, set()).add(directory)
            if recipe:
                target['generators'].setdefault(identifier, {})[directory] = recipe
        if declared:
            # Manifests arrive oldest first: the newest declaring manifest names the plugin.
            target['plugins'][directory] = dict(title=parsed['title'], author=parsed['author'])
    for suite, label, directory, data, error in failures:
        try:
            ids = CONTRIBUTION_ID.findall(decode(data))
        except ValueError:
            ids = []
        uncovered = [i for i in ids if i not in parsed_ids and not base.names(i)]
        # A manifest that cannot be parsed must not hide an ID only it declares.
        require(not uncovered, f'{label}: unparsed manifest declares unnamed IDs {uncovered[:5]}')
        suites[suite]['skipped'].append(dict(manifest=label, error=error, ids=len(ids)))
    return suites


# ---------------------------------------------------------------- index and record


def render_index(suites, plugins, ids, generators):
    lines = ['{', '"schemaVersion": 1,', '"slice": "P10-05",',
             '"generatedBy": "scripts/review-legacy-history.py",',
             '"generatedIdFormat": "{parent}-{color}:{sprite}",',
             '"suites": [']
    lines += [json.dumps(s, ensure_ascii=False) + (',' if i < len(suites) - 1 else '') for i, s in enumerate(suites)]
    lines += ['],', '"plugins": [']
    lines += [json.dumps(p, ensure_ascii=False) + (',' if i < len(plugins) - 1 else '') for i, p in enumerate(plugins)]
    lines += ['],', '"ids": {']
    keys = sorted(ids)
    lines += [json.dumps(k, ensure_ascii=False) + ': ' + json.dumps(ids[k]) + (',' if i < len(keys) - 1 else '')
              for i, k in enumerate(keys)]
    lines += ['},', '"generators": {']
    keys = sorted(generators)
    lines += [json.dumps(k, ensure_ascii=False) + ': ' + json.dumps(generators[k], separators=(',', ':')) +
              (',' if i < len(keys) - 1 else '') for i, k in enumerate(keys)]
    lines += ['}', '}']
    return '\n'.join(lines) + '\n'


def committed_suite(index, record, suite):
    rows = {i: row for i, row in enumerate(index['plugins']) if row[0] == suite}
    require(rows, f'{suite}: no source root given and no committed rows to carry over')
    built = dict(plugins={row[1]: dict(title=row[2], author=row[3]) for row in rows.values()}, ids={}, generators={})
    for identifier, owners in index['ids'].items():
        for o in owners:
            if o in rows:
                built['ids'].setdefault(identifier, set()).add(rows[o][1])
    for parent, entries in index['generators'].items():
        for o, colors, sprites in entries:
            if o in rows:
                built['generators'].setdefault(parent, {})[rows[o][1]] = (colors, sprites)
    previous = next(s for s in record['suites'] if s['id'] == suite)
    built['source'] = previous['source']
    return built


def first_suite(identifier, suite_of, ids, generators):
    """LegacyIdentityIndex.Find order: explicit owners, then generated owners."""
    if identifier in ids:
        return suite_of[ids[identifier][0]]
    m = GENERATED.match(identifier)
    if m:
        for o, colors, sprites in generators.get(m[1], ()):
            if int(m[2]) < colors and int(m[3]) < sprites:
                return suite_of[o]
    return None


def build(args):
    notes = []
    index = read_json(INDEX)
    record = read_json(RECORD)
    base = BaseIndex(index)

    built = {}
    if args.releases_root:
        pins, manifests = package_manifests(Path(args.releases_root).expanduser())
        for suite, data in build_suites(base, manifests).items():
            data['source'] = dict(mirror=MIRROR, packages=[{k: v for k, v in p.items() if k != 'suite'}
                                                          for p in pins if p['suite'] == suite],
                                  skippedManifests=data.pop('skipped'), excludedManifests=data.pop('excluded'))
            built[suite] = data
    else:
        for suite in PACKAGE_SUITES:
            built[suite] = committed_suite(index, record, suite)
        notes.append('packages: --releases-root not given; their suites carried over from the committed index')
    if args.freetrain_se_root:
        pin, manifests = se_manifests(Path(args.freetrain_se_root).expanduser())
        data = build_suites(base, manifests)['freetrain-se']
        pin['skippedManifests'] = data.pop('skipped')
        pin['excludedManifests'] = data.pop('excluded')
        data['source'] = pin
        built['freetrain-se'] = data
    else:
        built['freetrain-se'] = committed_suite(index, record, 'freetrain-se')
        notes.append('freetrain-se: --freetrain-se-root not given; its suite carried over from the committed index')
    if args.check:
        for suite in SUITE_IDS:
            previous = next((s['source'] for s in record['suites'] if s['id'] == suite), None)
            if previous is not None:
                require(previous == built[suite]['source'], f'{suite}: source pins differ from the record')

    plugins = [list(row) for row in base.plugins]
    ids = {k: list(v) for k, v in base.ids.items()}
    generators = {k: [list(r) for r in v] for k, v in base.generators.items()}
    for suite in SUITE_IDS:
        rows = {}
        for directory in sorted(built[suite]['plugins']):
            p = built[suite]['plugins'][directory]
            rows[directory] = len(plugins)
            plugins.append([suite, directory, p['title'], p['author']])
        for identifier, owners in built[suite]['ids'].items():
            ids.setdefault(identifier, []).extend(rows[d] for d in sorted(owners))
        for parent, recipes in built[suite]['generators'].items():
            generators.setdefault(parent, []).extend([rows[d], c, s] for d, (c, s) in sorted(recipes.items()))
    suites = base.suites + SUITES
    index_text = render_index(suites, plugins, ids, generators)
    raw = index_text.encode('utf-8')

    record['suites'] = [s for s in record['suites'] if s['id'] in BASE_SUITES] + [
        dict(id=s['id'], english=s['english'], japanese=s['japanese'], source=built[s['id']]['source'],
             plugins=len(built[s['id']]['plugins']), explicitIds=len(built[s['id']]['ids']),
             generators=len(built[s['id']]['generators']),
             generatedIds=sum(c * sp for r in built[s['id']]['generators'].values() for c, sp in r.values()))
        for s in SUITES]
    record['index'] = dict(path=record['index']['path'], sha256=sha(raw), bytes=len(raw), plugins=len(plugins),
                           ids=len(ids), generators=len(generators))
    # Historical suites name only IDs no P10-05 suite names, so a sample changes only where an
    # ID was unknown: it moves from "unknown" to the suite that now names it first.
    suite_of = [row[0] for row in plugins]
    for sample in record['samples']:
        counts = dict(sample['firstSuite'])
        still = []
        for identifier in sample['unknownIds']:
            suite = first_suite(identifier, suite_of, ids, generators)
            if suite is None:
                still.append(identifier)
                continue
            counts[suite] = counts.get(suite, 0) + 1
            counts['unknown'] -= 1
        if counts.get('unknown') == 0:
            del counts['unknown']
        sample['firstSuite'] = dict(sorted(counts.items()))
        sample['unknownIds'] = still
    findings = {f['id']: f for f in record['findings']}
    findings['RESOLVE-F05']['finding'] = (
        '{556E9EC4-5751-43DA-8F08-A1484E233811} (0.4 sample, 2 rail-side structures) is in no P10-05 suite. It is the '
        'second brick pier of Ayase\'s もっと橋脚 (org.kohsuke.freetrain.stationary.ayase), bundled with ExAV 0.2 to 0.7.1 '
        'and FreeTrain SE. ExAV 0.8 and later ship いっちー\'s もっともっと橋脚 in that directory under new IDs. Its first four '
        'sprites are pixel-identical, so StructureContributionAliases maps all four old IDs to them. The historical suites '
        'still name the old IDs.')
    findings['RESOLVE-F07'] = dict(id='RESOLVE-F07', finding=(
        'Historical suites (scripts/review-legacy-history.py) name IDs from the ExAV release and plugin set packages on '
        'the OSDN mirror and from every FreeTrain SE revision. They hold only IDs no P10-05 suite names, so they add '
        'names and change no resolution, report group or "Also in" line. Late FreeTrain SE revisions redeclare bundled '
        'commercial structures as GenericStructure; a historical parent is recorded only when its own ID is new.'))
    record['findings'] = [findings[k] for k in sorted(findings)]
    return index_text, record, notes


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--releases-root', help='the OSDN freetrain-exav packages, as {release}/{file}')
    parser.add_argument('--freetrain-se-root', help='the FreeTrain SE Git repository')
    args = parser.parse_args()
    index_text, record, notes = build(args)
    for note in notes:
        print(note)
    if args.check:
        require(INDEX.read_text(encoding='utf-8') == index_text, 'Identity index drift')
        require(read_json(RECORD) == record, 'Resolution record drift')
    else:
        INDEX.write_text(index_text, encoding='utf-8')
        RECORD.write_text(dump(record), encoding='utf-8')
    print(json.dumps(dict(index=record['index'], suites={s['id']: [s['plugins'], s['explicitIds'], s['generators']]
                                                         for s in record['suites']}), ensure_ascii=False))


if __name__ == '__main__':
    try:
        main()
    except ValueError as error:
        sys.exit(f'error: {error}')
