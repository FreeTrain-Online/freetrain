"""Test-only, lossless NRBF record codec for P10-02a synthetic ExAV saves.

Not part of the service and never imported by it. `decode` turns an ExAV `UC` save into a
record tree that keeps every encoding choice the CLR made (record kinds, library placement,
class-metadata reuse, null-run lengths, array record kinds, trailing bytes), and `encode`
writes such a tree back. P10-02a's gate is that decode → encode reproduces every real binary
sample byte for byte, which proves the record encoding before `encode` writes new graphs
(tools/legacy-import/export-legacy-fixtures.py).

Like tools/legacy-import/parity_nrbf.py this activates no CLR type, binder or callback, and it supports
the same records. Unlike it, values are kept losslessly (primitive arrays as tuples, floats as
their exact IEEE-754 values) and limits are not enforced: inputs are the owner's samples and
generated fixtures, never uploads. Layout reference: [MS-NRBF] 2.1-2.5.
"""
from dataclasses import dataclass, field
import struct
from typing import Any

# Fixed-width primitive encodings ([MS-NRBF] 2.1.2.3). DateTime keeps its raw 64 bits.
FORMATS = {1: 'B', 2: 'B', 6: 'd', 7: 'h', 8: 'i', 9: 'q', 10: 'b',
           11: 'f', 12: 'q', 13: 'Q', 14: 'H', 15: 'I', 16: 'Q'}
CHAR, DECIMAL = 3, 5
# BinaryTypeEnumeration
PRIMITIVE, STRING, OBJECT, SYSTEM_CLASS, CLASS, OBJECT_ARRAY, STRING_ARRAY, PRIMITIVE_ARRAY = range(8)


class CodecError(ValueError):
    pass


@dataclass(eq=True)
class Library:
    """BinaryLibrary (12). Kept where the CLR wrote it: before the record that first needs it."""
    library_id: int
    name: str


@dataclass(eq=True)
class ClassLayout:
    """ClassInfo + MemberTypeInfo of a record 4 or 5. extras: primitive kind, class name, or
    {'name', 'libraryId'} for a library class, as parity_nrbf keeps them."""
    name: str
    members: list
    types: list
    extras: list
    library_id: Any = None  # None for SystemClassWithMembersAndTypes (4)


@dataclass(eq=True)
class ClassRecord:
    """Records 1 (reuse: metadata_id set, layout None), 4 and 5. values: one per member slot;
    primitive slots hold the value, other slots a record (Null, Ref, String, nested class…)."""
    object_id: int
    layout: Any
    values: list
    metadata_id: Any = None
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class StringRecord:
    object_id: int
    value: str
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class Ref:
    object_id: int
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class Null:
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class NullRun:
    """ObjectNullMultiple256 (13, count < 256) or ObjectNullMultiple (14)."""
    count: int
    wide: bool = False
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class Boxed:
    """MemberPrimitiveTyped (8): a primitive written where an object is expected."""
    kind: int
    value: Any
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class ArrayRecord:
    """Records 7 (record=7, with array_type/lengths/lower) and 15/16/17 (single, rank 1).
    element_type/extra follow BinaryTypeEnumeration. Primitive arrays keep a value tuple;
    other arrays a list of records, null runs included, exactly as written."""
    record: int
    object_id: int
    element_type: int
    extra: Any
    values: Any
    lengths: list = field(default_factory=list)
    lower: list = field(default_factory=list)
    array_type: int = 0
    libraries: list = field(default_factory=list)


@dataclass(eq=True)
class Stream:
    root_id: int
    header_id: int
    major: int
    minor: int
    records: list  # top-level records in order, MessageEnd excluded
    end_libraries: list = field(default_factory=list)  # libraries before MessageEnd (none seen)


@dataclass(eq=True)
class Document:
    wrapper: bytes
    streams: list
    trailing: bytes = b''


