#!/usr/bin/env python3
"""P10-05 legacy identity index (D2) and contribution-resolution record.

The importer resolves every contribution reference of an ExAV save in tiers (exact ID,
generated GenericStructure form, default departure bell, omission) against the installed
catalog. For the report it names every ID, resolved or not, from a metadata-only identity
index shipped in the default build (OWNER-IMPORT-D2): contribution ID, or generated form,
to plugin directory, title, author and origin suite. No art or other content.

Sources, newest first:

- bundled: the shipped stable catalog src/FreeTrain.Online.Content/bundled-v2.json
  (contributions, factories and owner-excluded declarations);
- v2: the committed metadata-only P0-08 review of the non-free V2 suite
  (doc/parity/exav-optional-review.json; the 450 selected manifests);
- v1: the V1 additional plugin set (AdditionalPluginSet, 436 manifests, 6 August 2011). It
  is not committed and has no Git history, so it is read only from an explicitly supplied
  --v1-root and pinned by a file-set hash; without the root, its rows are carried over from
  the committed index;
- extra: the historical PluginsExtra ledger (doc/parity/historical/extra-suite-ledger.json,
  228 manifests).

GenericStructureContribution.loadSprites registers one child per color and sprite node as
'{parent}-{color}:{sprite}' (the only contribution-ID generator the importer resolves). The
index stores each parent's recipe (colors, sprites), not the expanded children; --source-root
re-reads the generator line in every archive tree.

Outputs: the runtime index src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json
(embedded in the Persistence assembly) and the record doc/parity/legacy-import-resolution.json.
The untracked 0.4 and 0.6.2 samples are re-measured when present; otherwise their committed
rows are kept and the check says so.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import subprocess
import sys

import parity_nrbf

ROOT = Path(__file__).resolve().parents[1]
INDEX = ROOT / 'src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json'
RECORD = ROOT / 'doc/parity/legacy-import-resolution.json'
BUNDLED = ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json'
V2_REVIEW = ROOT / 'doc/parity/exav-optional-review.json'
EXTRA_LEDGER = ROOT / 'doc/parity/historical/extra-suite-ledger.json'
SOURCE_REVISION = '883cf7d81cf49db25ff38cd3a25d0f140afe31a0'
GENERATOR_PATH = 'plugins/jp.co.tripod.chiname.lib.generic/GenericStructureContribution.cs'
GENERATOR_LINE = 'e.Attributes["id"].Value = this.id+"-"+i+":"+j;'
# Every ExAV tree in the archive; the 0.4/0.6 cores have no source, so their samples are the evidence.
ARCHIVE_TREES = ['trunk', 'Release1.0/trunk', 'Beta2.0.2.11/trunk', 'Beta2.0.2.11/ALPHA3/trunk',
                 'Beta2.2.0.1/trunk', 'ALPHA3/trunk']
# Mirrors LegacyGeneratedId (C#): plain decimals, at most nine digits.
GENERATED = re.compile(r'^(.+)-(0|[1-9][0-9]{0,8}):(0|[1-9][0-9]{0,8})$')
DEFAULT_BELL = '{9B087AEA-6E9C-48cd-A1F3-1B774500752E}'
POPULATION = 'freetrain.contributions.common.StructureContribution+PopulationReferenceImpl'
SUITES = [
    dict(id='bundled', english='ExAV 2.1.1.12 bundled plugins', japanese='ExAV 2.1.1.12 同梱プラグイン'),
    dict(id='v2', english='Additional plugin set V2 (26 September 2012)', japanese='追加プラグインセット V2（2012年9月26日版）'),
    dict(id='v1', english='Additional plugin set V1 (6 August 2011)', japanese='追加プラグインセット V1（2011年8月6日版）'),
    dict(id='extra', english='PluginsExtra (historical set)', japanese='PluginsExtra（旧プラグインセット）'),
]
SUITE_ORDER = [s['id'] for s in SUITES]
V1_PIN = dict(manifests=436, readme='readme.txt')

spec = importlib.util.spec_from_file_location('review_legacy_import', ROOT / 'scripts/review-legacy-import.py')
legacy_import = importlib.util.module_from_spec(spec)
spec.loader.exec_module(legacy_import)


def require(value, message):
    if not value:
        raise ValueError(message)


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def read(path):
    return json.loads(Path(path).read_text(encoding='utf-8'))


def dump(value):
    return json.dumps(value, ensure_ascii=False, indent=2) + '\n'


def plugin_dir(path):
    parts = path.split('/')
    require(parts[-1].lower() == 'plugin.xml' and len(parts) >= 3, 'Unexpected manifest path ' + path)
    return parts[-2]


# ---------------------------------------------------------------- suites


def bundled_suite():
    catalog = read(BUNDLED)

    # The manifests are English source since the plugin localization; ExAV saves and
    # the other suites name plugins in ExAV's Japanese, kept as each manifest's `ja` text.
    def exav(p, field):
        value = p.get(field) or ''
        entry = catalog.get('localizations', {}).get(p['id'], {}).get('locales', {}).get('ja', {}).get(field)
        return entry['text'] if entry and entry['source'] == value else value
    plugins = {p['id']: dict(dir=plugin_dir(p['path']), title=exav(p, 'title'), author=exav(p, 'author'))
               for p in catalog['plugins']}
    for p in catalog['plugins']:
        require(plugin_dir(p['path']) == p['id'], 'Bundled plugin directory differs from its ID: ' + p['path'])
    # Owner-excluded plugins (the A4 BGM factory) are named too: the index identifies, it does not provide.
    for e in catalog['excluded']:
        plugins.setdefault(e['pluginId'], dict(dir=e['pluginId'], title='', author=''))
    ids, generators = {}, {}
    for row in catalog['contributions'] + catalog['factories'] + catalog['excluded']:
        ids.setdefault(row['id'], set()).add(row['pluginId'])
    for row in catalog['contributions']:
        if row['type'] == 'GenericStructure':
            generators.setdefault(row['id'], set()).add((row['pluginId'],) + recipe(row['declaration']))
    return plugins, ids, generators


def recipe(declaration):
    # GenericStructureContribution.loadSprites: colors are <spriteType>/<colorVariation> (one when
    # none), sprites the <picture>/<sprite>/<pictures>/<sprites> nodes.
    tags = [c['tag'] for c in declaration['children']]
    colors = sum(t in ('spriteType', 'colorVariation') for t in tags)
    return max(1, colors), sum(t in ('picture', 'sprite', 'pictures', 'sprites') for t in tags)


def v2_suite():
    review = read(V2_REVIEW)
    selected = {p['path']: p for p in review['plugins'] if p['directChildOfPluginRoot']}
    require(len(selected) == 450, 'Expected the 450 selected V2 manifests')
    plugins = {plugin_dir(path): dict(dir=plugin_dir(path), title=p['title'] or '', author=p['author'] or '')
               for path, p in selected.items()}
    ids, generators = {}, {}
    for r in review['recipes']:
        if r['path'] in selected:
            ids.setdefault(r['id'], set()).add(plugin_dir(r['path']))
    extents = {}
    for g in review['generatedChildren']:
        m = GENERATED.match(g['id'])
        require(m, 'Unexpected generated ID ' + g['id'])
        for o in g['owners']:
            if o['path'] in selected:
                key = (m[1], plugin_dir(o['path']))
                c, s = extents.get(key, (0, 0))
                extents[key] = (max(c, int(m[2]) + 1), max(s, int(m[3]) + 1))
    for (parent, plugin), (colors, sprites) in extents.items():
        generators.setdefault(parent, set()).add((plugin, colors, sprites))
    expanded = sum(c * s for _, c, s in (x for v in generators.values() for x in v))
    owned = sum(1 for g in review['generatedChildren'] for o in g['owners'] if o['path'] in selected)
    require(expanded == owned, 'V2 generated children are not complete color × sprite rectangles')
    return plugins, ids, generators, dict(revision=review['source']['revision'], packageVersion=review['source']['packageVersion'],
                                          packageDate=review['source']['packageDate'])


def extra_suite():
    ledger = read(EXTRA_LEDGER)
    plugins = {plugin_dir(p['baselinePath']): dict(dir=plugin_dir(p['baselinePath']), title=p.get('title') or '',
                                                   author=p.get('author') or '') for p in ledger['plugins']}
    ids, generators = {}, {}
    for c in ledger['contributions']:
        if c.get('generatedFrom'):
            continue
        plugin = plugin_dir(c['baselinePath'])
        ids.setdefault(c['contributionId'], set()).add(plugin)
        if c.get('generatedRecipe'):
            r = c['generatedRecipe']
            require(r['idFormat'] == '{parent}-{color}:{direction}', 'Unexpected PluginsExtra generated-ID format')
            generators.setdefault(c['contributionId'], set()).add((plugin, r['colors'], r['directions']))
    return plugins, ids, generators, dict(revision=ledger['revision'])


class DirectoryTree:
    """The review parser's tree interface over a plain directory (V1 has no Git history)."""
    def __init__(self, root):
        root = Path(root)
        self.files = {p.relative_to(root).as_posix(): p for p in sorted(root.rglob('*')) if p.is_file()}
        self.entries = {k: ('100644', None) for k in self.files}

    def read(self, path):
        return self.files[path].read_bytes()

    def text(self, path):
        data = self.read(path)
        for encoding in ('utf-8-sig', 'cp932'):
            try:
                return data.decode(encoding), encoding
            except UnicodeDecodeError:
                pass
        raise ValueError('Unknown text encoding: ' + path)


