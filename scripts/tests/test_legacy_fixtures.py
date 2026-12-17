"""P10-07a: CLR-order NRBF graph writer, .NET Hashtable emulation and the synthetic stable fixtures."""
import importlib.util
import json
from pathlib import Path
import sys
import unittest
from unittest import mock

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('export_legacy_fixtures', SCRIPTS / 'export-legacy-fixtures.py')
exporter = importlib.util.module_from_spec(spec)
spec.loader.exec_module(exporter)
import parity_nrbf_graph as g  # noqa: E402
import parity_nrbf_writer as w  # noqa: E402

ROOT = SCRIPTS.parent
STABLE = ROOT / 'tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd'
BUILDINGS = ROOT / 'tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd'
MONO = ROOT / 'tests/fixtures/legacy-reader/mono-graph.ftgd'


def graphs(path):
    return g.lift(w.decode(path.read_bytes()))


class GraphWriter(unittest.TestCase):
    def test_committed_saves_reserialize_from_their_object_graph(self):
        # IDs, record order, libraries, metadata reuse and null runs are all made again, as the CLR makes them.
        for path in (STABLE, BUILDINGS, MONO):
            raw = path.read_bytes()
            document = w.decode(raw)
            self.assertEqual(g.write(g.lift(document), document.wrapper), raw, path.name)

    def test_lift_drops_ids_and_shares_objects(self):
        world = graphs(STABLE)[1]
        nodes = world.nodes()
        self.assertIs(nodes[0], world.root)
        self.assertEqual(world.root.name, 'freetrain.world.World')
        # A rail road and its voxel reference each other: one object each, not copies.
        voxel = next(n for n in nodes if isinstance(n, g.ClassNode) and n.name == 'freetrain.world.TrafficVoxel')
        self.assertIs(voxel['_railRoad']['voxel'], voxel)
        self.assertTrue(voxel['AbstractVoxelImpl+loc'].value_type)

    def test_a_change_reaches_the_written_graph(self):
        # The graph is written again from the changed objects, record for record.
        before = g.serialize(graphs(STABLE)[1])
        world = graphs(STABLE)[1]
        world.root['name'] = g.StrNode('renamed')
        after = g.serialize(world)
        self.assertEqual(len(before.records), len(after.records))
        name_slot = world.root.layout.index('name')
        self.assertEqual(after.records[0].values[name_slot].value, 'renamed')

    def test_first_instance_decides_member_types(self):
        layout = g.Layout('Sample', 'Lib, Version=1.0.0.0', ['a'], [g.CLASS], [('Declared', 'Lib, Version=1.0.0.0')],
                          [(g.CLASS, ('Declared', 'Lib, Version=1.0.0.0'))])
        child = g.ClassNode(g.Layout('Runtime', 'Lib, Version=1.0.0.0', [], [], []), [])
        first, second = g.ClassNode(layout, [child]), g.ClassNode(layout, [None])
        root = g.ClassNode(g.Layout('Root', None, ['x', 'y'], [g.OBJECT, g.OBJECT], [None, None]), [first, second])
        records = g.serialize(g.Graph(root)).records
        written = next(r for r in records if isinstance(r, w.ClassRecord) and r.layout and r.layout.name == 'Sample')
        self.assertEqual(written.layout.extras[0]['name'], 'Runtime')
        reused = next(r for r in records if isinstance(r, w.ClassRecord) and r.layout is None and r.object_id != written.object_id
                      and r.metadata_id == written.object_id)
        self.assertIsNotNone(reused)
        # Null in the first instance: the declared type, which must be known.
        first.values[0] = None
        self.assertEqual(next(r for r in g.serialize(g.Graph(root)).records if r.layout and r.layout.name == 'Sample').layout.extras[0]['name'],
                         'Declared')
        layout.declared[0] = None
        with self.assertRaises(g.GraphError):
            g.serialize(g.Graph(root))

    def test_null_runs_follow_the_array_shape(self):
        single = g.ArrayNode(16, g.OBJECT, None, [None, None, None, g.StrNode('x')] + [None] * 300, [304])
        rect = g.ArrayNode(7, g.OBJECT, None, [None, None, g.StrNode('y'), None], [2, 2], [], 2)
        root = g.ClassNode(g.Layout('Root', None, ['a', 'b'], [g.OBJECT, g.OBJECT], [None, None]), [single, rect])
        records = {r.object_id: r for r in g.serialize(g.Graph(root)).records if isinstance(r, w.ArrayRecord)}
        kinds = [type(v).__name__ + (str(v.count) if isinstance(v, w.NullRun) else '') for v in records[2].values]
        self.assertEqual(kinds, ['NullRun3', 'StringRecord', 'NullRun300'])
        self.assertTrue(records[2].values[2].wide)
        self.assertEqual([type(v).__name__ for v in records[3].values], ['Null', 'Null', 'StringRecord', 'Null'])


