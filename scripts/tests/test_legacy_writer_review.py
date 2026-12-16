"""P10-02a tier 1: lossless NRBF codec, round-trip gate and 0.4 → stable layout review."""
import copy
import importlib.util
import json
from pathlib import Path
import struct
import sys
import unittest

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('legacy_writer_review', SCRIPTS / 'review-legacy-writer.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)
import parity_nrbf  # noqa: E402
import parity_nrbf_writer as w  # noqa: E402

FIXTURES = SCRIPTS.parent / 'tests/fixtures'
MONO = FIXTURES / 'legacy-reader/mono-graph.ftgd'
STABLE = FIXTURES / 'legacy-samples/exav-2.1.1.12.ftgd'
BUILDINGS = FIXTURES / 'legacy-samples/exav-2.1.1.12-buildings.ftgd'


def small_document(name='x', values=(1, 2, 3)):
    """Two graphs: a string, then a class with a primitive, a string, a null and an int array."""
    library = w.Library(2, 'FreeTrain.Core, Version=2.1.1.12, Culture=neutral, PublicKeyToken=null')
    layout = w.ClassLayout('freetrain.world.Sample', ['n', 's', 'o', 'a'], [w.PRIMITIVE, w.STRING, w.OBJECT, w.PRIMITIVE_ARRAY],
                           [8, None, None, 8], 2)
    root = w.ClassRecord(1, layout, [7, w.StringRecord(3, name), w.Null(), w.Ref(4)], libraries=[library])
    array = w.ArrayRecord(15, 4, w.PRIMITIVE, 8, tuple(values), [len(values)])
    return w.Document(b'UC', [w.Stream(1, -1, 1, 0, [w.StringRecord(1, 'bgm')]), w.Stream(1, -1, 1, 0, [root, array])])


class Codec(unittest.TestCase):
    def test_committed_samples_and_mono_fixture_round_trip(self):
        for path in (MONO, STABLE, BUILDINGS):
            raw = path.read_bytes()
            self.assertEqual(w.encode(w.decode(raw)), raw, path.name)

    def test_encoded_documents_read_back_through_the_review_reader(self):
        raw = w.encode(small_document())
        streams = parity_nrbf.Reader(raw).streams()
        root = streams[1]['nodes'][1]
        self.assertEqual(root['type'], 'freetrain.world.Sample')
        self.assertEqual([m['value'] for m in root['members']], [7, dict(ref=3), None, dict(ref=4)])
        self.assertEqual(streams[1]['nodes'][4]['primitiveValues'], [1, 2, 3])
        self.assertEqual(w.decode(raw), small_document())

    def test_tree_changes_reach_the_bytes(self):
        base = w.encode(small_document())
        self.assertNotEqual(w.encode(small_document(name='y')), base)
        self.assertNotEqual(w.encode(small_document(values=(1, 2, 4))), base)

    def test_string_lengths_use_minimal_seven_bit_prefixes(self):
        for size, prefix in ((127, b'\x7f'), (128, b'\x80\x01'), (16383, b'\xff\x7f'), (16384, b'\x80\x80\x01')):
            raw = w.encode(small_document(name='a' * size))
            self.assertIn(b'\x06\x03\x00\x00\x00' + prefix + b'a' * size, raw)
            self.assertEqual(w.decode(raw).streams[1].records[0].values[1].value, 'a' * size)

    def test_null_runs_keep_their_record_kind(self):
        layout = w.ClassLayout('A', ['o'], [w.OBJECT_ARRAY], [None], 2)
        for run, marker in ((w.NullRun(3), b'\x0d\x03'), (w.NullRun(3, wide=True), b'\x0e\x03\x00\x00\x00')):
            array = w.ArrayRecord(16, 4, w.OBJECT, None, [w.Null(), run], [4])
            document = w.Document(b'UC', [w.Stream(1, -1, 1, 0, [w.Null()]), w.Stream(1, -1, 1, 0, [
                w.ClassRecord(1, layout, [w.Ref(4)], libraries=[w.Library(2, 'L')]), array])])
            raw = w.encode(document)
            self.assertIn(marker, raw)
            self.assertEqual(w.decode(raw), document)

    def test_class_reuse_and_float_bits_survive(self):
        layout = w.ClassLayout('freetrain.world.Point', ['x'], [w.PRIMITIVE], [6], 2)
        nan = struct.unpack('<d', bytes.fromhex('010000000000f87f'))[0]
        first = w.ClassRecord(1, layout, [w.Ref(-2)], libraries=[w.Library(2, 'L')])
        first.layout = w.ClassLayout('freetrain.world.Holder', ['p'], [w.CLASS], [dict(name='freetrain.world.Point', libraryId=2)], 2)
        document = w.Document(b'UC', [w.Stream(1, -1, 1, 0, [w.Null()]), w.Stream(1, -1, 1, 0, [
            first, w.ClassRecord(-2, layout, [-0.0]), w.ClassRecord(-3, None, [nan], metadata_id=-2)])])
        raw = w.encode(document)
        self.assertIn(bytes.fromhex('010000000000f87f'), raw)
        self.assertIn(b'\x01\xfd\xff\xff\xff\xfe\xff\xff\xff', raw)  # ClassWithId -3 → metadata -2
        self.assertEqual(w.encode(w.decode(raw)), raw)

    def test_trailing_bytes_are_kept(self):
        raw = w.encode(small_document()) + b'old tail'
        document = w.decode(raw)
        self.assertEqual(document.trailing, b'old tail')
        self.assertEqual(w.encode(document), raw)

    def test_malformed_input_is_rejected(self):
        raw = w.encode(small_document())
        for cut in (3, 20, len(raw) - 1):
            with self.assertRaises(w.CodecError):
                w.decode(raw[:cut])
        with self.assertRaisesRegex(w.CodecError, 'unsupportedRecord:2'):
            w.decode(raw[:19] + b'\x02' + raw[20:])
        with self.assertRaisesRegex(w.CodecError, 'memberCount'):
            broken = small_document()
            broken.streams[1].records[0].values.pop()
            w.encode(broken)


class Review(unittest.TestCase):
    def test_round_trip_counts_every_record_kind(self):
        _, result = review.round_trip(STABLE.read_bytes())
        self.assertEqual(result['reencodedSha256'], '1465fdca1a29773356307e6bea503cb4eab88fc11a5ab4e96838f0f16da00c55')
        self.assertEqual(result['recordKinds']['Library'], 4)  # Core, StockMarket and Bank (graph 2), Core (graph 1)

    def test_committed_record_matches_the_committed_samples(self):
        document = json.loads(review.RECORD.read_text(encoding='utf-8'))
        by_sha = {s['sampleSha256']: s for s in document['samples']}
        for path in (STABLE, BUILDINGS):
            raw = path.read_bytes()
            entry = by_sha[review.hashlib.sha256(raw).hexdigest()]
            _, result = review.round_trip(raw)
            self.assertEqual({k: entry[k] for k in result}, result)

    def test_layout_differences_must_be_reviewed(self):
        stable = review.layouts(w.decode(STABLE.read_bytes()))
        baseline = copy.deepcopy(stable)
        baseline['freetrain.world.rail.SingleRailRoad']['members'].append('extra')
        with self.assertRaisesRegex(ValueError, 'Unreviewed'):
            review.compare(baseline, stable)

    def test_declared_type_change_cannot_pass_as_runtime_type(self):
        stable = review.layouts(w.decode(STABLE.read_bytes()))
        baseline = copy.deepcopy(stable)
        group = baseline['freetrain.world.rail.TrainGroup']
        index = group['members'].index('name')
        group['types'][index] = w.OBJECT
        saved = dict(review.LAYOUT_DIFFERENCES)
        try:
            review.LAYOUT_DIFFERENCES.clear()
            review.LAYOUT_DIFFERENCES['freetrain.world.rail.TrainGroup'] = ('runtime-type', 'test')
            with self.assertRaisesRegex(ValueError, 'Member kind change'):
                review.compare(baseline, stable)
        finally:
            review.LAYOUT_DIFFERENCES.clear()
            review.LAYOUT_DIFFERENCES.update(saved)

    def test_committed_comparison_is_fully_reviewed(self):
        comparison = json.loads(review.RECORD.read_text(encoding='utf-8'))['layoutComparison']
        self.assertEqual({d['type'] for d in comparison['differing']}, set(review.LAYOUT_DIFFERENCES))
        self.assertEqual(comparison['identical'] + len(comparison['differing']), comparison['sharedTypes'])
        kinds = {d['type']: d['kind'] for d in comparison['differing']}
        self.assertEqual(kinds['freetrain.world.terrain.MountainVoxel'], 'field')
        self.assertEqual(kinds['freetrain.world.rail.TrainGroup'], 'runtime-type')


if __name__ == '__main__':
    unittest.main()