def v1_suite(root):
    spec = importlib.util.spec_from_file_location('review_exav_optional', ROOT / 'scripts/review-exav-optional.py')
    optional = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(optional)
    tree = DirectoryTree(root)
    paths = [p for p in tree.entries if p.startswith('plugins/') and p.split('/')[-1].lower() == 'plugin.xml']
    require(len(paths) == V1_PIN['manifests'] and all(p.count('/') == 2 for p in paths),
            f'Expected {V1_PIN["manifests"]} direct V1 manifests in {root}')
    parsed = {p: optional.parse_manifest(tree, p) for p in paths}
    hashed = {p: sha(tree.read(p)) for p in paths}
    for _, includes, _ in parsed.values():
        hashed.update({i['path']: i['sha256'] for i in includes})
    hashed[V1_PIN['readme']] = sha(tree.read(V1_PIN['readme']))
    file_set = sha(''.join(f'{p}\0{h}\n' for p, h in sorted(hashed.items())).encode())
    plugins, ids, generators = {}, {}, {}
    for path, (root_node, _, _) in parsed.items():
        text = lambda tag: (root_node.findtext(tag) or '').strip()
        plugins[plugin_dir(path)] = dict(dir=plugin_dir(path), title=text('title'), author=text('author'))
        for node in root_node.findall('contribution'):
            ids.setdefault(node.attrib['id'], set()).add(plugin_dir(path))
            if node.get('type') == 'GenericStructure':
                colors, sprites = optional.inv.child_recipe(node)
                generators.setdefault(node.attrib['id'], set()).add((plugin_dir(path), colors, len(sprites)))
    return plugins, ids, generators, dict(fileSetSha256=file_set, files=len(hashed))


