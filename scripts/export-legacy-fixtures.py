#!/usr/bin/env python3
"""P10-07a: synthetic stable ExAV saves (OWNER-IMPORT-D7 tier 2), exported from a port world.

Test-only. Each fixture is a committed spec (tests/fixtures/legacy-synthetic/<id>.spec.json) that
names the objects of a port world in ExAV family terms: a signal at a location with its bundled
contribution, a road, a TAT controller, a stadium, a missing-plugin train... The exporter places
them in the object graph of the owner's real ExAV 2.1.1.12 save (exav-2.1.1.12.ftgd, the "base")
and writes the result as a stable-layout `.ftgd` the way the CLR's BinaryFormatter writes it
(scripts/parity_nrbf_graph.py over the P10-02a codec). The C# importer (P10-03 to P10-07) reads
each fixture back; LegacySyntheticFixtureTests requires every spec object in the imported model and
plan, and the EN/JA report to equal its golden text.

Evidence, recorded per class in doc/parity/legacy-import-fixtures.json:
- **stable-sample**: the layout of a class in one of the owner's 2.1.1.12 saves;
- **0.4-sample**: a class only the 0.4 city holds, with its 0.4 layout (no reviewed 0.4 → stable
  difference applies to these classes; the 14 that differ all appear in the stable samples) and
  its plugin assembly renamed to the stable build. Taken from the committed
  tests/fixtures/legacy-synthetic/layouts-exav-0.4.json, checked against the 0.4 sample when present;
- **source-derived**: a class no sample holds; its members follow the pinned ExAV source
  (scripts/parity_exav_fields.py, checked with --source-root) in BinaryFormatter order.

Limits, recorded with every fixture: source-derived layouts follow source declaration order, which
the CLR's reflection order matched for every sample-measured type checked; plugin assembly versions
are synthetic (stable `major.minor` from the pinned AssemblyInfo, build stamp of the stable
samples' plugins), and the importer never keys on them; Hashtable order is emulated (.NET 2.0
bucket order) and identity-keyed tables are not extended. The fixtures are labelled controlled
evidence and do not close STRETCH-STABLE-SAVES.

Gates (--check): every real binary sample re-serializes from its object graph byte for byte; each
fixture regenerates to its committed bytes; the record matches.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

import parity_nrbf_writer as codec
import parity_nrbf_graph as graph
from parity_nrbf_graph import (ArrayNode, Boxed, ClassNode, GraphError, Layout, StrNode, PRIMITIVE, STRING, OBJECT,
                               SYSTEM_CLASS, CLASS, PRIMITIVE_ARRAY)

ROOT = Path(__file__).resolve().parents[1]
FIXTURES = ROOT / 'tests/fixtures/legacy-synthetic'
LAYOUTS_04 = FIXTURES / 'layouts-exav-0.4.json'
RECORD = ROOT / 'doc/parity/legacy-import-fixtures.json'
BASE = 'tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd'
BUILDINGS = 'tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd'
SPECS = ('exav-2.1.1.12-synthetic-port', 'exav-2.1.1.12-synthetic-missing')

_spec = importlib.util.spec_from_file_location('legacy_import_review', Path(__file__).with_name('review-legacy-import.py'))
_review = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_review)
KNOWN_SAMPLES = _review.KNOWN_SAMPLES
SAMPLE_04 = next((sha, path) for sha, (label, path) in KNOWN_SAMPLES.items() if label == 'exav-0.4')


def require(value, message):
    if not value:
        raise ValueError(message)


def sha256(raw):
    return hashlib.sha256(raw).hexdigest()


# ------------------------------------------------------------------------------------------ assemblies

NEUTRAL = ', Culture=neutral, PublicKeyToken=null'
CORE = 'FreeTrain.Core, Version=2.1.1.12' + NEUTRAL
# The stable samples' `x.y.*` plugins (Bank 1.0.3942.32433, StockMarket 0.5.3942.32433) share one
# build stamp. A synthetic stable plugin takes its pinned AssemblyVersion's major.minor with that
# stamp, a fixed version as declared, or 0.0.0.0 without AssemblyInfo (as FreeTrain.ContribEx in the
# buildings sample). Pinned: trunk/plugins/<dir>/*.csproj AssemblyName and AssemblyInfo.cs.
STABLE_STAMP = '3942.32433'
PLUGIN_VERSIONS = {
    'FreeTrain.RailSignal': ('org.kohsuke.freetrain.rail.signal', '1.0.*'),
    'FreeTrain.ElectricPole': ('org.kohsuke.freetrain.rail.electricPole', '1.0.*'),
    'FreeTrain.TATTrainController': ('org.kohsuke.freetrain.tc.tat', '2.0.*'),
    'FreeTrain.ManualTrainController': ('org.kohsuke.freetrain.tc.manual', '1.0.*'),
    'FreeTrain.Creek.Eikichiya': ('org.kohsuke.freetrain.land.creek.eikichiya', '1.0.*'),
    'FreeTrain.Forest': ('org.kohsuke.freetrain.land.forest', '1.0.*'),
    'FreeTrain.RiceField': ('org.kohsuke.freetrain.land.ricefield', '1.0.*'),
    'FreeTrain.VinylHouse': ('org.kohsuke.freetrain.land.477', '1.0.*'),
    'FreeTrain.SoccerStadium': ('org.kohsuke.freetrain.soccerStadium', '1.0.*'),
    'FreeTrain.Terrace': ('org.kohsuke.freetrain.terrain.terrace', '1.0.*'),
    'FreeTrain.TrainGarage': ('org.kohsuke.freetrain.rail.garage', '1.0.*'),
    'HalfVoxelStructure': ('jp.co.tripod.chiname.lib.halfvoxel', '0.5.*'),
    'DummyCars': ('jp.co.tripod.chiname.lib/src/DummyCars', '0.5.*'),
    'RoadAccessory': ('jp.co.tripod.chiname.lib/src/RoadAccessory', '0.5.*'),
    'Bank': ('jp.co.tripod.chiname.financial.bank', '1.0.*'),
    'StockMarket': ('jp.co.tripod.chiname.financial.stockmarket', '0.5.*'),
}
MSCORLIB = 'mscorlib, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089'
CLOCK_HANDLER_TYPE = ('freetrain.world.ClockHandler', CORE)
EVENT_HANDLER_TYPE = ('System.EventHandler', MSCORLIB)
SYSTEM_DRAWING = 'System.Drawing, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a'
# A deliberately unknown plugin assembly for the unknown-code-type case (labelled synthetic).
UNKNOWN_ASSEMBLY = 'Synthetic.UnportedPlugin, Version=0.0.0.0' + NEUTRAL


def stable_assembly(name):
    simple = name.split(',')[0]
    if simple == 'FreeTrain.Core':
        return CORE
    if simple == 'System.Drawing':
        return SYSTEM_DRAWING
    require(simple in PLUGIN_VERSIONS, f'no stable version for assembly {simple}')
    version = PLUGIN_VERSIONS[simple][1]
    version = version.replace('*', STABLE_STAMP) if version.endswith('*') else version
    return f'{simple}, Version={version}{NEUTRAL}'


# ------------------------------------------------------------------------------------------ layouts

def layout_json(layout):
    return dict(name=layout.name, assembly=layout.assembly, members=layout.members, types=layout.types,
                extras=[list(e) if isinstance(e, tuple) else e for e in layout.extras],
                declared=[None if d is None else [d[0], list(d[1]) if isinstance(d[1], tuple) else d[1]] for d in layout.declared])


def layout_from_json(entry, translate=None):
    t = translate or (lambda a: a)

    def extra(kind, e):
        return (e[0], t(e[1])) if kind == CLASS else e
    return Layout(entry['name'], t(entry['assembly']) if entry['assembly'] else None, entry['members'], entry['types'],
                  [extra(k, e) for k, e in zip(entry['types'], entry['extras'])],
                  [None if d is None else (d[0], extra(d[0], d[1])) for d in entry['declared']])


def extract_04_layouts(graphs, stable_names):
    """The first-instance layout of every World-graph class only the 0.4 sample holds."""
    found = {}
    for node in graphs[1].nodes():
        if isinstance(node, ClassNode) and node.name not in stable_names and node.name not in found:
            found[node.name] = layout_json(node.layout)
    return [found[n] for n in sorted(found)]


# Source-derived classes (no sample holds them). Members in BinaryFormatter order from the pinned
# source (scripts/parity_exav_fields.py; --source-root checks names and order). Each member is
# (name, binary type, extra, declared) with declared the field's declared type for null values.
def P(kind):
    return (PRIMITIVE, kind, None)


def S():
    return (STRING, None, None)


def C(name, assembly=None):
    """A class-typed member: declared type `name` (a class of `assembly`, or mscorlib)."""
    if assembly is None:
        return (SYSTEM_CLASS, name, (SYSTEM_CLASS, name))
    return (CLASS, (name, assembly), (CLASS, (name, assembly)))


LOCATION = C('freetrain.world.Location', CORE)
CONTRIBUTION = C('freetrain.framework.plugin.Contribution+ReferenceImpl', CORE)
FENCES = C('freetrain.world.Fence[]', CORE)
EVENT = C('System.EventHandler')
LISTENER = C('freetrain.world.structs.StationListenerImpl', CORE)
SUBSIDIARY = C('freetrain.world.subsidiaries.SubsidiaryCompany', CORE)
DIRECTION = C('freetrain.world.Direction+ReferenceImpl', CORE)
CLOCK_HANDLER = C('freetrain.world.ClockHandler', CORE)
VOXEL_TAIL = [('fence', FENCES), ('showFence', P(1)), ('AbstractVoxelImpl+fence', FENCES), ('AbstractVoxelImpl+loc', LOCATION),
              ('AbstractVoxelImpl+showFence', P(1)), ('Voxel+showFence', P(1))]
LAND_TAIL = [('owned', P(1)), ('fence', FENCES), ('showFence', P(1)), ('LandVoxel+owned', P(1)), ('LandVoxel+onEntityRemoved', EVENT),
             ('LandVoxel+fence', FENCES), ('LandVoxel+showFence', P(1))] + VOXEL_TAIL[2:]


def plugin_asm(simple):
    return stable_assembly(simple)


SOURCE_DERIVED = {
    # core/world/land/LandPropertyVoxel.cs
    'freetrain.world.land.LandPropertyVoxel': (CORE, [('onEntityRemoved', EVENT)] + VOXEL_TAIL),
    # plugins/org.kohsuke.freetrain.land.forest/src/ForestVoxel.cs
    'freetrain.world.land.forest.ForestVoxel': (plugin_asm('FreeTrain.Forest'),
        [('contrib', CONTRIBUTION), ('patterns', (PRIMITIVE_ARRAY, 2, (PRIMITIVE_ARRAY, 2)))] + LAND_TAIL),
    # plugins/org.kohsuke.freetrain.land.ricefield/src/RiceFieldVoxel.cs
    'freetrain.world.land.rice.RiceFieldVoxel': (plugin_asm('FreeTrain.RiceField'),
        [('stationListener', LISTENER), ('contrib', CONTRIBUTION), ('xIndex', P(8)), ('yIndex', P(8))] + LAND_TAIL),
    # plugins/org.kohsuke.freetrain.land.477/src/VinylHouseVoxel.cs
    'freetrain.world.land.vinylhouse.VinylHouseVoxel': (plugin_asm('FreeTrain.VinylHouse'),
        [('stationListener', LISTENER), ('contrib', CONTRIBUTION), ('index', P(8))] + LAND_TAIL),
    # plugins/jp.co.tripod.chiname.lib/src/DummyCars/DummyCar.cs
    'freetrain.world.road.dummycar.DummyCar': (plugin_asm('DummyCars'), [('index', P(2)), ('contrib', CONTRIBUTION), ('color', P(8))]),
    # plugins/jp.co.tripod.chiname.lib/src/RoadAccessory/RoadAccessory.cs
    'freetrain.world.road.accessory.RoadAccessory': (plugin_asm('RoadAccessory'), [('index', P(2)), ('contrib', CONTRIBUTION)]),
    # plugins/org.kohsuke.freetrain.tc.manual/src/ManualTrainController.cs (+ core TrainController.name)
    'freetrain.world.rail.manualtc.ManualTrainController': (plugin_asm('FreeTrain.ManualTrainController'),
        [('parent', CONTRIBUTION), ('name', S())]),
    # core/world/structs/VarHeightBuilding.cs
    'freetrain.world.structs.VarHeightBuilding': (CORE, [
        ('voxels', C('freetrain.world.structs.VarHeightBuilding+VoxelImpl[,,]', CORE)), ('type', CONTRIBUTION), ('baseLocation', LOCATION),
        ('subsidiary', SUBSIDIARY), ('height', P(8)), ('heightCutColor', C('System.Drawing.Color', SYSTEM_DRAWING)),
        ('onEntityRemoved', EVENT), ('stationListener', LISTENER)]),
    'freetrain.world.structs.VarHeightBuilding+VoxelImpl': (CORE, [
        ('x', P(2)), ('y', P(2)), ('z', P(2)), ('owner', C('freetrain.world.structs.Structure', CORE)), ('fence', FENCES), ('showFence', P(1)),
        ('StructureVoxel+fence', FENCES), ('StructureVoxel+showFence', P(1))] + VOXEL_TAIL[2:]),
    # plugins/jp.co.tripod.chiname.lib.halfvoxel/HVStructure.cs, HalfVoxelContribution.cs
    'freetrain.world.structs.hv.HVStructure': (plugin_asm('HalfVoxelStructure'), [
        ('fore', C('freetrain.world.structs.hv.ContributionReference', plugin_asm('HalfVoxelStructure'))),
        ('back', C('freetrain.world.structs.hv.ContributionReference', plugin_asm('HalfVoxelStructure'))),
        ('stationListener', LISTENER), ('baseLocation', LOCATION), ('onEntityRemoved', EVENT), ('subsidiary', SUBSIDIARY)]),
    'freetrain.world.structs.hv.HalfDividedVoxel': (plugin_asm('HalfVoxelStructure'), [
        ('owner', C('freetrain.world.structs.hv.HVStructure', plugin_asm('HalfVoxelStructure')))] + VOXEL_TAIL),
    'freetrain.world.structs.hv.ContributionReference': (plugin_asm('HalfVoxelStructure'), [
        ('contrib', CONTRIBUTION), ('patternIdx', P(8)), ('colorIdx', P(8)), ('hilightIdx', P(8)),
        ('placeSide', C('freetrain.world.structs.hv.PlaceSide', plugin_asm('HalfVoxelStructure'))), ('frontface', DIRECTION)]),
    # plugins/org.kohsuke.freetrain.soccerStadium/src/StadiumStructure.cs (+ PThreeDimStructure)
    'freetrain.world.soccerstadium.StadiumStructure': (plugin_asm('FreeTrain.SoccerStadium'), [
        ('_strength', P(8)), ('_popularity', P(8)), ('stadiumName', S()), ('teamName', S()), ('_maches', P(8)), ('_wins', P(8)),
        ('_draws', P(8)), ('futureGames', C('System.Collections.IList')), ('pastGames', C('System.Collections.IList')),
        ('specialstationListener', C('freetrain.world.structs.SpecialStationListenerImpl', CORE)),
        ('_population', C('freetrain.world.soccerstadium.PopulationImpl', plugin_asm('FreeTrain.SoccerStadium'))),
        ('capacity', P(8)), ('repeatHandler', CLOCK_HANDLER), ('type', CONTRIBUTION), ('baseLocation', LOCATION),
        ('PThreeDimStructure+onEntityRemoved', EVENT)]),
    # core/world/rail/SpecialStationListenerImpl.cs
    'freetrain.world.structs.SpecialStationListenerImpl': (CORE, [
        ('stations', C('System.Collections.ArrayList')), ('location', LOCATION),
        ('population', C('freetrain.contributions.population.Population', CORE))]),
    # plugins/org.kohsuke.freetrain.soccerStadium/src/PopulationImpl.cs, Game.cs, OpponentTeam.cs
    'freetrain.world.soccerstadium.PopulationImpl': (plugin_asm('FreeTrain.SoccerStadium'), [('_populs', P(8)), ('_enters', P(8)), ('_baseP', P(8))]),
    'freetrain.world.soccerstadium.Game': (plugin_asm('FreeTrain.SoccerStadium'), [
        ('opponent', C('freetrain.world.soccerstadium.OpponentTeam', plugin_asm('FreeTrain.SoccerStadium'))),
        ('date', C('freetrain.world.Time', CORE)),
        ('stadium', C('freetrain.world.soccerstadium.StadiumStructure', plugin_asm('FreeTrain.SoccerStadium'))),
        ('_score', S()), ('_audience', P(8)), ('_returingAudience', P(8))]),
    'freetrain.world.soccerstadium.OpponentTeam': (plugin_asm('FreeTrain.SoccerStadium'), [('name', S()), ('strength', P(8)), ('popularity', P(8))]),
    # core/world/Time.cs
    'freetrain.world.Time': (CORE, [('currentTime', P(9))]),
    # core/world/accounting/Debt.cs
    'freetrain.world.accounting.Debt': (CORE, [('amount', P(9)), ('due', C('freetrain.world.Time', CORE)), ('genre', CONTRIBUTION)]),
    # core/world/development/LandPlan.cs, Plan.cs, ULV.cs; core/world/SIZE.cs
    'freetrain.world.development.LandPlan': (CORE, [('contrib', CONTRIBUTION), ('loc', LOCATION), ('size', C('freetrain.world.SIZE', CORE)),
                                                    ('ulv', C('freetrain.world.development.ULV', CORE))]),
    'freetrain.world.development.ULV': (CORE, [('landValue', P(9)), ('entityValue', P(9))]),
    'freetrain.world.SIZE': (CORE, [('x', P(8)), ('y', P(8))]),
    # core/contributions/common/FixedSizeStructureController.cs
    'freetrain.contributions.common.FixedSizeStructurePlacementController+CompletionHandler': (CORE, [
        ('contribution', CONTRIBUTION), ('loc', LOCATION), ('owned', P(1))]),
}
# Enums no sample holds: written as a nested struct with value__ of the underlying type
# ([MS-NRBF] boxes an enum field as its class). (assembly, primitive kind, source path, C# underlying type)
SOURCE_ENUMS = {
    'freetrain.world.structs.hv.PlaceSide': (plugin_asm('HalfVoxelStructure'), 8,
                                             'trunk/plugins/jp.co.tripod.chiname.lib.halfvoxel/HalfVoxelContribution.cs', 'int'),
}
# Library value types no sample holds (.NET Framework 2.0 reference source field order).
LIBRARY_DERIVED = {
    'System.Drawing.Color': (SYSTEM_DRAWING, [('name', S()), ('value', P(9)), ('knownColor', P(7)), ('state', P(7))]),
}
# Declared types of class-typed members of 0.4-sample classes whose first 0.4 instance held a
# value (so the sample does not show the declared type), where a fixture's first instance is null.
# From the pinned source field declarations (checked with --source-root).
# 0.4-sample layouts that the pinned stable source declares differently (found by --source-root,
# which compares every 0.4-only layout with the stable source): written as stable declares them.
SOURCE_ADJUSTED = {
    # DevelopmentAlgorithm.cs 175: private long finalPrice (Int32 in the 0.4 city).
    ('freetrain.world.development.SearchPlan', 'finalPrice'): (PRIMITIVE, 9),
}
DECLARED = {
    ('freetrain.world.land.StaticLandVoxel', 'stationListener'): LISTENER[2],
    ('freetrain.world.TrafficVoxel', '_railRoad'): C('freetrain.world.rail.RailRoad', CORE)[2],
    ('freetrain.world.TrafficVoxel', '_road'): C('freetrain.world.road.Road', CORE)[2],
    ('freetrain.world.TrafficVoxel', '_accessory'): C('freetrain.world.TrafficVoxel+Accessory', CORE)[2],
}


def derived_layout(name, entry):
    assembly, members = entry
    return Layout(name, assembly, [m for m, _ in members], [t[0] for _, t in members], [t[1] for _, t in members],
                  [t[2] for _, t in members])


class Templates:
    """Class layouts by name, with their evidence. One Layout object per class, shared by every
    instance, as the CLR keeps one metadata record per class."""

    def __init__(self, stable_graphs, layouts04):
        self.layouts, self.evidence, self.used = {}, {}, set()
        for label, graphs in stable_graphs:
            for g in graphs:
                for node in g.nodes():
                    if isinstance(node, ClassNode) and node.name not in self.layouts:
                        self.layouts[node.name] = node.layout
                        self.evidence[node.name] = f'stable-sample:{label}'
        for entry in layouts04:
            if entry['name'] not in self.layouts:
                self.layouts[entry['name']] = layout_from_json(entry, stable_assembly)
                self.evidence[entry['name']] = 'exav-0.4-sample'
        for name, entry in SOURCE_DERIVED.items():
            require(name not in self.layouts, f'{name} is measured; drop its source-derived layout')
            self.layouts[name] = derived_layout(name, entry)
            self.evidence[name] = 'source-derived'
        for name, (assembly, kind, _, _) in SOURCE_ENUMS.items():
            require(name not in self.layouts, f'{name} is measured; drop its source-derived enum')
            self.layouts[name] = derived_layout(name, (assembly, [('value__', P(kind))]))
            self.evidence[name] = 'source-derived-enum'
        for name, entry in LIBRARY_DERIVED.items():
            require(name not in self.layouts, f'{name} is measured; drop its library-derived layout')
            self.layouts[name] = derived_layout(name, entry)
            self.evidence[name] = 'library-derived'
        for (name, member), (kind, extra) in SOURCE_ADJUSTED.items():
            layout = self.layouts[name]
            i = layout.index(member)
            layout.types[i], layout.extras[i] = kind, extra
            self.evidence[name] = 'exav-0.4-sample, source-adjusted'
        for (name, member), declared in DECLARED.items():
            layout = self.layouts[name]
            i = layout.index(member)
            require(layout.declared[i] in (None, declared), f'{name}.{member}: declared type conflicts with the sample')
            layout.declared[i] = declared

    def get(self, name):
        require(name in self.layouts, f'no layout for {name}')
        self.used.add(name)
        return self.layouts[name]


# ------------------------------------------------------------------------------------------ .NET Hashtable

PRIMES = [3, 7, 11, 17, 23, 29, 37, 47, 59, 71, 89, 107, 131, 163, 197, 239, 293, 353, 431, 521, 631, 761, 919, 1103, 1327, 1597]


class NetHashtable:
    """System.Collections.Hashtable of .NET Framework 2.0 (default constructor, load factor 0.72):
    double hashing over prime bucket counts, rehash to GetPrime(2n) at the load size, and
    GetObjectData copying keys and values from the last bucket down. Checked against the 0.4
    sample's TAT tables: for each table without removals an insertion order reproduces its key
    order, bucket count and version."""

    def __init__(self):
        self.buckets, self.colls = [None] * 11, [0] * 11
        self.loadsize, self.count, self.version = int(0.72 * 11), 0, 0

    @staticmethod
    def _put(buckets, colls, entry, h):
        n = len(buckets)
        incr = 1 + (((h >> 5) + 1) % (n - 1))
        i = h % n
        while buckets[i] is not None:
            colls[i] |= 0x80000000
            i = (i + incr) % n
        buckets[i] = entry
        colls[i] = (colls[i] & 0x80000000) | h

    def add(self, key, value, hash_code):
        if self.count >= self.loadsize:
            size = next(p for p in PRIMES if p >= len(self.buckets) * 2)
            buckets, colls = [None] * size, [0] * size
            for entry in self.buckets:
                if entry is not None:
                    self._put(buckets, colls, entry, entry[2])
            self.buckets, self.colls, self.loadsize = buckets, colls, int(0.72 * size)
            self.version += 1
        h = hash_code & 0x7FFFFFFF
        self._put(self.buckets, self.colls, (key, value, h), h)
        self.count += 1
        self.version += 1

    def entries(self):
        return [e for e in reversed(self.buckets) if e is not None]


def location_hash(x, y, z):
    """freetrain.world.Location.GetHashCode (pinned Location.cs 152–154): x ^ y ^ z."""
    return x ^ y ^ z


# ------------------------------------------------------------------------------------------ world editing

class World:
    """The base save's object graph, with helpers that build ExAV objects the way ExAV holds them."""

    def __init__(self, graphs, templates):
        self.bgm, self.world = graphs
        self.root = self.world.root
        self.t = templates
        nodes = self.world.nodes()
        self.contributions, self.directions, self.patterns = {}, {}, {}
        for node in nodes:
            if not isinstance(node, ClassNode):
                continue
            if node.name == 'freetrain.framework.plugin.Contribution+ReferenceImpl':
                self.contributions.setdefault(node['id'].value, node)
            elif node.name == 'freetrain.world.Direction+ReferenceImpl':
                self.directions.setdefault(node['index'], node)
            elif node.name == 'freetrain.world.rail.RailPattern+ReferenceImpl':
                self.patterns.setdefault(node['id'], node)
        size = self.root['size']
        self.H, self.V, self.Z = size['x'], size['y'], size['z']
        self.index = self.root['voxels']['index']
        self.clock = self.root['clock']
        self.occupied = {}
        for node in nodes:
            if isinstance(node, ClassNode) and 'AbstractVoxelImpl+loc' in node.layout.members:
                loc = node['AbstractVoxelImpl+loc']
                self.occupied[(loc['x'], loc['y'], loc['z'])] = node

    # -------------------------------------------------------------- objects

    def new(self, cls, /, value_type=False, **members):
        layout = self.t.get(cls)
        values = [0 if t == PRIMITIVE else None for t in layout.types]
        node = ClassNode(layout, values, value_type=value_type)
        for member, value in members.items():
            self.set(node, member, value)
        return node

    @staticmethod
    def set(node, member, value):
        """Set every member named `member` or `Base+member` (ExAV's inherited slots hold one value)."""
        hits = [i for i, m in enumerate(node.layout.members) if m == member or m.endswith('+' + member)]
        require(hits, f'{node.name} has no member {member}')
        for i in hits:
            node.values[i] = value

    def struct(self, cls, /, **members):
        return self.new(cls, value_type=True, **members)

    def location(self, x, y, z):
        return self.struct('freetrain.world.Location', x=x, y=y, z=z)

    def enum(self, cls, value):
        return self.struct(cls, value__=value)

    def string(self, value):
        return None if value is None else StrNode(value)

    def contribution(self, contribution_id):
        """ExAV writes a contribution as Contribution+ReferenceImpl; the contribution is one object,
        so every reference to it shares one record."""
        if contribution_id is None:
            return None
        if contribution_id not in self.contributions:
            self.contributions[contribution_id] = self.new('freetrain.framework.plugin.Contribution+ReferenceImpl', id=StrNode(contribution_id))
        return self.contributions[contribution_id]

    def direction(self, index):
        if index not in self.directions:
            self.directions[index] = self.new('freetrain.world.Direction+ReferenceImpl', index=index)
        return self.directions[index]

    def rail_pattern(self, pattern_id):
        if pattern_id not in self.patterns:
            self.patterns[pattern_id] = self.new('freetrain.world.rail.RailPattern+ReferenceImpl', id=pattern_id)
        return self.patterns[pattern_id]

    def fences(self, slots=None):
        slots = list(slots or [None] * 4)
        require(len(slots) == 4, 'four fence slots')
        return ArrayNode(7, CLASS, ('freetrain.world.Fence', CORE), [self.contribution(s) for s in slots], [4], [], 0)

    @staticmethod
    def array_list(items):
        """System.Collections.ArrayList after Add of each item: capacity 0, then 4, doubling."""
        n = len(items)
        capacity = 0 if n == 0 else 4
        while capacity < n:
            capacity *= 2
        return list(items) + [None] * (capacity - n), n

    def new_array_list(self, items):
        values, size = self.array_list(items)
        return self.new('System.Collections.ArrayList', _items=ArrayNode(16, OBJECT, None, values, [len(values)]), _size=size, _version=size)

    def hashtable(self, entries):
        """A System.Collections.Hashtable of (key node, value node, hash) added in order."""
        table = NetHashtable()
        for key, value, h in entries:
            table.add(key, value, h)
        ordered = table.entries()
        return self.new('System.Collections.Hashtable', LoadFactor=0.7200000286102295, Version=table.version, Comparer=None,
                        HashCodeProvider=None, HashSize=len(table.buckets),
                        Keys=ArrayNode(16, OBJECT, None, [e[0] for e in ordered], [len(ordered)]),
                        Values=ArrayNode(16, OBJECT, None, [e[1] for e in ordered], [len(ordered)]))

    def delegate(self, delegate_type, target, method, signature, declaring=None):
        """A single-cast delegate as DelegateSerializationHolder (shape of the stable samples):
        delegate_type is CLOCK_HANDLER_TYPE or EVENT_HANDLER_TYPE; declaring is the (type, assembly)
        that declares the method, the target's class by default."""
        declaring_type, declaring_assembly = declaring or (target.name, target.layout.assembly)
        entry = self.new('System.DelegateSerializationHolder+DelegateEntry', type=StrNode(delegate_type[0]), assembly=StrNode(delegate_type[1]),
                         target=StrNode('target0'), targetTypeAssembly=StrNode(declaring_assembly), targetTypeName=StrNode(declaring_type),
                         methodName=StrNode(method), delegateEntry=None)
        info = self.new('System.Reflection.MemberInfoSerializationHolder', Name=StrNode(method), AssemblyName=StrNode(declaring_assembly),
                        ClassName=StrNode(declaring_type), Signature=StrNode(signature), MemberType=8, GenericArguments=None)
        # A single-cast holder: Delegate, target0, method0 (the stable samples' one-target layout;
        # target0 takes the target's runtime type when written).
        self.t.used.add('System.DelegateSerializationHolder')
        layout = Layout('System.DelegateSerializationHolder', None, ['Delegate', 'target0', 'method0'], [SYSTEM_CLASS, CLASS, SYSTEM_CLASS],
                        ['System.DelegateSerializationHolder+DelegateEntry', (target.name, target.layout.assembly), 'System.Reflection.MemberInfoSerializationHolder'])
        return ClassNode(layout, [entry, target, info])

    # -------------------------------------------------------------- voxels

    def to_hv(self, x, y):
        """World.toHV, the inverse of the mapper's ToXyz."""
        v = y - x + (self.V - 1) // 2
        h = y - (v + 1) // 2
        return h, v

    def place(self, voxel, x, y, z):
        require((x, y, z) not in self.occupied, f'voxel ({x},{y},{z}) is occupied')
        h, v = self.to_hv(x, y)
        require(0 <= h < self.H and 0 <= v < self.V and 0 <= z < self.Z, f'({x},{y},{z}) outside the world')
        hb, vb = (self.H + 7) // 8, (self.V + 7) // 8
        outer = ((h // 8) * vb + v // 8) * self.Z + z
        block = self.index.values[outer]
        if block is None:
            block = ArrayNode(7, CLASS, ('freetrain.world.Voxel', CORE), [None] * 64, [8, 8], [], 2)
            self.index.values[outer] = block
        inner = (h % 8) * 8 + v % 8
        require(block.values[inner] is None, f'index slot of ({x},{y},{z}) is taken')
        block.values[inner] = voxel
        self.occupied[(x, y, z)] = voxel

    def ground(self, x, y):
        h, v = self.to_hv(x, y)
        return self.root['groundLevels'].values[h * self.V + v]

    def voxel(self, cls, at, fences=None, /, **members):
        node = self.new(cls, **members)
        self.set(node, 'fence', self.fences(fences))
        for m in node.layout.members:
            if m == 'showFence' or m.endswith('+showFence'):
                self.set(node, m.split('+')[-1], 1)
                break
        self.set(node, 'loc', self.location(*at))
        self.place(node, *at)
        return node

    def traffic_voxel(self, at, fences=None):
        node = self.occupied.get(tuple(at))
        if node is not None:
            require(node.name == 'freetrain.world.TrafficVoxel', f'{at} holds {node.name}')
            return node
        return self.voxel('freetrain.world.TrafficVoxel', at, fences)


# ------------------------------------------------------------------------------------------ inputs

def load_graphs(path):
    data = (ROOT / path).read_bytes()
    return data, graph.lift(codec.decode(data))


def sample_04():
    """The 0.4 city's graphs, or None when the untracked sample is absent."""
    sha, local = SAMPLE_04
    path = ROOT / local
    if not path.is_file():
        return None
    data = path.read_bytes()
    require(sha256(data) == sha, f'{local} is not the reviewed 0.4 sample')
    return graph.lift(codec.decode(data))


def stable_class_names(*graph_sets):
    return {n.name for graphs in graph_sets for g in graphs for n in g.nodes() if isinstance(n, ClassNode)}


# ------------------------------------------------------------------------------------------ clock

class Clock:
    """World.clock: a PriorityQueue (SortedList of Entry by (priority, id)) and RepeatedTimers."""

    def __init__(self, w):
        self.w = w
        self.node = w.clock
        self.queue = self.node['queue']
        self.core = self.queue['core']
        entries = [e for e in self.core['keys'].values[:self.core['_size']]]
        self.comparer = entries[0]['comparar'] if entries else self.queue['comparer']

    @property
    def now(self):
        return self.node['currentTime']

    def insert(self, due, handler):
        """PriorityQueue.insert: Entry(priority, value, comparer, idGen++) added to the SortedList."""
        entry = self.w.new('freetrain.util.PriorityQueue+Entry', priority=Boxed(9, due), value=handler, id=self.queue['idGen'],
                           comparar=self.comparer)
        self.queue['idGen'] += 1
        core = self.core
        size = core['_size']
        keys, values = core['keys'].values, core['values'].values
        if size == len(keys):
            grow = max(16, len(keys) * 2)
            keys.extend([None] * (grow - len(keys)))
            values.extend([None] * (grow - len(values)))
            core['keys'].lengths[0] = core['values'].lengths[0] = grow
        position = 0
        while position < size and (keys[position]['priority'].value, keys[position]['id']) < (due, entry['id']):
            position += 1
        keys.insert(position, entry)
        values.insert(position, entry)
        del keys[-1], values[-1]
        core['_size'] = size + 1
        core['version'] += 1
        return entry

    def one_shot(self, minutes, target, method, declaring=None):
        """Clock.registerOneShot(new ClockHandler(target.method), minutes)."""
        handler = self.w.delegate(CLOCK_HANDLER_TYPE, target, method, f'Void {method}()', declaring)
        return self.insert(self.now + minutes, handler)

    def repeated(self, interval, target, method, first=None, declaring=None):
        """Clock.registerRepeated: a RepeatedTimer queued at `first`; returns the handle delegate."""
        handler = self.w.delegate(CLOCK_HANDLER_TYPE, target, method, f'Void {method}()', declaring)
        timer = self.w.new('freetrain.world.Clock+RepeatedTimer', clock=self.node, handler=handler,
                           interval=self.w.struct('freetrain.world.TimeLength', totalMinutes=interval))
        self.insert(self.now + (first or interval), self.w.delegate(CLOCK_HANDLER_TYPE, timer, 'onClock', 'Void onClock()',
                                                                     ('freetrain.world.Clock+RepeatedTimer', CORE)))
        return self.w.delegate(CLOCK_HANDLER_TYPE, timer, 'onClock', 'Void onClock()', ('freetrain.world.Clock+RepeatedTimer', CORE))


# ------------------------------------------------------------------------------------------ families

ROAD_IMPL = 'freetrain.contributions.road.AbstractRoadContributionImpl+RoadImpl'
OFFSETS = {0: (0, -1), 2: (1, 0), 4: (0, 1), 6: (-1, 0)}
ON_OWNER_REMOVED = ('onOwnerRemoved', 'Void onOwnerRemoved(System.Object, System.EventArgs)')


def at(o, key='at'):
    return tuple(o[key])


class Builder:
    def __init__(self, w):
        self.w = w
        self.clock = Clock(w)

    def run(self, o):
        kind = o['kind'].replace('-', '_')
        builder = getattr(self, 'build_' + kind, None)
        require(builder is not None, f'unknown spec kind {o["kind"]}')
        builder(o)

    # ------------------------------------------------------------ track

    def rail_voxel(self, o):
        node = self.w.occupied.get(at(o))
        require(node is not None and node.name == 'freetrain.world.TrafficVoxel' and node['_railRoad'] is not None,
                f'no track at {o["at"]}')
        return node

    def build_signal(self, o):
        w, voxel = self.w, self.rail_voxel(o)
        old = voxel['_railRoad']
        require(old.name == 'freetrain.world.rail.SingleRailRoad', f'signal needs plain track at {o["at"]}')
        voxel['_railRoad'] = w.new('freetrain.world.rail.signal.SignalRailRoad', direction=w.direction(o['direction']),
                                   type=w.contribution(o['contribution']), voxel=voxel, pattern=old['pattern'])

    def build_electric_pole(self, o):
        voxel = self.rail_voxel(o)
        require(voxel['_accessory'] is None, f'accessory already at {o["at"]}')
        voxel['_accessory'] = self.w.new('freetrain.world.rail.pole.ElectricPole', index=o['index'], contrib=self.w.contribution(o['contribution']))

    # ------------------------------------------------------------ roads

    def road_style(self, style):
        w = self.w
        return w.struct('freetrain.world.road.RoadStyle', Type=w.enum('freetrain.world.road.MajorRoadType', style[0]),
                        Sidewalk=w.enum('freetrain.world.road.SidewalkType', style[1]), _lanes=style[2], _option=style[3])

    def build_road(self, o):
        """A run of road voxels; each voxel's RoadPattern connects it to its neighbours in the run
        (RoadPattern.hasRoad: bit index/2 for N, E, S, W)."""
        w, cells = self.w, [tuple(c) for c in o['cells']]
        for i, cell in enumerate(cells):
            require(w.ground(cell[0], cell[1]) == cell[2], f'road {cell} is not at ground level')
            dirs = 0
            for j in (i - 1, i + 1):
                if 0 <= j < len(cells):
                    d = (cells[j][0] - cell[0], cells[j][1] - cell[1])
                    index = next(k for k, v in OFFSETS.items() if v == d)
                    dirs |= 1 << (index // 2)
            voxel = w.traffic_voxel(cell, o.get('fences'))
            road = w.new(ROAD_IMPL, contribution=w.contribution(o['contribution']), voxel=voxel,
                         _pattern=w.struct('freetrain.world.road.RoadPattern', dirs=dirs))
            road['_style'] = self.road_style(o['style'])
            road['Road+_style'] = self.road_style(o['style'])
            voxel['_road'] = road
            if o.get('parkedCar') and i == o['parkedCar']['cell']:
                car = o['parkedCar']
                voxel['_accessory'] = w.new('freetrain.world.road.dummycar.DummyCar', index=car['index'],
                                            contrib=w.contribution(car['contribution']), color=car['color'])
            if o.get('accessory') and i == o['accessory']['cell']:
                a = o['accessory']
                voxel['_accessory'] = w.new('freetrain.world.road.accessory.RoadAccessory', index=a['index'], contrib=w.contribution(a['contribution']))

    # ------------------------------------------------------------ land

    def land(self, name, o, **members):
        require(self.w.ground(o['at'][0], o['at'][1]) == o['at'][2], f'land {o["at"]} is not at ground level')
        return self.w.voxel(name, o['at'], o.get('fences'), contrib=self.w.contribution(o.get('contribution')),
                            owned=int(o.get('owned', True)), **members)

    def build_static_land(self, o):
        self.land('freetrain.world.land.StaticLandVoxel', o, stationListener=None)

    def build_creek(self, o):
        w = self.w
        # CreekVoxel keeps the sprite contrib.getSprite(dir) returns; origin by direction as the 0.4
        # sample's voxels of the same bundled creek hold it ({25AA2C3E-…}).
        origin = {1: (64, 0), 3: (64, 16), 4: (64, 0), 5: (64, 0), 6: (32, 16), 9: (96, 16), 10: (32, 0), 12: (0, 16)}[o['dir']]
        picture = w.contributions.get(('picture', o['contribution']))
        if picture is None:
            picture = w.contributions[('picture', o['contribution'])] = w.new('freetrain.framework.graphics.Picture+ReferenceImpl',
                                                                              id=StrNode(o['contribution']))
        sprite = w.new('freetrain.framework.graphics.SimpleSprite', picture=picture,
                       _offset=w.struct('System.Drawing.Point', x=0, y=0), origin=w.struct('System.Drawing.Point', x=origin[0], y=origin[1]),
                       _size=w.struct('System.Drawing.Size', width=32, height=16))
        self.land('freetrain.world.land.creek.eikichiya.CreekVoxel', o, dir=w.enum('freetrain.world.land.creek.eikichiya.Dir', o['dir']),
                  sprite=sprite)

    def build_forest(self, o):
        patterns = ArrayNode(15, PRIMITIVE, 2, tuple(o['patterns']), [len(o['patterns'])])
        self.land('freetrain.world.land.forest.ForestVoxel', o, patterns=patterns)

    def build_rice_field(self, o):
        self.land('freetrain.world.land.rice.RiceFieldVoxel', o, stationListener=None, xIndex=o['xIndex'], yIndex=o['yIndex'])

    def build_vinyl_house(self, o):
        self.land('freetrain.world.land.vinylhouse.VinylHouseVoxel', o, stationListener=None, index=o['index'])

    def build_land_property(self, o):
        self.w.voxel('freetrain.world.land.LandPropertyVoxel', o['at'], o.get('fences'), onEntityRemoved=None)

    def build_unknown_voxel(self, o):
        """A voxel of a CLR type the port does not know (unported plugin code), labelled synthetic."""
        w = self.w
        name = o['type']
        if name not in w.t.layouts:
            members = [('onEntityRemoved', EVENT)] + VOXEL_TAIL
            w.t.layouts[name] = derived_layout(name, (UNKNOWN_ASSEMBLY, members))
            w.t.evidence[name] = 'synthetic-unknown-type'
        w.voxel(name, o['at'], o.get('fences'), onEntityRemoved=None)

    # ------------------------------------------------------------ structures

    def listener(self, base, population, reach=(1, 1)):
        w = self.w
        helper = None
        if population:
            helper = w.new('freetrain.contributions.population.PersistentPopulation+SerializationHelper',
                           reference=w.new('freetrain.contributions.common.StructureContribution+PopulationReferenceImpl', id=StrNode(population)))
        return w.new('freetrain.world.structs.StationListenerImpl', stations=w.new_array_list([]), location=w.location(*base),
                     population=helper, XYSize=reach[0], ZSize=reach[1])

    def subsidiary(self, o):
        return self.w.new('freetrain.world.subsidiaries.SubsidiaryCompany', _isOwned=1, price=o.get('price', 0), totalLandValue=0, onPriceChanged=None)

    def structure_voxels(self, name, owner, base, size, fences=None, **members):
        voxels = []
        for h in range(size[2]):
            for x in range(size[0]):
                for y in range(size[1]):
                    voxels.append(self.w.voxel(name, (base[0] + x, base[1] + y, base[2] + h), fences, owner=owner, **members))
        return voxels

    def build_commercial(self, o):
        w, base = self.w, at(o)
        sub = self.subsidiary(o)
        s = w.new('freetrain.world.structs.Commercial', type=w.contribution(o['contribution']), subsidiary=sub, baseLocation=w.location(*base),
                  stationListener=self.listener(base, o['contribution'], (o['size'][0], o['size'][2])))
        sub['owner'] = s
        s['PThreeDimStructure+onEntityRemoved'] = w.delegate(EVENT_HANDLER_TYPE, sub, *ON_OWNER_REMOVED)
        self.structure_voxels('freetrain.world.structs.PThreeDimStructure+VoxelImpl', s, base, o['size'], o.get('fences'))

    def build_var_height_building(self, o):
        w, base = self.w, at(o)
        sub = self.subsidiary(o)
        size = (o['size'][0], o['size'][1], o['height'])
        b = w.new('freetrain.world.structs.VarHeightBuilding', type=w.contribution(o['contribution']), baseLocation=w.location(*base),
                  subsidiary=sub, height=o['height'],
                  # private readonly Color heightCutColor = Color.Gray: a known colour (KnownColor.Gray = 78).
                  heightCutColor=w.struct('System.Drawing.Color', name=None, value=0, knownColor=78, state=1),
                  stationListener=self.listener(base, o['contribution'], (o['size'][0], o['height'])))
        sub['owner'] = b
        b['onEntityRemoved'] = w.delegate(EVENT_HANDLER_TYPE, sub, *ON_OWNER_REMOVED)
        cells = []
        for x in range(size[0]):
            for y in range(size[1]):
                for z in range(size[2]):
                    cells.append(w.voxel('freetrain.world.structs.VarHeightBuilding+VoxelImpl', (base[0] + x, base[1] + y, base[2] + z),
                                         o.get('fences'), owner=b, x=x, y=y, z=z))
        b['voxels'] = ArrayNode(7, CLASS, ('freetrain.world.structs.VarHeightBuilding+VoxelImpl', CORE), cells, list(size), [], 2)

    def half(self, part):
        if part is None:
            return None
        w = self.w
        return w.new('freetrain.world.structs.hv.ContributionReference', contrib=w.contribution(part['contribution']),
                     patternIdx=part.get('pattern', 0), colorIdx=part.get('color', 0), hilightIdx=part.get('highlight', 0),
                     placeSide=w.enum('freetrain.world.structs.hv.PlaceSide', part['side']), frontface=w.direction(part['front']))

    def build_half_voxel_structure(self, o):
        w, base = self.w, at(o)
        sub = self.subsidiary(o)
        population = (o['fore'] or o['back'])['contribution']
        s = w.new('freetrain.world.structs.hv.HVStructure', fore=self.half(o['fore']), back=self.half(o['back']),
                  stationListener=self.listener(base, population), baseLocation=w.location(*base), subsidiary=sub)
        sub['owner'] = s
        s['onEntityRemoved'] = w.delegate(EVENT_HANDLER_TYPE, sub, *ON_OWNER_REMOVED)
        w.voxel('freetrain.world.structs.hv.HalfDividedVoxel', base, o.get('fences'), owner=s)

    def build_rail_side_structure(self, o):
        w, base = self.w, at(o)
        s = w.new('freetrain.world.rail.RailStationaryStructure', type=w.contribution(o['contribution']), baseLocation=w.location(*base))
        self.structure_voxels('freetrain.world.rail.RailStationaryStructure+StationaryVoxel', s, base, o['size'], o.get('fences'))

    def build_construction_site(self, o):
        """ConstructionSite(baseLoc, completionHandler, size) as FixedSizeStructurePlacementController builds
        it; each voxel starts empty and registers its clock handler (a one-shot)."""
        w, base, size = self.w, at(o), o['size']
        target = w.new('freetrain.contributions.common.FixedSizeStructurePlacementController+CompletionHandler',
                       contribution=w.contribution(o['contribution']), loc=w.location(*base), owned=1)
        site = w.new('freetrain.world.structs.ConstructionSite', completionHandler=w.delegate(EVENT_HANDLER_TYPE, target, 'handle',
                     'Void handle(System.Object, System.EventArgs)'), baseLoc=w.location(*base), uncompletedVoxels=size[0] * size[1] * size[2],
                     onEntityRemoved=None)
        cells = {}
        for h in range(size[2]):
            for x in range(size[0]):
                for y in range(size[1]):
                    connection = (y != 0, x != size[0] - 1, y != size[1] - 1, x != 0)
                    voxel = w.voxel('freetrain.world.structs.ConstructionSite+VoxelImpl', (base[0] + x, base[1] + y, base[2] + h), None,
                                    owner=site, connection=ArrayNode(15, PRIMITIVE, 1, tuple(int(c) for c in connection), [4]),
                                    state=w.enum('freetrain.world.structs.ConstructionSite+VoxelImpl+State', 0),
                                    ground=w.enum('freetrain.world.structs.ConstructionSite+VoxelImpl+Ground', 0),
                                    needsDoor=int(bool(connection[2] or connection[3]) and o.get('door', False)))
                    cells[(x, y, h)] = voxel
                    self.clock.one_shot(o['firstClock'] + len(cells) - 1, voxel, 'clockHandler')
        site['voxels'] = ArrayNode(7, CLASS, ('freetrain.world.structs.ConstructionSite+VoxelImpl', CORE),
                                   [cells[(x, y, h)] for x in range(size[0]) for y in range(size[1]) for h in range(size[2])],
                                   list(size), [], 2)

    def build_stadium(self, o):
        """StadiumStructure as its constructor leaves it: PopulationImpl and SpecialStationListenerImpl,
        a 30-day repeated onClock, the onNewYear one-shot, and the first scheduled game (Game with its
        onGameDate one-shot and OpponentTeam.OPPONENTS[0]). Pinned StadiumStructure.cs 78–125."""
        w, base, clock = self.w, at(o), self.clock
        population = w.new('freetrain.world.soccerstadium.PopulationImpl', _populs=10, _enters=10, _baseP=10)
        s = w.new('freetrain.world.soccerstadium.StadiumStructure', _strength=30, _popularity=30, stadiumName=w.string(o['name']),
                  teamName=w.string(o['team']), capacity=o['capacity'], type=w.contribution(o['contribution']), baseLocation=w.location(*base),
                  _population=population,
                  specialstationListener=w.new('freetrain.world.structs.SpecialStationListenerImpl', stations=w.new_array_list([]),
                                               location=w.location(*base), population=population))
        s['repeatHandler'] = clock.repeated(30 * 1440, s, 'onClock')
        clock.one_shot(o['newYearIn'], s, 'onNewYear')
        opponent = w.new('freetrain.world.soccerstadium.OpponentTeam', name=StrNode('ペカルタ泉台'), strength=0, popularity=10)
        game = w.new('freetrain.world.soccerstadium.Game', opponent=opponent, date=w.new('freetrain.world.Time', currentTime=clock.now + o['gameIn']),
                     stadium=s, _score=None, _audience=0, _returingAudience=10)
        clock.one_shot(o['gameIn'], game, 'onGameDate')
        s['futureGames'] = w.new_array_list([game])
        played = []
        for old in o.get('playedGames', []):
            date = clock.now - old['minutesAgo']
            audience = old['audience']
            returned = audience // 3 if old['minutesAgo'] >= 60 else 10
            old_opponent = w.new('freetrain.world.soccerstadium.OpponentTeam', name=StrNode(old['opponentName']),
                                 strength=old['opponentStrength'], popularity=old['opponentPopularity'])
            played_game = w.new('freetrain.world.soccerstadium.Game', opponent=old_opponent,
                                date=w.new('freetrain.world.Time', currentTime=date), stadium=s,
                                _score=StrNode(old['score']), _audience=audience, _returingAudience=returned)
            clock.one_shot(28 * 1440 - old['minutesAgo'], played_game, 'onTimeout')
            if old['minutesAgo'] < 60:
                clock.one_shot(60 - old['minutesAgo'], played_game, 'onStartAudienceReturn')
                population['_enters'] = audience // 3
            else:
                population['_populs'] = returned
                population['_enters'] = 10
            clock.one_shot(3 * 60 - old['minutesAgo'], played_game, 'onEndAudienceReturn')
            played.append(played_game)
        s['pastGames'] = w.new_array_list(played)
        self.structure_voxels('freetrain.world.structs.PThreeDimStructure+VoxelImpl', s, base, o['size'], o.get('fences'))

    # ------------------------------------------------------------ fleet

    def controllers(self):
        return self.w.root['trainControllers']['CollectionBase+list']

    @staticmethod
    def list_add(array_list, item):
        """ArrayList.Add: capacity 4 when empty, doubling when full; _version counts changes."""
        items, size = array_list['_items'], array_list['_size']
        if size == len(items.values):
            grow = 4 if size == 0 else size * 2
            items.values.extend([None] * (grow - size))
            items.lengths[0] = grow
        items.values[size] = item
        array_list['_size'] = size + 1
        array_list['_version'] += 1

    def train(self, name):
        group = self.w.root['rootTrainGroup']
        items = group['items']['CollectionBase+list']
        for t in items['_items'].values[:items['_size']]:
            if t.name == 'freetrain.world.rail.Train' and t['name'].value == name:
                return t
        raise ValueError(f'no train named {name}')

    def build_tat_controller(self, o):
        """TATTrainController with station handlers and junction rules, each Hashtable keyed by a boxed
        Location (hash x ^ y ^ z), assigned to the named trains."""
        w = self.w
        tat = 'freetrain.world.rail.tattc.'

        def mask(rule):
            return dict(month=rule.get('month', -1), day=rule.get('day', -1), dayOfWeek=rule.get('dayOfWeek', -1),
                        hour=rule.get('hour', -1), minutes=rule.get('minutes', -1))

        def rules(collection, kind, field, enum, items):
            nodes = [w.new(tat + kind, **{field: w.enum(enum, r['value'])}, **mask(r)) for r in items]
            return w.new(tat + collection, list=w.new_array_list(nodes))

        def key(loc):
            return w.struct('freetrain.world.Location', x=loc[0], y=loc[1], z=loc[2])

        stations = []
        for h in o.get('stations', []):
            kind = h['handler']
            if kind == 'pass':
                handler = w.new(tat + 'PassStationHandler')
            elif kind == 'fixed-duration':
                handler = w.new(tat + 'FixedDurationStationHandler', duration=w.struct('freetrain.world.TimeLength', totalMinutes=h['minutes']),
                                turnAround=int(h.get('turnAround', False)))
            else:
                handler = w.new(tat + 'AdvancedStationHandler', MIN_STOP_TIME=w.struct('freetrain.world.TimeLength', totalMinutes=h['minimumStop']),
                                rules=rules('AdvancedStationHandler+RuleCollection', 'AdvStationRule', 'action', tat + 'StationAction', h['rules']))
            stations.append((key(h['at']), handler, location_hash(*h['at'])))
        junctions = []
        for j in o.get('junctions', []):
            node = w.new(tat + 'Junction', location=w.location(*j['at']), defaultRoute=w.enum('freetrain.world.rail.JunctionRoute', j['defaultRoute']),
                         advancedRules=rules('Junction+RuleCollection', 'AdvJunctionRule', 'route', 'freetrain.world.rail.JunctionRoute', j['rules']))
            junctions.append((key(j['at']), node, location_hash(*j['at'])))
        controller = w.new(tat + 'TATTrainController', junctions=w.hashtable(junctions), stations=w.hashtable(stations), name=StrNode(o['name']))
        self.list_add(self.controllers(), controller)
        for name in o.get('trains', []):
            self.train(name)['controller'] = controller

    def build_manual_controller(self, o):
        w = self.w
        controller = w.new('freetrain.world.rail.manualtc.ManualTrainController', parent=w.contribution(o['contribution']), name=StrNode(o['name']))
        self.list_add(self.controllers(), controller)
        for name in o.get('trains', []):
            self.train(name)['controller'] = controller

    def build_train(self, o):
        """A train bought and not yet placed: state Unplaced, every car CarState.Unplaced, the simple
        controller, in the root group (Train(TrainGroup, int, TrainContribution) and TrainCar)."""
        w = self.w
        group = w.root['rootTrainGroup']
        existing = next(t for t in group['items']['CollectionBase+list']['_items'].values if t is not None and t.name == 'freetrain.world.rail.Train')
        train = w.new('freetrain.world.rail.Train', type=w.contribution(o['contribution']), boughtThisTrain=None,
                      __state=w.enum('freetrain.world.rail.Train+State', 0), name=StrNode(o['name']), controller=existing['controller'],
                      persistentStateListeners=None, passengerSourceState=None)
        train['TrainItem+_ownerGroup'] = group
        unplaced = self.unplaced()
        cars = [w.new('freetrain.world.rail.Train+TrainCar', parent=train, type=w.contribution(c), index=i, _state=unplaced)
                for i, c in enumerate(o['cars'])]
        train['cars'] = ArrayNode(7, CLASS, ('freetrain.world.rail.Train+TrainCar', CORE), cars, [len(cars)], [], 0)
        self.list_add(group['items']['CollectionBase+list'], train)

    def unplaced(self):
        """CarState.Unplaced is a singleton (CarState.unplacedState)."""
        for node in self.w.world.nodes():
            if isinstance(node, ClassNode) and node.name == 'freetrain.world.CarState+Unplaced':
                return node
        return self.w.new('freetrain.world.CarState+Unplaced')

    # ------------------------------------------------------------ development and accounts

    def station(self, name):
        stations = self.w.root['stations']['CollectionBase+list']
        for s in stations['_items'].values[:stations['_size']]:
            if s['_name'].value == name:
                return s
        raise ValueError(f'no station named {name}')

    @staticmethod
    def single_entry(table, key, value):
        """Hashtable.Add into an empty table: with one entry the written key and value order does not
        depend on the key's hash, so tables keyed by object identity can take exactly one."""
        require(not table['Keys'].values, 'identity-keyed table is not empty')
        table['Keys'] = ArrayNode(16, OBJECT, None, [key], [1])
        table['Values'] = ArrayNode(16, OBJECT, None, [value], [1])
        table['Version'] += 1

    def build_land_plan(self, o):
        """A station's development SearchPlan in its Build phase holding a LandPlan (DevelopmentAlgorithm
        .stationPlans[station], with the plan's ULV cached in ULVs[cube] by ULVFactory.create). Pinned
        DevelopmentAlgorithm.cs 138–176, LandPlan.cs. SearchPlan.finalPrice is written as Int64, the
        stable declaration (the 0.4 city's Int32 is an older layout: FIXTURE-F03)."""
        w = self.w
        dev = w.root['devalgo']
        loc, size = at(o), o['size']
        cube = w.new('freetrain.world.Cube', corner=w.location(*loc), sx=size[0], sy=size[1], sz=0)
        ulv = w.new('freetrain.world.development.ULV', landValue=o['landValue'], entityValue=o['entityValue'])
        self.single_entry(dev['ULVs'], cube, ulv)
        plan = w.new('freetrain.world.development.LandPlan', contrib=w.contribution(o['contribution']), loc=w.location(*loc),
                     size=w.struct('freetrain.world.SIZE', x=size[0], y=size[1]), ulv=ulv)
        station = self.station(o['station'])
        search = w.new('freetrain.world.development.SearchPlan', target=station, dev=dev, strength=o['strength'], vie=o['vie'],
                       phase=w.enum('freetrain.world.development.SearchPlan+Phase', 4),
                       work=ArrayNode(15, PRIMITIVE, 8, tuple(o['work']), [4]), scaning=w.location(*loc), finalPrice=o['finalPrice'], plan=plan)
        self.single_entry(dev['stationPlans'], station, search)

    def build_debt(self, o):
        """new Debt(amount, due, genre): AccountManager.addDebt (Set.add, _totalDebts += amount) and a
        one-shot onDue at the due time. Pinned Debt.cs."""
        w = self.w
        account = w.root['account']
        due = self.clock.now + o['dueIn']
        debt = w.new('freetrain.world.accounting.Debt', amount=o['amount'], due=w.new('freetrain.world.Time', currentTime=due),
                     genre=w.contribution(o['genre']))
        self.single_entry(account['debts']['core'], debt, debt)
        account['_totalDebts'] += o['amount']
        self.clock.one_shot(o['dueIn'], debt, 'onDue')

    # ------------------------------------------------------------ stations

    def build_bell(self, o):
        w = self.w
        for node in w.world.nodes():
            if isinstance(node, ClassNode) and node.name in ('freetrain.world.rail.FatPlatform', 'freetrain.world.rail.ThinPlatform'):
                loc = node['location']
                if (loc['x'], loc['y'], loc['z']) == at(o):
                    node['bellSound'] = w.contribution(o['contribution'])
                    return
        raise ValueError(f'no platform at {o["at"]}')


# ------------------------------------------------------------------------------------------ export

LIMITS = [
    'Controlled evidence: a port world written as an ExAV 2.1.1.12 save by a test-only exporter, not by ExAV. It does not close STRETCH-STABLE-SAVES.',
    'Layouts of classes in the owner\'s stable samples are copied from them; classes only the 0.4 city holds keep their 0.4 layout (no reviewed 0.4 → stable difference applies to them); classes no sample holds follow the pinned source in BinaryFormatter order, which reflection order matched for every sample-measured type checked.',
    'Member types follow the first instance written (runtime type, or the declared type when null), as the CLR writes them.',
    'Plugin assembly versions are synthetic (pinned major.minor with the stable samples\' build stamp); the importer identifies the profile by layout signatures and FreeTrain.Core 2.1.1.12, never by plugin versions.',
    'Hashtables keyed by Location are written in emulated .NET 2.0 bucket order; tables keyed by object identity (station listener sets, the subsidiary market) are not extended: new listeners reach no station and new subsidiaries are owned.',
    'Objects are placed where the base world is empty; the base world keeps every object, timer and random state it had.',
]


FINDINGS = [
    dict(id='FIXTURE-F01', finding='Lifting every real binary sample to an object graph and writing it in the CLR ObjectWriter\'s order gives back its bytes exactly (0.4 city 1,289,451 records, 0.6.2, both 2.1.1.12 saves, the Mono fixture).',
         consequence='Fixtures carry the CLR\'s IDs, record order, libraries and metadata reuse for their graphs.'),
    dict(id='FIXTURE-F02', finding='.NET 2.0 GetSerializableMembers applied to the pinned source reproduces the member list of all 86 sample-measured types with a source declaration.',
         consequence='Source-derived layouts follow the source in BinaryFormatter order; --source-root re-checks them.'),
    dict(id='FIXTURE-F03', finding='SearchPlan.finalPrice is Int32 in the 0.4 city and long in the stable source; P10-03 rejected a stable SearchPlan as unknownLayout.',
         consequence='Fixed: source-derived stable SearchPlan variant and a reviewed widen rule (14 adapters).'),
    dict(id='FIXTURE-F04', finding='At the P10-07a handoff, Game.onGameDate, StadiumStructure.onNewYear, the stadium\'s repeated onClock and Debt.onDue were unreviewed clock handlers.',
         consequence='P10-08 maps stadium game and season handlers; Debt.onDue remains reported as unreviewed code.'),
    dict(id='FIXTURE-F05', finding='The P10-04 mapper did not read SpecialStationListenerImpl; the cascade silently cleared every kept stadium\'s special listener.',
         consequence='Fixed: special listeners are model listeners (Special) held by their stadium; 32 source-derived types.'),
    dict(id='FIXTURE-F06', finding='No indexed optional suite holds a departure bell.',
         consequence='The missing-bell case uses a synthetic unknown ID, as do one land ID, the accounting genre and the code type.'),
    dict(id='FIXTURE-F07', finding='Bundled {1CEA6341-…} is the fence remover; revalidation refuses it in a fence slot.',
         consequence='Fixtures use the placeable {3C004934-…}-0.'),
    dict(id='FIXTURE-F08', finding='Fixture layouts copy 0.4 or source evidence.',
         consequence='They do not replace NoStableLayout or source-derived evidence in the profile table; only real stable samples can.'),
    dict(id='FIXTURE-F09', finding='Hashtables keyed by object identity have no reproducible bucket order.',
         consequence='Fixtures never extend a non-empty one: listeners reach no station, subsidiaries are owned, the debt and search plan go into empty tables.'),
]


def load_spec(spec_id):
    path = FIXTURES / f'{spec_id}.spec.json'
    raw = path.read_bytes()
    return json.loads(raw), sha256(raw)


def export(spec, layouts04):
    """Write one fixture: (bytes, class evidence used)."""
    _, base = load_graphs(spec['base'])
    _, buildings = load_graphs(BUILDINGS)
    templates = Templates([('exav-2.1.1.12', base), ('exav-2.1.1.12-buildings', buildings)], layouts04)
    w = World(base, templates)
    w.root['name'] = StrNode(spec['worldName'])
    builder = Builder(w)
    for o in spec['objects']:
        builder.run(o)
    data = graph.write(base)
    used = {name: templates.evidence[name] for name in sorted(templates.used) if not templates.evidence[name].startswith('stable-sample')}
    return data, used


def reserialize_gate():
    """Every real binary sample present re-serializes from its object graph byte for byte."""
    results = []
    for sha, (label, local) in KNOWN_SAMPLES.items():
        path = ROOT / local
        if not path.is_file():
            print(f'skipped: sample absent: {local}')
            continue
        data = path.read_bytes()
        require(sha256(data) == sha, f'{local} is not the reviewed {label} sample')
        document = codec.decode(data)
        require(graph.write(graph.lift(document), document.wrapper) + document.trailing == data, f'{label} does not re-serialize byte for byte')
        results.append(dict(label=label, sampleSha256=sha, sampleBytes=len(data), reserialized='byte-exact'))
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--check', action='store_true', help='verify only; write nothing')
    parser.add_argument('--source-root', help='pinned ExAV archive: check the source-derived layouts and declared types')
    args = parser.parse_args()
    record = json.loads(RECORD.read_text(encoding='utf-8')) if RECORD.exists() else {}

    # Gate 1: the CLR-order re-serializer reproduces every real binary sample.
    gate = {r['sampleSha256']: r for r in record.get('reserializeGate', [])}
    for r in reserialize_gate():
        if args.check and r['sampleSha256'] in gate:
            require(gate[r['sampleSha256']] == r, 'Re-serialize gate drift: ' + r['label'])
        gate[r['sampleSha256']] = r
    require({r['label'] for r in gate.values()} >= {'exav-2.1.1.12', 'exav-2.1.1.12-buildings'}, 'Stable samples missing from the gate')

    # The committed 0.4 layouts equal the 0.4 sample's, when present.
    layouts_doc = json.loads(LAYOUTS_04.read_text(encoding='utf-8'))
    g04 = sample_04()
    if g04 is not None:
        _, base = load_graphs(BASE)
        _, buildings = load_graphs(BUILDINGS)
        measured = extract_04_layouts(g04, stable_class_names(base, buildings))
        require(measured == layouts_doc['layouts'], 'layouts-exav-0.4.json differs from the 0.4 sample (regenerate)')
    else:
        print('skipped: 0.4 layouts not re-measured (sample absent); using the committed extract')
    require(layouts_doc['sourceSha256'] == SAMPLE_04[0], 'layouts-exav-0.4.json is not from the reviewed 0.4 sample')

    if args.source_root:
        check_source(Path(args.source_root))

    fixtures = []
    for spec_id in SPECS:
        spec, spec_sha = load_spec(spec_id)
        require(spec['id'] == spec_id, f'spec id {spec["id"]}')
        data, used = export(spec, layouts_doc['layouts'])
        out = FIXTURES / f'{spec_id}.ftgd'
        if args.check:
            require(out.is_file() and out.read_bytes() == data, f'{out.name} differs from its export (regenerate)')
        else:
            out.write_bytes(data)
        fixtures.append(dict(id=spec_id, spec=str((FIXTURES / f'{spec_id}.spec.json').relative_to(ROOT)), specSha256=spec_sha,
                             fixture=str(out.relative_to(ROOT)), bytes=len(data), sha256=sha256(data), base=spec['base'],
                             objects=len(spec['objects']), kinds=sorted({o['kind'] for o in spec['objects']}), classes=used))

    document = dict(schemaVersion=1, slice='P10-07a', exporter='scripts/export-legacy-fixtures.py', graph='scripts/parity_nrbf_graph.py',
                    codec='scripts/parity_nrbf_writer.py', status='controlled evidence; does not close STRETCH-STABLE-SAVES',
                    reserializeGate=[gate[h] for h in KNOWN_SAMPLES if h in gate],
                    layouts04=dict(path=str(LAYOUTS_04.relative_to(ROOT)), sha256=sha256(LAYOUTS_04.read_bytes()), classes=len(layouts_doc['layouts'])),
                    assemblies=dict(core=CORE, stamp=STABLE_STAMP, plugins={k: stable_assembly(k) for k in sorted(PLUGIN_VERSIONS)}),
                    limits=LIMITS, findings=FINDINGS, fixtures=fixtures)
    if args.check:
        require(record == document, 'Fixture record drift (re-run without --check)')
    else:
        RECORD.write_text(json.dumps(document, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(dict(reserialized=len(gate), fixtures=[(f['id'], f['bytes']) for f in fixtures])))


def check_source(root):
    """--source-root: source-derived member lists and declared types equal the pinned source."""
    import parity_exav_fields as fields
    tree = fields.SourceTree(root)
    for name, (_, members) in SOURCE_DERIVED.items():
        derived = [m for m, _, _ in tree.members(name)]
        require(derived == [m for m, _ in members], f'{name}: source members {derived}')
        for (member, spec), (_, field, _) in zip(members, tree.members(name)):
            kind, extra, declared = spec
            text = field.type_text.split('.')[-1]
            if kind == PRIMITIVE:
                require(PRIMITIVE_TEXT.get(text) == extra, f'{name}.{member}: declared {field.type_text}, layout kind {extra}')
            elif kind == STRING:
                require(text == 'string', f'{name}.{member}: declared {field.type_text}, layout string')
            elif kind == PRIMITIVE_ARRAY:
                require(text.endswith('[]') and PRIMITIVE_TEXT.get(text[:-2]) == extra, f'{name}.{member}: declared {field.type_text}, layout {extra}[]')
            else:
                simple = (declared[1][0] if declared[0] == CLASS else declared[1]).split('.')[-1].split('+')[-1]
                require(text == simple or (text, simple) in SOURCE_TYPE_ALIASES, f'{name}.{member}: declared {field.type_text}, layout {simple}')
    for name, (_, kind, path, underlying) in SOURCE_ENUMS.items():
        text = fields.strip(fields.git_show(root, path))
        simple = name.split('.')[-1]
        require(f'enum {simple} : {underlying}' in ' '.join(text.split()), f'{name}: no enum {simple} : {underlying} in {path}')
        require({'int': 8, 'byte': 2, 'short': 7, 'long': 9}[underlying] == kind, f'{name}: underlying {underlying}')
    # Every 0.4-sample class a fixture writes: the stable source declares the same members in the same
    # order, with the same primitive types, except the reviewed SOURCE_ADJUSTED members (FIXTURE-F03).
    layouts04 = {e['name']: e for e in json.loads(LAYOUTS_04.read_text(encoding='utf-8'))['layouts']}
    used04 = sorted({name for f in json.loads(RECORD.read_text(encoding='utf-8'))['fixtures'] for name, evidence in f['classes'].items()
                     if evidence.startswith('exav-0.4-sample')})
    for name in used04:
        entry = layouts04[name]
        if name.startswith('System.') or entry['members'] == ['value__']:
            continue  # library value types and enums (P10-03 pins the enum declarations)
        members = tree.members(name)
        require([m for m, _, _ in members] == entry['members'], f'{name}: stable source members differ from the 0.4 layout')
        for (member, field, _), kind, extra in zip(members, entry['types'], entry['extras']):
            if kind != PRIMITIVE:
                continue
            adjusted = SOURCE_ADJUSTED.get((name, member))
            declared = PRIMITIVE_TEXT.get(field.type_text)
            require(declared is not None, f'{name}.{member}: primitive declared as {field.type_text}')
            require(declared == (adjusted[1] if adjusted else extra), f'{name}.{member}: stable declares {field.type_text}, 0.4 wrote kind {extra}')
            require(adjusted is None or extra != adjusted[1], f'{name}.{member}: SOURCE_ADJUSTED no longer needed')
    for (name, member), declared in DECLARED.items():
        field = next(f for m, f, _ in tree.members(name) if m == member)
        simple = (declared[1][0] if declared[0] == CLASS else declared[1]).split('.')[-1].split('+')[-1]
        require(field.type_text.split('.')[-1] == simple, f'{name}.{member}: declared {field.type_text}, table {simple}')
    print('source: source-derived layouts and declared types match the pinned tree')


# C# primitive keywords → PrimitiveTypeEnumeration.
PRIMITIVE_TEXT = {'int': 8, 'long': 9, 'bool': 1, 'byte': 2, 'double': 6, 'short': 7, 'sbyte': 10, 'float': 11, 'char': 3}

# A member's layout records the class ExAV writes, which differs from the C# field type where the
# field is a contribution type (written as Contribution+ReferenceImpl), a delegate (ClockHandler
# fields are written as DelegateSerializationHolder when set) or an interface/base.
SOURCE_TYPE_ALIASES = {
    ('ForestBuilder', 'ReferenceImpl'), ('RiceFieldBuilder', 'ReferenceImpl'), ('VinylHouseBuilder', 'ReferenceImpl'),
    ('DummyCarContribution', 'ReferenceImpl'), ('RoadAccessoryContribution', 'ReferenceImpl'), ('TrainControllerContribution', 'ReferenceImpl'),
    ('VarHeightBuildingContribution', 'ReferenceImpl'), ('HalfVoxelContribution', 'ReferenceImpl'), ('FixedSizeStructureContribution', 'ReferenceImpl'),
    ('Direction', 'ReferenceImpl'), ('AccountGenre', 'ReferenceImpl'), ('LandBuilderContribution', 'ReferenceImpl'),
}


if __name__ == '__main__':
    try:
        main()
    except (ValueError, GraphError, codec.CodecError) as error:
        sys.exit(f'error: {error}')