class _Decoder:
    def __init__(self, data):
        self.data, self.pos = memoryview(data), 0

    def fail(self, code):
        raise CodecError(f'{code} at byte {self.pos}')

    def take(self, count):
        if count < 0 or count > len(self.data) - self.pos:
            self.fail('truncated')
        start = self.pos
        self.pos += count
        return self.data[start:self.pos]

    def unpack(self, fmt):
        size = struct.calcsize('<' + fmt)
        return struct.unpack_from('<' + fmt, self.take(size))[0]

    def byte(self):
        if self.pos >= len(self.data):
            self.fail('truncated')
        self.pos += 1
        return self.data[self.pos - 1]

    def int32(self):
        return self.unpack('i')

    def string(self):
        size = shift = 0
        while True:
            value = self.byte()
            size |= (value & 127) << shift
            shift += 7
            if not value & 128:
                break
            if shift > 28:
                self.fail('invalidStringLength')
        return bytes(self.take(size)).decode('utf-8', errors='strict')

    def primitive(self, kind):
        if kind in FORMATS:
            return self.unpack(FORMATS[kind])
        if kind == CHAR:
            first = self.data[self.pos]
            size = 1 if first < 128 else 2 if first < 0xe0 else 3 if first < 0xf0 else 4
            return bytes(self.take(size)).decode('utf-8', errors='strict')
        if kind == DECIMAL:
            return self.string()
        self.fail(f'unsupportedPrimitive:{kind}')

    def additional(self, kind):
        if kind in (PRIMITIVE, PRIMITIVE_ARRAY):
            return self.byte()
        if kind == SYSTEM_CLASS:
            return self.string()
        if kind == CLASS:
            return dict(name=self.string(), libraryId=self.int32())
        return None

    def record(self, top=False, array=False):
        libraries = []
        while True:
            kind = self.byte()
            if kind != 12:
                break
            libraries.append(Library(self.int32(), self.string()))
        if kind == 11:
            if not top:
                self.fail('unexpectedMessageEnd')
            return ('end', libraries)
        if kind == 10:
            return Null(libraries)
        if kind in (13, 14):
            if not array:
                self.fail('nullRunOutsideArray')
            return NullRun(self.byte() if kind == 13 else self.int32(), kind == 14, libraries)
        if kind == 9:
            return Ref(self.int32(), libraries)
        if kind == 8:
            primitive = self.byte()
            return Boxed(primitive, self.primitive(primitive), libraries)
        if kind == 6:
            return StringRecord(self.int32(), self.string(), libraries)
        if kind in (1, 4, 5):
            object_id = self.int32()
            metadata_id = layout = None
            if kind == 1:
                metadata_id = self.int32()
                if metadata_id not in self.metadata:
                    self.fail('missingClassMetadata')
                effective = self.metadata[metadata_id]
            else:
                name = self.string()
                count = self.int32()
                members = [self.string() for _ in range(count)]
                types = [self.byte() for _ in range(count)]
                extras = [self.additional(t) for t in types]
                library_id = self.int32() if kind == 5 else None
                layout = effective = ClassLayout(name, members, types, extras, library_id)
                self.metadata[object_id] = layout
            values = [self.primitive(e) if t == PRIMITIVE else self.record()
                      for t, e in zip(effective.types, effective.extras)]
            return ClassRecord(object_id, layout, values, metadata_id, libraries)
        if kind == 7:
            object_id, array_type, rank = self.int32(), self.byte(), self.int32()
            if not 1 <= rank <= 8 or array_type > 5:
                self.fail('invalidArrayShape')
            lengths = [self.int32() for _ in range(rank)]
            lower = [self.int32() for _ in range(rank)] if array_type >= 3 else []
            element_type = self.byte()
            extra = self.additional(element_type)
            count = 1
            for n in lengths:
                count *= n
            values = self.elements(element_type, extra, count)
            return ArrayRecord(7, object_id, element_type, extra, values, lengths, lower, array_type, libraries)
        if kind in (15, 16, 17):
            object_id, count = self.int32(), self.int32()
            element_type = {15: PRIMITIVE, 16: OBJECT, 17: STRING}[kind]
            extra = self.byte() if kind == 15 else None
            values = self.elements(element_type, extra, count)
            return ArrayRecord(kind, object_id, element_type, extra, values, [count], [], 0, libraries)
        self.fail(f'unsupportedRecord:{kind}')

    def elements(self, element_type, extra, count):
        if element_type == PRIMITIVE:
            if extra in FORMATS:
                fmt = FORMATS[extra]
                raw = self.take(count * struct.calcsize('<' + fmt))
                return struct.unpack_from(f'<{count}{fmt}', raw)
            return tuple(self.primitive(extra) for _ in range(count))
        values, index = [], 0
        while index < count:
            value = self.record(array=True)
            values.append(value)
            index += value.count if isinstance(value, NullRun) else 1
        if index != count:
            self.fail('invalidNullRun')
        return values

    def document(self):
        wrapper = bytes(self.take(2))
        streams = []
        while len(streams) < 2:
            if self.byte() != 0:
                self.fail('missingStreamHeader')
            root, header, major, minor = (self.int32() for _ in range(4))
            self.metadata = {}
            records = []
            while True:
                value = self.record(top=True)
                if isinstance(value, tuple):
                    end_libraries = value[1]
                    break
                records.append(value)
            streams.append(Stream(root, header, major, minor, records, end_libraries))
        return Document(wrapper, streams, bytes(self.data[self.pos:]))