def committed_v1():
    index = json.loads(INDEX.read_text(encoding='utf-8'))
    plugins = {}
    for i, (suite, directory, title, author) in enumerate(index['plugins']):
        if suite == 'v1':
            plugins[i] = dict(dir=directory, title=title, author=author)
    ids, generators = {}, {}
    for identifier, owners in index['ids'].items():
        for o in owners:
            if o in plugins:
                ids.setdefault(identifier, set()).add(plugins[o]['dir'])
    for parent, rows in index['generators'].items():
        for o, colors, sprites in rows:
            if o in plugins:
                generators.setdefault(parent, set()).add((plugins[o]['dir'], colors, sprites))
    previous = read(RECORD)['suites']
    source = next(s['source'] for s in previous if s['id'] == 'v1')
    return {p['dir']: p for p in plugins.values()}, ids, generators, source


# ---------------------------------------------------------------- index


def build_index(suites):
    plugin_rows, plugin_index = [], {}
    for suite in SUITE_ORDER:
        for directory, p in sorted(suites[suite]['plugins'].items()):
            plugin_index[(suite, directory)] = len(plugin_rows)
            plugin_rows.append([suite, directory, p['title'], p['author']])
    ids, generators = {}, {}
    for suite in SUITE_ORDER:
        for identifier, owners in suites[suite]['ids'].items():
            ids.setdefault(identifier, []).extend(plugin_index[(suite, o)] for o in sorted(owners))
        for parent, rows in suites[suite]['generators'].items():
            generators.setdefault(parent, []).extend([plugin_index[(suite, o)], c, s] for o, c, s in sorted(rows))
    lines = ['{', '"schemaVersion": 1,', '"slice": "P10-05",',
             '"generatedBy": "scripts/review-legacy-identity.py",',
             '"generatedIdFormat": "{parent}-{color}:{sprite}",',
             '"suites": [']
    lines += [json.dumps(s, ensure_ascii=False) + (',' if i < len(SUITES) - 1 else '') for i, s in enumerate(SUITES)]
    lines += ['],', '"plugins": [']
    lines += [json.dumps(p, ensure_ascii=False) + (',' if i < len(plugin_rows) - 1 else '') for i, p in enumerate(plugin_rows)]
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