class Hashtable(unittest.TestCase):
    def test_bucket_order_and_growth(self):
        table = exporter.NetHashtable()
        keys = [(x, 0, 2) for x in range(9)]
        for k in keys:
            table.add(k, None, exporter.location_hash(*k))
        # 11 buckets hold 7 (load 0.72); the eighth add rehashes to GetPrime(22) = 23.
        self.assertEqual(len(table.buckets), 23)
        self.assertEqual(table.version, 10)
        # Written from the last bucket down; without collisions that is descending hash % 23.
        order = [e[0] for e in table.entries()]
        self.assertEqual(order, sorted(keys, key=lambda k: exporter.location_hash(*k) % 23, reverse=True))

    def test_collisions_probe_with_the_second_hash(self):
        table = exporter.NetHashtable()
        table.add('a', 1, 5)
        table.add('b', 2, 16)  # 16 % 11 == 5: probes 5 + (1 + ((16 >> 5) + 1) % 10) = 7
        self.assertEqual([e[0] for e in table.entries()], ['b', 'a'])


class Fixtures(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.record = json.loads(exporter.RECORD.read_text(encoding='utf-8'))
        cls.layouts = json.loads(exporter.LAYOUTS_04.read_text(encoding='utf-8'))['layouts']

    def test_fixtures_regenerate_to_their_committed_bytes(self):
        for fixture in self.record['fixtures']:
            spec_doc, spec_sha = exporter.load_spec(fixture['id'])
            self.assertEqual(spec_sha, fixture['specSha256'])
            data, used = exporter.export(spec_doc, self.layouts)
            self.assertEqual(exporter.sha256(data), fixture['sha256'], fixture['id'])
            self.assertEqual((ROOT / fixture['fixture']).read_bytes(), data)
            self.assertEqual(used, fixture['classes'])

    def test_fixtures_decode_with_the_review_reader(self):
        import parity_nrbf
        for fixture in self.record['fixtures']:
            streams = parity_nrbf.Reader((ROOT / fixture['fixture']).read_bytes()).streams()
            types = {n['type'] for n in streams[1]['nodes'].values() if n.get('kind') == 'class'}
            self.assertIn('freetrain.world.World', types)

    def test_evidence_is_labelled(self):
        allowed = {'exav-0.4-sample', 'exav-0.4-sample, source-adjusted', 'source-derived', 'source-derived-enum', 'library-derived',
                   'synthetic-unknown-type'}
        for fixture in self.record['fixtures']:
            self.assertLessEqual(set(fixture['classes'].values()), allowed)
        self.assertEqual(self.record['status'], 'controlled evidence; does not close STRETCH-STABLE-SAVES')

    def test_placement_refuses_occupied_and_off_ground_voxels(self):
        spec_doc, _ = exporter.load_spec('exav-2.1.1.12-synthetic-port')
        for bad in ({'kind': 'static-land', 'at': [47, 27, 2], 'contribution': 'x'},     # the track
                    {'kind': 'static-land', 'at': [90, 70, 5], 'contribution': 'x'},     # above ground
                    {'kind': 'signal', 'at': [90, 70, 2], 'contribution': 'x', 'direction': 0},   # no track
                    {'kind': 'mystery'}):
            broken = dict(spec_doc, objects=[bad])
            with self.assertRaises(ValueError, msg=str(bad)):
                exporter.export(broken, self.layouts)

    def test_check_passes_without_the_untracked_samples(self):
        # The 0.4 and 0.6.2 cities are untracked: their gate rows and the 0.4 layouts come from the commit.
        absent = {sha: (label, 'tmp/absent-' + label) if label in ('exav-0.4', 'exav-0.6.2') else (label, path)
                  for sha, (label, path) in exporter.KNOWN_SAMPLES.items()}
        with mock.patch.object(exporter, 'KNOWN_SAMPLES', absent), \
                mock.patch.object(exporter, 'SAMPLE_04', (exporter.SAMPLE_04[0], 'tmp/absent-exav-0.4')), \
                mock.patch.object(sys, 'argv', ['export-legacy-fixtures.py', '--check']):
            exporter.main()

    def test_stable_plugin_versions(self):
        self.assertEqual(exporter.stable_assembly('FreeTrain.RailSignal, Version=1.0.3255.7471, Culture=neutral, PublicKeyToken=null'),
                         'FreeTrain.RailSignal, Version=1.0.3942.32433, Culture=neutral, PublicKeyToken=null')
        self.assertEqual(exporter.stable_assembly('FreeTrain.TATTrainController, Version=1.0.3255.7469'),
                         'FreeTrain.TATTrainController, Version=2.0.3942.32433, Culture=neutral, PublicKeyToken=null')
        self.assertEqual(exporter.stable_assembly('FreeTrain.Core, Version=0.4.3255.7465'), exporter.CORE)
        with self.assertRaises(ValueError):
            exporter.stable_assembly('Unknown.Plugin, Version=1.0.0.0')


if __name__ == '__main__':
    unittest.main()
