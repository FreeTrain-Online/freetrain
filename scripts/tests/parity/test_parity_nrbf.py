"""Record and resource boundaries of the inert NRBF reader."""
from pathlib import Path
import struct
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import parity_nrbf as nrbf


def i(value):
    return struct.pack('<i', value)


def string(value):
    raw = value.encode('utf-8')
    if len(raw) >= 128:
        raise ValueError('Test helper only supports short strings')
    return bytes([len(raw)]) + raw


def stream(body, root=1):
    return b'\0' + i(root) + i(-1) + i(1) + i(0) + body + b'\x0b'


def two(body, second=None):
    return b'UC' + stream(body) + stream(second if second is not None else b'\x06' + i(1) + string('駅'))


def system_class(object_id, name, names, types, extras=b'', values=b''):
    return b'\x04' + i(object_id) + string(name) + i(len(names)) + b''.join(map(string, names)) + bytes(types) + extras + values


class InertRecordReader(unittest.TestCase):
    def test_two_streams_reset_object_ids_and_preserve_utf8(self):
        data = two(b'\x06' + i(1) + string('データ０１'))
        streams = nrbf.Reader(data).streams()
        self.assertEqual(2, len(streams))
        self.assertEqual('データ０１', streams[0]['nodes'][1]['value'])
        self.assertEqual('駅', streams[1]['nodes'][1]['value'])
        self.assertEqual(len(data), streams[-1]['endOffset'])
        self.assertEqual(streams[0]['endOffset'], streams[1]['offset'])

    def test_forward_shared_and_cyclic_references_are_data(self):
        body = system_class(1, 'Node', ['next', 'again'], [2, 2],
                            values=b'\x09' + i(2) + b'\x09' + i(2))
        body += system_class(2, 'Node', ['next'], [2], values=b'\x09' + i(1))
        result = nrbf.Reader(two(body)).streams()[0]
        self.assertEqual([{'ref': 2}, {'ref': 2}], [m['value'] for m in result['nodes'][1]['members']])
        self.assertEqual({'ref': 1}, result['nodes'][2]['members'][0]['value'])
        self.assertEqual(2, result['referencedObjectIds'])

    def test_duplicate_field_names_keep_ordinal_and_negative_value_type_ids(self):
        body = system_class(1, 'Derived', ['type', 'type'], [0, 0], b'\x08\x08', i(4) + i(10))
        body += system_class(-2, 'Point', ['x', 'y'], [0, 0], b'\x08\x08', i(-1) + i(3))
        result = nrbf.Reader(two(body)).streams()[0]
        fields = result['nodes'][1]['members']
        self.assertEqual([('type', 4), ('type', 10)], [(v['name'], v['value']) for v in fields])
        self.assertEqual(-1, result['nodes'][-2]['members'][0]['value'])

    def test_classwithid_reuses_metadata_without_reusing_identity(self):
        body = system_class(1, 'Counter', ['count'], [0], b'\x08', i(7))
        body += b'\x01' + i(2) + i(1) + i(11)
        nodes = nrbf.Reader(two(body)).streams()[0]['nodes']
        self.assertEqual(7, nodes[1]['members'][0]['value'])
        self.assertEqual(11, nodes[2]['members'][0]['value'])

    def test_rank_lower_bounds_and_null_runs_stay_compact(self):
        # RectangularOffset object array: 2x3, lower bounds -2 and 5.
        body = b'\x07' + i(1) + b'\x05' + i(2) + i(2) + i(3) + i(-2) + i(5) + b'\x02\x0d\x06'
        node = nrbf.Reader(two(body)).streams()[0]['nodes'][1]
        self.assertEqual(([2, 3], [-2, 5], {}), (node['lengths'], node['lowerBounds'], node['values']))
        large = b'\x0f' + i(1) + i(300) + b'\x02' + bytes(range(100)) * 3
        node = nrbf.Reader(two(large)).streams()[0]['nodes'][1]
        self.assertEqual(300, node['primitiveData']['bytes'])
        self.assertNotIn('primitiveValues', node)

    def test_corrupt_unknown_and_ambiguous_records_fail_at_a_byte_offset(self):
        valid = b'\x06' + i(1) + string('ok')
        cases = [
            (two(valid)[:-1], 'truncated'),
            (two(valid) + b'\0', 'trailingBytes'),
            (b'BZ' + two(valid)[2:], 'unsupportedWrapper'),
            (two(b'\x15'), 'unsupportedRecord:21'),
            (two(b'\x02'), 'unsupportedRecord:2'),
            (two(b'\x09' + i(2)), 'danglingObjectReference'),
            (two(valid + valid), 'duplicateOrZeroObjectId'),
            (two(b'\x06' + i(1) + b'\x01\xff'), 'invalidUtf8'),
            (two(b'\x06' + i(1) + b'\xff\xff\xff\xff\x0f'), 'invalidStringLength'),
            (two(b'\x10' + i(1) + i(1) + b'\x0d\x02'), 'invalidNullRun'),
            (two(b'\x0d\x01'), 'nullRunOutsideArray'),
            (two(b'\x01' + i(1) + i(2)), 'missingClassMetadata'),
            (b'UC' + stream(valid), 'expectedTwoRoots'),
        ]
        for data, code in cases:
            with self.subTest(code=code), self.assertRaisesRegex(nrbf.RecordError, code + r'.*byte \d+'):
                nrbf.Reader(data).streams()

    def test_resource_limits_apply_before_allocation_or_unbounded_recursion(self):
        valid = b'\x06' + i(1) + string('abc')
        cases = [
            (two(valid), nrbf.Limits(file_bytes=4), 'fileLimit'),
            (two(valid), nrbf.Limits(string_bytes=2), 'stringLimit'),
            (two(valid), nrbf.Limits(total_string_bytes=3), 'stringLimit'),
            (two(valid), nrbf.Limits(objects=1), 'objectLimit'),
            (two(valid), nrbf.Limits(records=1), 'recordLimit'),
            (two(b'\x10' + i(1) + i(100)), nrbf.Limits(array_elements=5), 'lengthLimit'),
            (two(b'\x10' + i(1) + i(5)), nrbf.Limits(total_array_elements=3), 'arrayLimit'),
            (two(system_class(1, 'Node', ['v'], [2], values=valid[:1] + i(2) + valid[5:])), nrbf.Limits(depth=0), 'depthLimit'),
        ]
        for data, limits, code in cases:
            with self.subTest(code=code), self.assertRaisesRegex(nrbf.RecordError, code):
                nrbf.Reader(data, limits).streams()


if __name__ == '__main__':
    unittest.main()