def generated_matches(identifier, suites, only=None):
    m = GENERATED.match(identifier)
    if not m:
        return None, []
    parent, color, sprite = m[1], int(m[2]), int(m[3])
    found = [suite for suite in SUITE_ORDER if suite in (only or SUITE_ORDER) and
             any(color < colors and sprite < sprites for _, colors, sprites in suites[suite]['generators'].get(parent, ()))]
    return dict(parent=parent, color=color, sprite=sprite), found


def identity(identifier, suites):
    explicit = [s for s in SUITE_ORDER if identifier in suites[s]['ids']]
    form, generated = generated_matches(identifier, suites)
    return explicit, generated if form else []


# ---------------------------------------------------------------- samples


def sample_ids(path):
    raw = path.read_bytes()
    world = parity_nrbf.Reader(raw, parity_nrbf.Limits()).streams()[1]
    nodes = world['nodes']
    value = lambda n: nodes[legacy_import.members(n, 'id')[0]['ref']]['value']
    ids = sorted({value(n) for n in nodes.values() if n.get('type') == legacy_import.REFERENCE})
    population = sorted({value(n) for n in nodes.values() if n.get('type') == POPULATION})
    return sha(raw), ids, population


def tiers(ids, suites, installed):
    """Distinct-ID tiers against a catalog of the given suites (explicit IDs registered, GenericStructure
    children by recipe; the bundled catalog also registers its one generated child explicitly)."""
    counts = dict(exact=0, generated=0, defaultBell=0, omitted=0)
    for identifier in ids:
        if any(identifier in suites[s]['ids'] for s in installed):
            counts['exact'] += 1
        elif generated_matches(identifier, suites, installed)[1]:
            counts['generated'] += 1
        else:
            counts['omitted'] += 1
    return counts


def measure_sample(path, suites):
    digest, ids, population = sample_ids(path)
    label = legacy_import.KNOWN_SAMPLES[digest][0]
    named = {}
    generated_rows = []
    for identifier in ids:
        explicit, generated = identity(identifier, suites)
        suite = (explicit or generated or ['unknown'])[0]
        named[suite] = named.get(suite, 0) + 1
        form, found = generated_matches(identifier, suites)
        if form and not explicit:
            require(found, f'{label}: generated-form ID {identifier} is outside every suite recipe')
            generated_rows.append(dict(id=identifier, **form, suites=found))
    require(set(population) <= set(ids), f'{label}: a listener population ID is no contribution reference')
    return dict(label=label, sampleSha256=digest, ids=len(ids), populationIds=len(population),
                firstSuite=dict(sorted(named.items())),
                unknownIds=[i for i in ids if not any(identity(i, suites))],
                generatedForm=generated_rows,
                baseOnly=tiers(ids, suites, ['bundled']),
                withV2=tiers(ids, suites, ['bundled', 'v2']))


# ---------------------------------------------------------------- record


def check_source(source_root):
    rows = []
    for tree in ARCHIVE_TREES:
        path = f'{tree}/{GENERATOR_PATH}'
        blob = subprocess.run(['git', '-C', source_root, 'rev-parse', f'{SOURCE_REVISION}:{path}'],
                              check=True, capture_output=True, text=True).stdout.strip()
        text = subprocess.run(['git', '-C', source_root, 'cat-file', 'blob', blob], check=True, capture_output=True).stdout
        lines = [i + 1 for i, line in enumerate(text.decode('cp932').splitlines()) if line.strip() == GENERATOR_LINE]
        require(len(lines) == 1, f'{path}: expected one generator line')
        rows.append(dict(tree=tree, blob=blob, line=lines[0]))
    return rows