def decode(data):
    """Decode a `UC` save losslessly. Bytes after the second graph are kept as `trailing`."""
    return _Decoder(data).document()


class _Encoder:
    def __init__(self):
        self.out = bytearray()
        self.metadata = {}

    def int32(self, value):
        self.out += struct.pack('<i', value)

    def string(self, value):
        raw = value.encode('utf-8')
        size = len(raw)
        while size >= 128:
            self.out.append(size & 127 | 128)
            size >>= 7
        self.out.append(size)
        self.out += raw

    def primitive(self, kind, value):
        if kind in FORMATS:
            self.out += struct.pack('<' + FORMATS[kind], value)
        elif kind == CHAR:
            self.out += value.encode('utf-8')
        elif kind == DECIMAL:
            self.string(value)
        else:
            raise CodecError(f'unsupportedPrimitive:{kind}')

    def additional(self, kind, extra):
        if kind in (PRIMITIVE, PRIMITIVE_ARRAY):
            self.out.append(extra)
        elif kind == SYSTEM_CLASS:
            self.string(extra)
        elif kind == CLASS:
            self.string(extra['name'])
            self.int32(extra['libraryId'])

    def libraries(self, libraries):
        for library in libraries:
            self.out.append(12)
            self.int32(library.library_id)
            self.string(library.name)

    def record(self, value):
        self.libraries(value.libraries)
        if isinstance(value, Null):
            self.out.append(10)
        elif isinstance(value, NullRun):
            self.out.append(14 if value.wide else 13)
            if value.wide:
                self.int32(value.count)
            else:
                self.out.append(value.count)
        elif isinstance(value, Ref):
            self.out.append(9)
            self.int32(value.object_id)
        elif isinstance(value, Boxed):
            self.out.append(8)
            self.out.append(value.kind)
            self.primitive(value.kind, value.value)
        elif isinstance(value, StringRecord):
            self.out.append(6)
            self.int32(value.object_id)
            self.string(value.value)
        elif isinstance(value, ClassRecord):
            self.klass(value)
        elif isinstance(value, ArrayRecord):
            self.array(value)
        else:
            raise CodecError(f'unknownRecord:{type(value).__name__}')

    def klass(self, value):
        if value.layout is None:
            self.out.append(1)
            self.int32(value.object_id)
            self.int32(value.metadata_id)
            layout = self.metadata[value.metadata_id]
        else:
            layout = value.layout
            self.out.append(4 if layout.library_id is None else 5)
            self.int32(value.object_id)
            self.string(layout.name)
            self.int32(len(layout.members))
            for name in layout.members:
                self.string(name)
            self.out += bytes(layout.types)
            for kind, extra in zip(layout.types, layout.extras):
                self.additional(kind, extra)
            if layout.library_id is not None:
                self.int32(layout.library_id)
            self.metadata[value.object_id] = layout
        if len(value.values) != len(layout.members):
            raise CodecError(f'memberCount:{layout.name}')
        for kind, extra, member in zip(layout.types, layout.extras, value.values):
            if kind == PRIMITIVE:
                self.primitive(extra, member)
            else:
                self.record(member)

    def array(self, value):
        if value.record == 7:
            self.out.append(7)
            self.int32(value.object_id)
            self.out.append(value.array_type)
            self.int32(len(value.lengths))
            for n in value.lengths:
                self.int32(n)
            for n in value.lower:
                self.int32(n)
            self.out.append(value.element_type)
            self.additional(value.element_type, value.extra)
        else:
            self.out.append(value.record)
            self.int32(value.object_id)
            self.int32(value.lengths[0])
            if value.record == 15:
                self.out.append(value.extra)
        if value.element_type == PRIMITIVE:
            if value.extra in FORMATS:
                self.out += struct.pack(f'<{len(value.values)}{FORMATS[value.extra]}', *value.values)
            else:
                for item in value.values:
                    self.primitive(value.extra, item)
        else:
            for item in value.values:
                self.record(item)

    def document(self, document):
        self.out += document.wrapper
        for stream in document.streams:
            self.metadata = {}
            self.out.append(0)
            for number in (stream.root_id, stream.header_id, stream.major, stream.minor):
                self.int32(number)
            for record in stream.records:
                self.record(record)
            self.libraries(stream.end_libraries)
            self.out.append(11)
        self.out += document.trailing
        return bytes(self.out)


def encode(document):
    """Encode a record tree. Encoding a decoded save reproduces it byte for byte."""
    return _Encoder().document(document)
