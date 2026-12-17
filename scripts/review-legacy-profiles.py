#!/usr/bin/env python3
"""P10-03 profile table: layout variants, enum declarations and root-level types.

The production importer (src/FreeTrain.Online.Persistence/Legacy) identifies an ExAV save's
profile from the FreeTrain.Core version plus layout signatures, lifts every class to the
stable 2.1.1.12 layout with explicit adapters, and types SoapFormatter text from declared
member types. This script writes the data it needs:

- the class layouts of every in-scope profile, measured from the real samples (0.4, 0.6.2 and
  the owner's two 2.1.1.12 saves), grouped into variants. Member class names that differ
  between samples (NRBF records the first instance's runtime type) become '*'. Four stable
  layouts no sample holds (ThinPlatform and its stair and passageway outlooks, and the
  development SearchPlan, P10-07a) are derived from the 0.4 layout and the pinned source, and
  labelled source-derived;
- the declarations of every enum those layouts use, read from the pinned ExAV source, so
  SOAP member names (TARGET, trend) map to their values;
- the root-level types: the World members' instance types and the eight types ExAV stores in
  World.otherObjects (proved complete over the pinned tree).

Every difference between a profile's variant and the stable variant must carry a reviewed
adapter rule below; the C# LegacyLayoutAdapters mirror these rules and a test compares them.

Outputs: the runtime table src/FreeTrain.Online.Persistence/Legacy/legacy-profiles.json
(embedded in the Persistence assembly) and the review record
doc/parity/legacy-import-profiles.json. The untracked 0.4 and 0.6.2 samples are re-measured
when present; otherwise their layouts are taken from the committed table and the check says
so. Source pins are verified with --source-root (the ExAV archive).
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import sys

import parity_nrbf

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = ROOT / 'src/FreeTrain.Online.Persistence/Legacy/legacy-profiles.json'
RECORD = ROOT / 'doc/parity/legacy-import-profiles.json'
REVISION = '883cf7d81cf49db25ff38cd3a25d0f140afe31a0'
SUBTREE = 'trunk'
_spec = importlib.util.spec_from_file_location('legacy_import_review', Path(__file__).with_name('review-legacy-import.py'))
_review = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_review)
KNOWN_SAMPLES = _review.KNOWN_SAMPLES

STABLE = 'exav-2.1.1.12'
# Profile → (FreeTrain.Core version rule, sample labels that measure it). D6 scope.
PROFILES = {
    'exav-0.4': ('0.4.*', ('exav-0.4',)),
    'exav-0.6': ('0.6.*', ('exav-0.6.2',)),
    STABLE: ('2.1.1.12', ('exav-2.1.1.12', 'exav-2.1.1.12-buildings')),
}
STABLE_EVIDENCE = 'FreeTrain.Core 2.1.1.12, StockMarket 0.5.3942.32433, Bank 1.0.3942.32433 (owner baseline; plugin builds are not a profile key)'

# NRBF BinaryTypeEnumeration → member kind. Class and SystemClass are one kind: NRBF takes a
# member's class from the first instance written, which may be a system or a library class.
KINDS = {0: 'p', 1: 'string', 2: 'object', 3: 'class', 4: 'class', 5: 'object[]', 6: 'string[]', 7: 'p[]'}

# Reviewed adapter rules: every difference between a variant of an in-scope profile and the
# stable variant. Stable ExAV declares none of these fields [OptionalField] except the two
# passagewayRailType fields, yet null-guards them (Station.speciallisteners, Train.
# boughtThisTrain) and repairs the accounting arrays: a missing member loads as its CLR default
# and an extra member is ignored. The adapters reproduce that load, member by member.
#   default: the CLR default (null, 0, false, enum 0); repair: the [OnDeserialized] repair;
#   drop: an older member stable no longer has; widen: a primitive widened as reflection does.
ADAPTER_RULES = {
    'freetrain.finance.stock.Economy': [
        ('repeatHandlerMajorUpdateEvent', 'default'), ('repeatHandlerMinorUpdateEvent', 'default')],
    'freetrain.world.World+StationCollection': [('OnStationConstruction', 'drop')],
    'freetrain.world.accounting.TransactionHistory': [
        ('yesterday', 'repair'), ('lastmonth', 'repair'), ('lastyear', 'repair'), ('dayAgo', 'repair'), ('monthAgo', 'repair')],
    'freetrain.world.accounting.TransactionHistory+Recorder': [
        ('_yesterdayTotal', 'default'), ('_lastmonthTotal', 'default'), ('_lastyearTotal', 'default'),
        ('_dayAgoTotal', 'repair'), ('_monthAgoTotal', 'repair')],
    'freetrain.world.rail.FatPlatform': [('Platform+repeatHandler', 'default')],
    'freetrain.world.rail.Station': [
        ('repeatHandler1', 'default'), ('repeatHandler24', 'default'), ('repeatHandler1just', 'default'),
        ('repeatHandler24just', 'default'), ('speciallisteners', 'default'), ('OnStationChanged', 'drop')],
    'freetrain.world.rail.ThinPlatform': [('Platform+repeatHandler', 'default')],
    'freetrain.world.rail.ThinPlatform+PassagewayPlatform': [('passagewayRailType', 'default')],
    'freetrain.world.rail.ThinPlatform+StairPlatform': [('passagewayRailType', 'default')],
    'freetrain.world.rail.Train': [('boughtThisTrain', 'default')],
    # ExAV drops lastweek and defaults lastweekperday (a log-scaled daily figure, not the same
    # quantity); it is recomputed at the next weekly update.
    'freetrain.world.rail.TransportLog': [('lastweek', 'drop'), ('lastweekperday', 'default')],
    'freetrain.world.structs.StationListenerImpl': [('XYSize', 'default'), ('ZSize', 'default')],
    'freetrain.world.terrain.MountainVoxel': [('treePrice', 'widen')],
    # P10-07a (FIXTURE-F03): the 0.4 city writes finalPrice as Int32; stable declares long.
    'freetrain.world.development.SearchPlan': [('finalPrice', 'widen')],
}

# Stable layouts no sample holds, derived from the 0.4 layout and the pinned source.
SOURCE_DERIVED = {
    # Platform declares repeatHandler between _host and nodes (Platform.cs 50–58); FatPlatform's
    # stable sample layout places the inherited slot there.
    'freetrain.world.rail.ThinPlatform': dict(
        after='Platform+_host', member=['Platform+repeatHandler', 'class', '*'],
        source='core/world/rail/Platform.cs', anchor='private ClockHandler repeatHandler=null;'),
    'freetrain.world.rail.ThinPlatform+StairPlatform': dict(
        after='upward', member=['passagewayRailType', 'class', 'freetrain.world.rail.ThinPlatform+PassagewayRailType'],
        source='core/world/rail/ThinPlatform.cs', anchor='public PassagewayRailType passagewayRailType = PassagewayRailType.pwrtConcrete;'),
    'freetrain.world.rail.ThinPlatform+PassagewayPlatform': dict(
        after='hasBridge', member=['passagewayRailType', 'class', 'freetrain.world.rail.ThinPlatform+PassagewayRailType'],
        source='core/world/rail/ThinPlatform.cs', anchor='public PassagewayRailType passagewayRailType = PassagewayRailType.pwrtConcrete;'),
    # P10-07a (FIXTURE-F03): no stable sample holds a development search plan; the pinned stable
    # source declares finalPrice as long (Int64 in NRBF), where the 0.4 city wrote Int32.
    'freetrain.world.development.SearchPlan': dict(
        replace=['finalPrice', 'p', 9],
        source='core/world/development/DevelopmentAlgorithm.cs', anchor='private long finalPrice;'),
}

# CLR enum name → (pinned source file, declared simple name).
ENUMS = {
    'freetrain.finance.stock.EffectedField': ('plugins/jp.co.tripod.chiname.financial.stockmarket/EconomicalEvent.cs', 'EffectedField'),
    'freetrain.finance.stock.RandTableType': ('plugins/jp.co.tripod.chiname.financial.stockmarket/EconomicalEvent.cs', 'RandTableType'),
    'freetrain.finance.stock.TargetType': ('plugins/jp.co.tripod.chiname.financial.stockmarket/EconomicalEvent.cs', 'TargetType'),
    'freetrain.views.NightSpriteMode': ('core/views/GlobalViewOptions.cs', 'NightSpriteMode'),
    'freetrain.world.development.SearchPlan+Phase': ('core/world/development/DevelopmentAlgorithm.cs', 'Phase'),
    'freetrain.world.land.creek.eikichiya.Dir': ('plugins/org.kohsuke.freetrain.land.creek.eikichiya/src/CreekBuilder.cs', 'Dir'),
    'freetrain.world.rail.JunctionRoute': ('core/world/rail/TrainController.cs', 'JunctionRoute'),
    'freetrain.world.rail.ThinPlatform+PassagewayRailType': ('core/world/rail/ThinPlatform.cs', 'PassagewayRailType'),
    'freetrain.world.rail.Train+State': ('core/world/rail/Train.cs', 'State'),
    'freetrain.world.rail.tattc.StationAction': ('plugins/org.kohsuke.freetrain.tc.tat/src/AdvancedStationHandler.cs', 'StationAction'),
    'freetrain.world.road.MajorRoadType': ('core/world/road/RoadStyle.cs', 'MajorRoadType'),
    'freetrain.world.road.SidewalkType': ('core/world/road/RoadStyle.cs', 'SidewalkType'),
    'freetrain.world.structs.ConstructionSite+VoxelImpl+Ground': ('core/world/structs/ConstructionSite.cs', 'Ground'),
    'freetrain.world.structs.ConstructionSite+VoxelImpl+State': ('core/world/structs/ConstructionSite.cs', 'State'),
}
UNDERLYING = {None: 8, 'int': 8, 'byte': 2, 'sbyte': 10, 'short': 7, 'ushort': 14, 'uint': 15, 'long': 9, 'ulong': 16}

# Every value ExAV stores in World.otherObjects, by the source file that stores it. The set of
# files with a live otherObjects mention is proved equal to these plus World.cs (the field).
OTHER_OBJECTS = {
    'core/world/accounting/AccountGenre.cs': ['freetrain.world.accounting.TransactionHistory'],
    'core/world/development/LandValue.cs': ['freetrain.world.development.LandValue'],
    'core/world/rail/SpeedLimit.cs': ['freetrain.world.rail.SpeedLimit'],
    'core/world/subsidiaries/SubsidiaryMarket.cs': ['freetrain.world.subsidiaries.SubsidiaryMarket'],
    'plugins/jp.co.tripod.chiname.financial.bank/BankModule.cs': ['freetrain.views.bank.BankModule'],
    'plugins/jp.co.tripod.chiname.financial.stockmarket/Economy.cs': ['freetrain.finance.stock.Economy', 'freetrain.finance.stock.RandomEx'],
    'plugins/jp.co.tripod.chiname.financial.stockmarket/StockCompanyModule.cs': ['freetrain.finance.stock.StockCompanyModule'],
}
OTHER_OBJECT_KEYS = ['freetrain.framework.plugin.Contribution+ReferenceImpl', 'string']
# ISerializable types whose member list varies per instance: one target/method pair per entry of
# a multicast delegate. Matched by pattern, never by a fixed layout.
VARIABLE_LAYOUTS = {
    'System.DelegateSerializationHolder': dict(
        fixed=[['Delegate', 'class', 'System.DelegateSerializationHolder+DelegateEntry']],
        repeated=[['target{i}', 'class', '*'], ['method{i}', 'class', 'System.Reflection.MemberInfoSerializationHolder']]),
}
WORLD_TYPE = 'freetrain.world.World'
BGM_ELEMENT = 'freetrain.contributions.sound.BGMContribution'


def require(value, message):
    if not value:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def dump(value):
    """Indented JSON with every list of scalars (a layout member, an enum member) on one line."""
    text = json.dumps(value, ensure_ascii=False, indent=1)
    flat = re.sub(r'\[\s*((?:(?:"(?:[^"\\]|\\.)*"|-?\d+|true|false|null)\s*,\s*)*(?:"(?:[^"\\]|\\.)*"|-?\d+|true|false|null))\s*\]',
                  lambda m: '[' + re.sub(r'\s*,\s*(?=(?:[^"]*"[^"]*")*[^"]*$)', ', ', m.group(1)) + ']', text)
    require(json.loads(flat) == value, 'compact JSON changed the value')
    return flat + '\n'


# ---------------------------------------------------------------- layouts


def member(name, kind, extra, libraries):
    category = KINDS[kind]
    if category in ('p', 'p[]'):
        return [name, category, extra]
    if category == 'class':
        return [name, category, extra if isinstance(extra, str) else extra['name']]
    return [name, category]


def key(members):
    """A variant's identity: names, kinds and primitive types, never member class names."""
    return tuple((m[0], m[1], m[2] if m[1] in ('p', 'p[]') else None) for m in members)