def build(args):
    notes = []
    b_plugins, b_ids, b_gen = bundled_suite()
    v2_plugins, v2_ids, v2_gen, v2_source = v2_suite()
    x_plugins, x_ids, x_gen, x_source = extra_suite()
    if args.v1_root:
        v1_plugins, v1_ids, v1_gen, v1_source = v1_suite(args.v1_root)
        if RECORD.exists() and args.check:
            pinned = next(s['source'] for s in read(RECORD)['suites'] if s['id'] == 'v1')
            require(pinned == v1_source, 'V1 file set differs from the pinned file set')
    else:
        v1_plugins, v1_ids, v1_gen, v1_source = committed_v1()
        notes.append('v1: --v1-root not given; V1 rows carried over from the committed index')
    suites = dict(
        bundled=dict(plugins=b_plugins, ids=b_ids, generators=b_gen,
                     source=dict(catalog='src/FreeTrain.Online.Content/bundled-v2.json', revision=SOURCE_REVISION)),
        v2=dict(plugins=v2_plugins, ids=v2_ids, generators=v2_gen,
                source=dict(review='doc/parity/exav-optional-review.json', **v2_source)),
        v1=dict(plugins=v1_plugins, ids=v1_ids, generators=v1_gen, source=v1_source),
        extra=dict(plugins=x_plugins, ids=x_ids, generators=x_gen,
                   source=dict(ledger='doc/parity/historical/extra-suite-ledger.json', **x_source)))
    require(DEFAULT_BELL in b_ids, 'The default bell is not bundled')
    index_text = build_index(suites)

    previous = read(RECORD) if RECORD.exists() else {}
    samples = []
    previous_samples = {s['sampleSha256']: s for s in previous.get('samples', [])}
    for digest, (label, local) in legacy_import.KNOWN_SAMPLES.items():
        path = ROOT / local
        if path.exists():
            samples.append(measure_sample(path, suites))
        elif digest in previous_samples:
            samples.append(previous_samples[digest])
            notes.append(f'{label}: sample absent; committed row kept')
        else:
            notes.append(f'{label}: sample absent and not recorded')

    if args.source_root:
        generator_pins = check_source(args.source_root)
    else:
        generator_pins = previous.get('generatedIdRule', {}).get('sourcePins')
        notes.append('source pins: --source-root not given; committed pins kept')
        require(generator_pins, 'Run once with --source-root to pin the generator line')

    v2_only = sorted(set(v2_ids) - set(v1_ids))
    extra_only = sorted(set(x_ids) - set(v2_ids))
    extra_generated_only = 0
    for parent, rows in x_gen.items():
        for _, colors, sprites in rows:
            for c in range(colors):
                for s in range(sprites):
                    if not any(c < cc and s < ss for _, cc, ss in v2_gen.get(parent, ())):
                        extra_generated_only += 1
    record = dict(
        schemaVersion=1, slice='P10-05', reviewedOn='2026-12-17',
        status='Delivered at resolution scope: identity index shipped, resolver has no caller yet (P10-08).',
        decisions=['OWNER-IMPORT-D1', 'OWNER-IMPORT-D2', 'OWNER-IMPORT-FALLBACK-2026-12-16'],
        tiers=[
            dict(id='exact', rule='The ID is registered by the bundled catalog or an installed pack (contributions and factories).'),
            dict(id='generated', rule='The ID has the form {parent}-{color}:{sprite}, the parent is an installed GenericStructure '
                 'and color < its colors and sprite < its sprite nodes: the child GenericStructureContribution.loadSprites '
                 'registers. Prepared optional packs list only the parent.'),
            dict(id='defaultBell', rule='departure-bells only (D1): an unresolved bell becomes the bundled default bell.',
                 target=DEFAULT_BELL),
            dict(id='omitted', rule='Anything else; P10-06 applies the family cascade.')],
        generatedIdRule=dict(
            format='{parent}-{color}:{sprite}', sourcePins=generator_pins,
            profiles=[
                dict(profile='stable 2.1.1.12', evidence='source (trunk) and the owner buildings sample: 7 generated-form IDs, '
                     'all within their V2 recipe'),
                dict(profile='0.6.x', evidence='no generated-form ID in the 0.6.2 sample; no 0.6 source. The rule is identical '
                     'in every archive tree from Release1.0 (1.0.1.0) to ALPHA3 (3.1.1.4).'),
                dict(profile='0.4', evidence='no 0.4 source; the 0.4 sample\'s 3 generated-form IDs are all within the stable '
                     'recipe of their V2 and PluginsExtra parents, so 0.4 generation matches stable for every observed ID.')]),
        explicitAliases=[],
        suites=[dict(id=s['id'], english=s['english'], japanese=s['japanese'], source=suites[s['id']]['source'],
                     plugins=len(suites[s['id']]['plugins']), explicitIds=len(suites[s['id']]['ids']),
                     generators=len(suites[s['id']]['generators']),
                     generatedIds=sum(c * sp for rows in suites[s['id']]['generators'].values() for _, c, sp in rows))
                for s in SUITES],
        overlaps=dict(v1OnlyExplicit=len(set(v1_ids) - set(v2_ids)), v2OnlyExplicitVsV1=len(v2_only),
                      extraOnlyExplicit=len(extra_only), extraOnlyGenerated=extra_generated_only,
                      bundledInOptional=len(set(b_ids) & (set(v2_ids) | set(v1_ids) | set(x_ids)))),
        findings=[
            dict(id='RESOLVE-F01', finding='The plan\'s alias examples -2,0 and -f0 are explicit manifest IDs, not generated forms '
                 '(V2 declares 510 IDs ending -N,N and 13 ending -fN). They resolve in the exact tier.'),
            dict(id='RESOLVE-F02', finding='The pinned tree has two contribution-ID generators: GenericStructure children '
                 '({parent}-{color}:{sprite}, the same line in all six archive trees) and the owner-excluded A4 BGM factory '
                 '({id}-{fileName}). BGM is read and dropped (IMPORT-F06), so only the first is resolved.'),
            dict(id='RESOLVE-F03', finding='The bundled catalog registers its one generated child (null-contrib-0:0) as a '
                 'contribution; prepared optional packs list only GenericStructure parents (prepare-optional-content.py checks '
                 'the children for collisions only). The generated tier resolves a child through its installed parent\'s recipe.'),
            dict(id='RESOLVE-F04', finding='No explicit alias is reviewed. V1 is a strict subset of V2 by explicit ID (V2 adds '
                 f'{len(v2_only)}). {len(extra_only)} PluginsExtra IDs are absent from V2; some share a plugin and ordinal with a '
                 'different V2 ID, which is no evidence of an equal definition. Under D1 they are omitted unless a pack registers '
                 'them, and the index still names them.'),
            dict(id='RESOLVE-F05', finding='{556E9EC4-5751-43DA-8F08-A1484E233811} (0.4 sample, 2 rail-side structures) is in no '
                 'suite: the report names it "unknown plugin" with the ID.'),
            dict(id='RESOLVE-F06', finding='A station listener\'s population (StructureContribution+PopulationReferenceImpl) '
                 'holds a structure contribution ID outside the Contribution references. In every sample it equals a '
                 'contribution reference; it is resolved in the same tiers (no bell) and follows its structure (IMPORT-F08).')],
        index=dict(path='src/FreeTrain.Online.Persistence/Legacy/legacy-identity-index.json',
                   sha256=sha(index_text.encode('utf-8')), bytes=len(index_text.encode('utf-8')),
                   plugins=sum(len(s['plugins']) for s in suites.values()),
                   ids=len(set().union(*(s['ids'] for s in suites.values()))),
                   generators=len(set().union(*(s['generators'] for s in suites.values())))),
        samples=samples)
    return index_text, record, notes


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--v1-root', help='the V1 AdditionalPluginSet directory (read, never written)')
    parser.add_argument('--source-root', help='ExAV archive Git repository, to re-read the generator line')
    args = parser.parse_args()
    index_text, record, notes = build(args)
    for note in notes:
        print(note)
    if args.check:
        require(INDEX.read_text(encoding='utf-8') == index_text, 'Identity index drift')
        require(read(RECORD) == record, 'Resolution record drift')
    else:
        INDEX.write_text(index_text, encoding='utf-8')
        RECORD.write_text(dump(record), encoding='utf-8')
    print(json.dumps(dict(index=record['index'], samples={s['label']: s['baseOnly'] for s in record['samples']}),
                     ensure_ascii=False))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, parity_nrbf.RecordError) as error:
        sys.exit(f'error: {error}')