def merge_members(a, b):
    require(key(a) == key(b), 'merge of different variants')
    return [x if x == y else x[:2] + ['*'] for x, y in zip(a, b)]


def sample_layouts(streams):
    """Type → (assembly simple name, members) over both graphs of one sample."""
    found = {}
    for stream in streams:
        libraries = stream['libraries']
        for meta in stream['metadata'].values():
            assembly = libraries[meta['libraryId']].split(',')[0] if meta.get('libraryId') is not None else None
            members = [member(n, t, e, libraries) for n, t, e in zip(meta['names'], meta['types'], meta['extras'])]
            name = meta['name']
            if name in VARIABLE_LAYOUTS:
                require(fits_variable(VARIABLE_LAYOUTS[name], members), 'variable layout outside its pattern: ' + name)
                continue
            if name in found:
                require(found[name][0] == assembly, 'assembly differs for ' + name)
                members = merge_members(found[name][1], members)
            found[name] = (assembly, members)
    return found


def fits_variable(pattern, members):
    fixed, repeated = pattern['fixed'], pattern['repeated']
    rest = len(members) - len(fixed)
    if rest < len(repeated) or rest % len(repeated) or [m[:2] for m in members[:len(fixed)]] != [m[:2] for m in fixed]:
        return False
    return all(members[len(fixed) + i * len(repeated) + j][:2] == [r[0].format(i=i), r[1]]
               for i in range(rest // len(repeated)) for j, r in enumerate(repeated))


def node_type(node):
    return node.get('type') if node['kind'] == 'class' else node['kind']


def world_members(streams):
    """World member name → instance types (class name, 'array' or 'string')."""
    world = streams[1]
    root = world['nodes'][world['rootId']]
    require(root.get('type') == WORLD_TYPE, 'World root type')
    result = {}
    for m in root['members']:
        value = m['value']
        types = result.setdefault(m['name'], set())
        if isinstance(value, dict) and 'ref' in value:
            types.add(node_type(world['nodes'][value['ref']]))
        else:
            require(not isinstance(value, dict), 'unexpected World member value')
            types.add('primitive' if value is not None else 'null')
    return result


def other_objects(streams):
    world = streams[1]
    nodes = world['nodes']
    root = nodes[world['rootId']]
    table = nodes[next(m['value']['ref'] for m in root['members'] if m['name'] == 'otherObjects')]
    keys, values = set(), set()
    for m in table['members']:
        if m['name'] in ('Keys', 'Values'):
            array = nodes[m['value']['ref']]
            for v in array['values'].values():
                (keys if m['name'] == 'Keys' else values).add(node_type(nodes[v['ref']]))
    return keys, values


def measure(raw):
    streams = parity_nrbf.Reader(raw).streams()
    bgm = streams[0]['nodes'][streams[0]['rootId']]
    require(bgm['kind'] == 'array' and bgm['additional']['name'] == BGM_ELEMENT and bgm['lengths'] == [1], 'BGM root shape')
    core = next(n for n in streams[1]['libraries'].values() if n.split(',')[0] == 'FreeTrain.Core')
    return dict(layouts=sample_layouts(streams), worldMembers=world_members(streams), otherObjects=other_objects(streams),
                coreVersion=core.split('Version=')[1].split(',')[0])


def combine(per_profile):
    """Type → {assembly, variants}: one variant per distinct layout, with its profiles."""
    types = {}
    for profile in PROFILES:
        for name, (assembly, members) in per_profile[profile].items():
            entry = types.setdefault(name, dict(assembly=assembly, variants=[]))
            require(entry['assembly'] == assembly, 'assembly differs across profiles for ' + name)
            for variant in entry['variants']:
                if key(variant['members']) == key(members) and variant['evidence'] == 'sample':
                    variant['profiles'].append(profile)
                    variant['members'] = merge_members(variant['members'], members)
                    break
            else:
                entry['variants'].append(dict(profiles=[profile], evidence='sample', members=members))
    for name, rule in SOURCE_DERIVED.items():
        entry = types.get(name)
        require(entry is not None, 'source-derived layout lacks its 0.4 base: ' + name)
        require(not any(STABLE in v['profiles'] for v in entry['variants']), 'stable sample now holds ' + name)
        base = next(v for v in entry['variants'] if 'exav-0.4' in v['profiles'])
        names = [m[0] for m in base['members']]
        members = [list(m) for m in base['members']]
        if 'replace' in rule:
            # A member the stable source declares with another primitive type (a widening).
            require(rule['replace'][0] in names, 'source-derived replaced member missing: ' + name)
            members[names.index(rule['replace'][0])] = list(rule['replace'])
        else:
            require(rule['after'] in names, 'source-derived anchor member missing: ' + name)
            members.insert(names.index(rule['after']) + 1, list(rule['member']))
        entry['variants'].append(dict(profiles=[STABLE], evidence='source-derived', members=members))
    return {n: types[n] for n in sorted(types)}


def differences(old, new):
    """Reviewed-rule form of old → new: added and dropped names (ordinal duplicates) and widened."""
    def counted(members):
        seen, out = {}, []
        for m in members:
            seen[m[0]] = seen.get(m[0], 0) + 1
            out.append(((m[0], seen[m[0]]), m))
        return out
    a, b = dict(counted(old)), dict(counted(new))
    rules = []
    for slot, m in counted(old):
        if slot not in b:
            rules.append((m[0], 'drop'))
        elif m[1] != b[slot][1] or (m[1] in ('p', 'p[]') and m[2] != b[slot][2]):
            require(m[1] == 'p' and b[slot][1] == 'p' and (m[2], b[slot][2]) in WIDENINGS, f'unreviewed kind change {m[0]}')
            rules.append((m[0], 'widen'))
    for slot, m in counted(new):
        if slot not in a:
            rules.append((m[0], 'added'))
    return rules


# NRBF primitive widenings reflection's SetValue performs (Int32 → Int64 for treePrice).
WIDENINGS = {(8, 9)}


def review_variants(layouts):
    reviewed, used = [], set()
    for name, entry in layouts.items():
        stable = [v for v in entry['variants'] if STABLE in v['profiles']]
        require(len(stable) <= 1, 'two stable variants: ' + name)
        for variant in entry['variants']:
            if not stable or variant is stable[0]:
                continue
            found = differences(variant['members'], stable[0]['members'])
            rules = ADAPTER_RULES.get(name)
            require(rules is not None, f'Unreviewed layout difference: {name} {found}')
            expected = sorted((m, 'drop' if k == 'drop' else 'widen' if k == 'widen' else 'added') for m, k in rules)
            require(sorted(found) == expected, f'Adapter rule drift for {name}: {sorted(found)} != {expected}')
            used.add(name)
            reviewed.append(dict(type=name, fromProfiles=variant['profiles'], toEvidence=stable[0]['evidence'],
                                 rules=[dict(member=m, rule=k) for m, k in rules]))
    require(used == set(ADAPTER_RULES), f'Adapter rules without a variant: {sorted(set(ADAPTER_RULES) - used)}')
    return reviewed


# ---------------------------------------------------------------- source


def strip_comments(text):
    text = re.sub(r'/\*.*?\*/', lambda m: re.sub(r'[^\n]', ' ', m.group(0)), text, flags=re.S)
    return '\n'.join(line.split('//', 1)[0] for line in text.split('\n'))


def parse_enum(text, simple):
    code = strip_comments(text)
    found = list(re.finditer(r'\benum\s+' + re.escape(simple) + r'\s*(?::\s*(\w+))?\s*\{([^}]*)\}', code))
    require(len(found) == 1, f'enum {simple}: {len(found)} live declarations')
    match = found[0]
    prefix = code[:match.start()].rstrip()
    flags = bool(re.search(r'\[\s*(System\.)?Flags(Attribute)?\s*\]\s*(?:\w+\s*)*$', prefix))
    members, value = [], -1
    for part in match.group(2).split(','):
        part = part.strip()
        if not part:
            continue
        m = re.fullmatch(r'(\w+)\s*(?:=\s*(-?\d+))?', part)
        require(m is not None, f'enum {simple}: unparsed member {part!r}')
        value = int(m.group(2)) if m.group(2) is not None else value + 1
        members.append([m.group(1), value])
    require(match.group(1) in UNDERLYING, f'enum {simple}: underlying {match.group(1)}')
    # Comment stripping keeps every newline, so line numbers in code are those of the text.
    start = code[:match.start()].count('\n') + 1
    end = code[:match.end()].count('\n') + 1
    return dict(underlying=UNDERLYING[match.group(1)], flags=flags, members=members, lines=[start, end])


def load_tree(source_root):
    spec = importlib.util.spec_from_file_location('inventory_parity', Path(__file__).with_name('inventory-parity.py'))
    inventory = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(inventory)
    tree = inventory.Tree(source_root, REVISION, SUBTREE)
    require(tree.revision == REVISION, 'Archive revision mismatch')
    return tree


def source_pins(tree):
    enums = {}
    for name, (path, simple) in sorted(ENUMS.items()):
        text = tree.text(path)[0]
        parsed = parse_enum(text, simple)
        start, end = parsed.pop('lines')
        excerpt = '\n'.join(text.split('\n')[start - 1:end]).encode('utf-8')
        enums[name] = dict(path=path, lines=[start, end], sha256=sha(tree.read(path)), excerptSha256=sha(excerpt), **parsed)
    live = {p for p in tree.entries if p.endswith('.cs') and re.search(r'\botherObjects\b', strip_comments(tree.text(p)[0]))}
    require(live == set(OTHER_OBJECTS) | {'core/world/World.cs'}, f'otherObjects writer set drift: {sorted(live)}')
    others = [dict(path=p, sha256=sha(tree.read(p)), types=t) for p, t in sorted(OTHER_OBJECTS.items())]
    derived = {}
    for name, rule in sorted(SOURCE_DERIVED.items()):
        text = tree.text(rule['source'])[0]
        require(rule['anchor'] in text, 'source-derived anchor missing: ' + name)
        derived[name] = dict(path=rule['source'], sha256=sha(tree.read(rule['source'])), anchor=rule['anchor'])
    return dict(enums=enums, otherObjects=others, sourceDerived=derived)


# ---------------------------------------------------------------- tables


def from_runtime(runtime, profile):
    """A profile's measured layouts as the committed table holds them (sample absent)."""
    found = {}
    for name, entry in runtime['layouts'].items():
        for variant in entry['variants']:
            if profile in variant['profiles'] and variant['evidence'] == 'sample':
                found[name] = (entry['assembly'], variant['members'])
    return found


def build(args):
    runtime_old = json.loads(RUNTIME.read_text(encoding='utf-8')) if RUNTIME.exists() else None
    record_old = json.loads(RECORD.read_text(encoding='utf-8')) if RECORD.exists() else None
    samples = {label: (sha_, path) for sha_, (label, path) in KNOWN_SAMPLES.items()}
    per_profile, world, keys, values, measured, notes = {}, {}, set(), set(), {}, []
    for profile, (rule, labels) in PROFILES.items():
        present = [(label, *samples[label]) for label in labels if (ROOT / samples[label][1]).is_file()]
        if len(present) != len(labels):
            require(runtime_old is not None and record_old is not None, 'no committed table for absent sample of ' + profile)
            notes.append(f'skipped: {profile} sample absent; its layouts come from the committed table')
            per_profile[profile] = from_runtime(runtime_old, profile)
            previous = next(p for p in record_old['profiles'] if p['id'] == profile)
            measured[profile] = previous['samples']
            for m, types in runtime_old['rootTypes']['worldMembers'].items():
                world.setdefault(m, set()).update(types)
            continue
        layouts, rows = {}, []
        for label, sha_, path in present:
            raw = (ROOT / path).read_bytes()
            require(sha(raw) == sha_, f'Sample at {path} is not the reviewed {label} sample')
            m = measure(raw)
            require(version_matches(rule, m['coreVersion']), f'{label}: core {m["coreVersion"]} is not {rule}')
            for name, (assembly, members) in m['layouts'].items():
                if name in layouts:
                    require(layouts[name][0] == assembly, 'assembly differs for ' + name)
                    members = merge_members(layouts[name][1], members)
                layouts[name] = (assembly, members)
            for k, v in m['worldMembers'].items():
                world.setdefault(k, set()).update(v)
            keys |= m['otherObjects'][0]
            values |= m['otherObjects'][1]
            rows.append(dict(label=label, sampleSha256=sha_, coreVersion=m['coreVersion']))
        per_profile[profile] = layouts
        measured[profile] = rows
    layouts = combine(per_profile)
    variants = review_variants(layouts)
    allowed_values = sorted(t for types in OTHER_OBJECTS.values() for t in types)
    require(values <= set(allowed_values), f'otherObjects value outside the source set: {sorted(values - set(allowed_values))}')
    require(keys <= set(OTHER_OBJECT_KEYS), f'otherObjects key type: {sorted(keys)}')
    if args.source_root:
        pins = source_pins(load_tree(args.source_root))
    else:
        require(record_old is not None, 'no committed source pins; run with --source-root')
        pins = record_old['sourcePins']
        notes.append('skipped: source pins not re-read (no --source-root)')
    enum_types = sorted(n for n, e in layouts.items() if any(v['members'] and [m[0] for m in v['members']] == ['value__'] for v in e['variants']))
    referenced = {m[2] for e in layouts.values() for v in e['variants'] for m in v['members'] if m[1] == 'class'} & set(ENUMS)
    require(set(enum_types) | referenced == set(ENUMS), f'enum table drift: {sorted(set(enum_types) ^ set(ENUMS))}')
    require(set(pins['enums']) == set(ENUMS), 'enum pins drift')
    for name in enum_types:
        variant = layouts[name]['variants'][0]['members'][0]
        require(variant[2] == pins['enums'][name]['underlying'], 'enum underlying type differs from the sample: ' + name)
    runtime = dict(
        schemaVersion=1, slice='P10-03', generatedBy='scripts/review-legacy-profiles.py', sourceRevision=REVISION,
        profiles=[dict(id=p, core=r) for p, (r, _) in PROFILES.items()], stable=STABLE,
        layouts=layouts, variableLayouts=VARIABLE_LAYOUTS,
        enums={n: dict(underlying=e['underlying'], flags=e['flags'], members=e['members']) for n, e in sorted(pins['enums'].items())},
        rootTypes=dict(world=WORLD_TYPE, bgmElement=BGM_ELEMENT,
                       worldMembers={k: sorted(v) for k, v in sorted(world.items())},
                       otherObjectsKeys=OTHER_OBJECT_KEYS, otherObjectsValues=allowed_values),
        adapterRules={n: [dict(member=m, rule=k) for m, k in r] for n, r in sorted(ADAPTER_RULES.items())})
    runtime_text = dump(runtime)
    record = dict(
        schemaVersion=1, slice='P10-03', reviewedOn='2026-12-16',
        status='profile detection and layout adapters; no typed mapping, resolution or import flow yet',
        runtimeTable=dict(path=str(RUNTIME.relative_to(ROOT)), sha256=sha(runtime_text.encode('utf-8'))),
        profiles=[dict(id=p, core=r, samples=measured[p],
                       types=sum(any(p in v['profiles'] for v in e['variants']) for e in layouts.values()),
                       signatureTypes=sorted(v['type'] for v in variants if p in v['fromProfiles']),
                       **({'evidence': STABLE_EVIDENCE} if p == STABLE else {}))
                  for p, (r, _) in PROFILES.items()],
        typeCount=len(layouts), variantTypes=sum(len(e['variants']) > 1 for e in layouts.values()),
        adapters=variants, sourcePins=pins)
    return runtime_text, record, notes


def version_matches(rule, version):
    return version.startswith(rule[:-1]) if rule.endswith('*') else version == rule


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--source-root', help='ExAV archive Git repository, to re-read the source pins')
    args = parser.parse_args()
    runtime_text, record, notes = build(args)
    for note in notes:
        print(note)
    if args.check:
        require(RUNTIME.read_text(encoding='utf-8') == runtime_text, 'Runtime profile table drift')
        require(json.loads(RECORD.read_text(encoding='utf-8')) == record, 'Profile record drift')
    else:
        RUNTIME.write_text(runtime_text, encoding='utf-8')
        RECORD.write_text(dump(record), encoding='utf-8')
    print(json.dumps(dict(types=record['typeCount'], variantTypes=record['variantTypes'], adapters=len(record['adapters']),
                          enums=len(record['sourcePins']['enums']))))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, parity_nrbf.RecordError) as error:
        sys.exit(f'error: {error}')
