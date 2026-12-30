"""Test-only NRBF object graph and CLR-order re-serializer for P10-07a synthetic ExAV saves.

Not part of the service and never imported by it. `tools/legacy-import/parity_nrbf_writer.py` (P10-02a) is a
lossless *record* codec: it re-encodes a decoded record tree byte for byte, but the tree fixes
every object ID, record order and metadata choice. Writing a changed world needs those choices
made again, the way the CLR's BinaryFormatter makes them. This module does that:

- `Graph.from_stream` lifts a decoded stream into an object graph: class instances, arrays and
  strings as Python objects (identity is the object), nested structs inline, and member values as
  primitives, `None`, `Boxed` or node references. Object IDs, record order and metadata reuse are
  dropped.
- `serialize(root)` writes a graph again as .NET Framework 2.0's `ObjectWriter` does: a breadth-first
  queue from the root; one ID counter shared by objects, strings, assembly names and nested structs
  (the counter also advances when an object already seen is looked up again, except for the object
  looked up immediately before); nested structs written inline with the negated counter; a `BinaryLibrary`
  written when a member, element or queued object first needs its assembly; class metadata written
  in full once per class and then reused (except `DelegateSerializationHolder`, written in full every
  time); member types taken from the first instance written (runtime type, or the
  declared type when the value is null); null runs of array elements as one `ObjectNull`,
  `ObjectNullMultiple256` or `ObjectNullMultiple` (single arrays only: jagged and rectangular
  arrays write every null on its own).

The gate (tools/legacy-import/export-legacy-fixtures.py --check) is that lifting and re-serializing every
real binary sample gives back its bytes exactly. Only then are changed graphs written.
"""
from collections import deque

import parity_nrbf_writer as codec
from parity_nrbf_writer import (PRIMITIVE, STRING, OBJECT, SYSTEM_CLASS, CLASS, OBJECT_ARRAY,
                                STRING_ARRAY, PRIMITIVE_ARRAY)

# Classes whose metadata the CLR writes in full for every instance. Measured in every sample:
# each DelegateSerializationHolder (an ISerializable written through SetType, with per-delegate
# members) has its own full record, even when equal to the previous one; every other class,
# ISerializable or not, reuses the metadata of its first instance written.
ALWAYS_FULL = frozenset({'System.DelegateSerializationHolder'})

# PrimitiveTypeEnumeration ([MS-NRBF] 2.1.2.3) -> CLR type name.
PRIMITIVE_NAMES = {1: 'Boolean', 2: 'Byte', 3: 'Char', 5: 'Decimal', 6: 'Double', 7: 'Int16', 8: 'Int32', 9: 'Int64',
                   10: 'SByte', 11: 'Single', 12: 'TimeSpan', 13: 'DateTime', 14: 'UInt16', 15: 'UInt32', 16: 'UInt64'}


class GraphError(ValueError):
    pass


class StrNode:
    """A string object. Two members share a string only if they hold the same StrNode."""
    __slots__ = ('value',)

    def __init__(self, value):
        self.value = value

    def __repr__(self):
        return f'StrNode({self.value!r})'


class Boxed:
    """A primitive written where an object is expected (MemberPrimitiveTyped)."""
    __slots__ = ('kind', 'value')

    def __init__(self, kind, value):
        self.kind, self.value = kind, value

    def __eq__(self, other):
        return isinstance(other, Boxed) and (self.kind, self.value) == (other.kind, other.value)

    def __repr__(self):
        return f'Boxed({self.kind}, {self.value!r})'


class Layout:
    """Class metadata with libraries by assembly name (None: mscorlib). extras follow
    BinaryTypeEnumeration: primitive kind, system class name, or (class name, assembly).
    declared: per member, the (type, extra) of the field's declared type where known, or None.
    The CLR writes it for a class-typed member whose value is null in the first instance
    written; a lifted layout knows it for the members that were null in its own first instance."""
    __slots__ = ('name', 'assembly', 'members', 'types', 'extras', 'declared')

    def __init__(self, name, assembly, members, types, extras, declared=None):
        self.name, self.assembly = name, assembly
        self.members, self.types, self.extras = list(members), list(types), list(extras)
        self.declared = list(declared) if declared is not None else [None] * len(self.members)

    def key(self):
        return (self.name, self.assembly, tuple(self.members), tuple(self.types), tuple(self.extras))

    def copy(self):
        return Layout(self.name, self.assembly, self.members, self.types, self.extras, self.declared)

    def index(self, member):
        try:
            return self.members.index(member)
        except ValueError:
            raise GraphError(f'{self.name} has no member {member}') from None


class ClassNode:
    """A class instance. value_type: a struct written inline (nested) where its declared type is
    the struct itself."""
    __slots__ = ('layout', 'values', 'value_type', 'source_id')

    def __init__(self, layout, values, value_type=False, source_id=None):
        if len(values) != len(layout.members):
            raise GraphError(f'{layout.name}: {len(values)} values for {len(layout.members)} members')
        self.layout, self.values, self.value_type, self.source_id = layout, list(values), value_type, source_id

    @property
    def name(self):
        return self.layout.name

    def __getitem__(self, member):
        return self.values[self.layout.index(member)]

    def __setitem__(self, member, value):
        self.values[self.layout.index(member)] = value

    def __repr__(self):
        return f'ClassNode({self.layout.name}#{self.source_id})'


class ArrayNode:
    """An array. record: 7 (BinaryArray) or 15/16/17 (single arrays). element: (binary type,
    extra) with a class extra as (name, assembly). Primitive arrays keep a value tuple, others a
    list of values (None for null)."""
    __slots__ = ('record', 'element_type', 'extra', 'values', 'lengths', 'lower', 'array_type', 'source_id')

    def __init__(self, record, element_type, extra, values, lengths, lower=(), array_type=0, source_id=None):
        self.record, self.element_type, self.extra = record, element_type, extra
        self.values = values if element_type == PRIMITIVE or isinstance(values, list) else list(values)
        self.lengths, self.lower, self.array_type = list(lengths), list(lower), array_type
        self.source_id = source_id

    def type_name(self):
        """The CLR type name of the array (the extra of a member that holds it)."""
        if self.element_type == CLASS:
            element = self.extra[0]
        elif self.element_type == SYSTEM_CLASS:
            element = self.extra
        elif self.element_type == OBJECT:
            element = 'System.Object'
        elif self.element_type == STRING:
            element = 'System.String'
        elif self.element_type == PRIMITIVE:
            element = 'System.' + PRIMITIVE_NAMES[self.extra]
        elif self.element_type == PRIMITIVE_ARRAY:
            element = 'System.' + PRIMITIVE_NAMES[self.extra] + '[]'
        elif self.element_type == OBJECT_ARRAY:
            element = 'System.Object[]'
        elif self.element_type == STRING_ARRAY:
            element = 'System.String[]'
        else:
            raise GraphError(f'no type name for element type {self.element_type}')
        rank = len(self.lengths)
        return element + ('[]' if rank == 1 and self.array_type in (0, 1, 3) else '[' + ',' * (rank - 1) + ']')

    def assembly(self):
        return self.extra[1] if self.element_type == CLASS else None

    def __repr__(self):
        return f'ArrayNode({self.element_type}, {self.extra!r}, {self.lengths}#{self.source_id})'


def node_assembly(node):
    if isinstance(node, ClassNode):
        return node.layout.assembly
    if isinstance(node, ArrayNode):
        return node.assembly()
    return None


# ------------------------------------------------------------------------------------------ lift

class Graph:
    """One stream as an object graph."""

    def __init__(self, root, major=1, minor=0):
        self.root, self.major, self.minor = root, major, minor

    @staticmethod
    def from_stream(stream):
        libraries = {}
        metadata = {}
        by_id = {}
        fixups = []

        def note(record):
            for library in record.libraries:
                libraries[library.library_id] = library.name

        def layout_of(record):
            if record.layout is not None:
                raw = record.layout
                layout = Layout(raw.name, libraries[raw.library_id] if raw.library_id is not None else None, raw.members, raw.types,
                                [(e['name'], libraries[e['libraryId']]) if t == CLASS else e for t, e in zip(raw.types, raw.extras)])
                metadata[record.object_id] = layout
                return layout
            return metadata[record.metadata_id]

        def value(record, holder, index):
            """A member or element value; references are fixed up after every record is read."""
            note(record)
            if isinstance(record, codec.Null):
                return None
            if isinstance(record, codec.Boxed):
                return Boxed(record.kind, record.value)
            if isinstance(record, codec.Ref):
                fixups.append((holder, index, record.object_id))
                return None
            if isinstance(record, codec.StringRecord):
                node = StrNode(record.value)
                by_id[record.object_id] = node
                return node
            if isinstance(record, codec.ClassRecord):
                return lift_class(record, nested=True)
            if isinstance(record, codec.ArrayRecord):
                raise GraphError('nested array record')
            raise GraphError(f'unexpected record {type(record).__name__}')

        def lift_class(record, nested):
            layout = layout_of(record)
            node = ClassNode(layout, [None] * len(layout.members), value_type=nested, source_id=record.object_id)
            if not nested:
                by_id[record.object_id] = node
            for i, (kind, raw) in enumerate(zip(layout.types, record.values)):
                node.values[i] = raw if kind == PRIMITIVE else value(raw, node.values, i)
                if record.layout is not None and kind in (CLASS, SYSTEM_CLASS) and isinstance(raw, codec.Null):
                    layout.declared[i] = (kind, layout.extras[i])
            return node

        def lift_array(record):
            extra = (record.extra['name'], libraries[record.extra['libraryId']]) if record.element_type == CLASS else record.extra
            if record.element_type == PRIMITIVE:
                values = record.values
            else:
                values = []
                for item in record.values:
                    if isinstance(item, codec.NullRun):
                        note(item)
                        values.extend([None] * item.count)
                    else:
                        values.append(None)
                        values[-1] = value(item, values, len(values) - 1)
            node = ArrayNode(record.record, record.element_type, extra, values, record.lengths, record.lower, record.array_type,
                             source_id=record.object_id)
            by_id[record.object_id] = node
            return node

        for record in stream.records:
            note(record)
            if isinstance(record, codec.ClassRecord):
                lift_class(record, nested=False)
            elif isinstance(record, codec.ArrayRecord):
                lift_array(record)
            elif isinstance(record, codec.StringRecord):
                by_id[record.object_id] = StrNode(record.value)
            else:
                raise GraphError(f'unexpected top-level record {type(record).__name__}')
        for holder, index, object_id in fixups:
            if object_id not in by_id:
                raise GraphError(f'missing object {object_id}')
            holder[index] = by_id[object_id]
        if stream.root_id not in by_id:
            raise GraphError('missing root')
        return Graph(by_id[stream.root_id], stream.major, stream.minor)

    def nodes(self):
        """Every node reachable from the root (class, array and string nodes), breadth first."""
        seen, order, queue = set(), [], deque([self.root])
        while queue:
            node = queue.popleft()
            if id(node) in seen:
                continue
            seen.add(id(node))
            order.append(node)
            for value in children(node):
                if isinstance(value, (ClassNode, ArrayNode, StrNode)) and id(value) not in seen:
                    queue.append(value)
        return order


def children(node):
    if isinstance(node, ClassNode):
        return node.values
    if isinstance(node, ArrayNode) and node.element_type != PRIMITIVE:
        return node.values
    return ()


# ------------------------------------------------------------------------------------------ serialize

class _Writer:
    def __init__(self):
        self.counter = 1           # ObjectWriter.m_currentId
        self.ids = {}              # id(node) -> object ID (ObjectIDGenerator)
        self.keep = []             # keeps looked-up nodes alive, so id() stays unique
        self.previous = None       # previousObj
        self.previous_id = 0
        self.assemblies = {}       # assembly name -> library ID
        self.pending = []          # BinaryLibrary records not yet followed by a record
        self.queue = deque()
        self.metadata = {}         # class name -> (object ID, layout key)  (objectMapTable)
        self.records = []

    # ObjectWriter.InternalGetId for a reference object (or a value type given a unique ID).
    def get_id(self, node):
        if node is self.previous and node is not None:
            return self.previous_id, False
        key = id(node)
        self.counter += 1
        if key in self.ids:
            result, new = self.ids[key], False
        else:
            result, new = self.counter - 1, True
            self.ids[key] = result
            self.keep.append(node)
        self.previous, self.previous_id = node, result
        return result, new

    def nested_id(self):
        """InternalGetId for a struct written inline: the negated counter, which still advances."""
        self.counter += 1
        return -(self.counter - 1)

    def assembly_id(self, assembly):
        """ObjectWriter.GetAssemblyId: mscorlib is 0; a new assembly takes the next ID and its
        BinaryLibrary record is written at once."""
        if assembly is None:
            return 0
        if assembly in self.assemblies:
            return self.assemblies[assembly]
        marker = object()
        self.counter += 1
        library_id = self.counter - 1
        self.previous, self.previous_id = marker, library_id
        self.keep.append(marker)
        self.assemblies[assembly] = library_id
        self.pending.append(codec.Library(library_id, assembly))
        return library_id

    def take_libraries(self):
        libraries, self.pending = self.pending, []
        return libraries

    def schedule(self, node, raw):
        object_id, new = self.get_id(node)
        if new:
            self.queue.append((node, raw))
        return object_id

    # -------------------------------------------------------------------- layouts

    def instance_layout(self, node):
        """The metadata this instance would write: member types from its own values (runtime
        type, or the declared type when null)."""
        layout = node.layout
        types, extras = list(layout.types), list(layout.extras)
        for i, (kind, value) in enumerate(zip(layout.types, node.values)):
            if kind not in (CLASS, SYSTEM_CLASS):
                continue
            if value is None:
                if layout.declared[i] is None:
                    raise GraphError(f'{layout.name}.{layout.members[i]}: null in the first instance written, declared type unknown')
                types[i], extras[i] = layout.declared[i]
                continue
            if isinstance(value, ClassNode):
                name, assembly = value.layout.name, value.layout.assembly
            elif isinstance(value, ArrayNode):
                name, assembly = value.type_name(), value.assembly()
            else:
                raise GraphError(f'{layout.name}.{layout.members[i]}: {value!r} in a class slot')
            types[i], extras[i] = (SYSTEM_CLASS, name) if assembly is None else (CLASS, (name, assembly))
        return Layout(layout.name, layout.assembly, layout.members, types, extras, layout.declared)

    def class_record(self, node, object_id, libraries):
        layout = node.layout
        known = None if layout.name in ALWAYS_FULL else self.metadata.get(layout.name)
        if known is not None:
            record = codec.ClassRecord(object_id, None, [], known[0], libraries)
            effective = known[1]
        else:
            emitted = self.instance_layout(node)
            library_id = self.assemblies[layout.assembly] if layout.assembly is not None else None
            extras = [dict(name=e[0], libraryId=self.assemblies[e[1]]) if t == CLASS else e
                      for t, e in zip(emitted.types, emitted.extras)]
            record = codec.ClassRecord(object_id, codec.ClassLayout(layout.name, list(layout.members), list(emitted.types), extras,
                                                                    library_id), [], None, libraries)
            self.metadata[layout.name] = (object_id, emitted)
            effective = emitted
        return record, effective

    # -------------------------------------------------------------------- objects

    def write_object(self, node, object_id):
        """ObjectWriter.Write for a class: assemblies of the member types first, then the
        record, then the members in order."""
        for kind, extra, value in zip(node.layout.types, node.layout.extras, node.values):
            if kind in (PRIMITIVE, STRING):
                continue
            if isinstance(value, (ClassNode, ArrayNode)):
                self.assembly_id(node_assembly(value))
            elif value is None and kind == CLASS:
                self.assembly_id(extra[1])
        record, effective = self.class_record(node, object_id, self.take_libraries())
        for kind, extra, value in zip(effective.types, effective.extras, node.values):
            record.values.append(value if kind == PRIMITIVE else self.member(kind, value))
        return record

    def member(self, kind, value):
        """ObjectWriter.WriteMembers for one non-primitive member."""
        if value is None:
            return codec.Null(self.take_libraries())
        if isinstance(value, Boxed):
            return codec.Boxed(value.kind, value.value, self.take_libraries())
        if isinstance(value, StrNode):
            return self.string(value)
        if isinstance(value, ArrayNode):
            return codec.Ref(self.schedule(value, raw=False), self.take_libraries())
        if isinstance(value, ClassNode):
            if value.value_type and kind != OBJECT:
                return self.write_object(value, self.nested_id())
            return codec.Ref(self.schedule(value, raw=False), self.take_libraries())
        raise GraphError(f'unexpected member value {value!r}')

    def string(self, node):
        object_id, new = self.get_id(node)
        if new:
            return codec.StringRecord(object_id, node.value, self.take_libraries())
        return codec.Ref(object_id, self.take_libraries())

    def write_array(self, node, object_id):
        if node.element_type == CLASS:
            self.assembly_id(node.extra[1])
        extra = dict(name=node.extra[0], libraryId=self.assemblies[node.extra[1]]) if node.element_type == CLASS else node.extra
        record = codec.ArrayRecord(node.record, object_id, node.element_type, extra, None, list(node.lengths), list(node.lower),
                                   node.array_type, self.take_libraries())
        if node.element_type == PRIMITIVE:
            record.values = tuple(node.values)
            return record
        values, nulls = [], 0

        def flush():
            if nulls == 1 or (nulls and node.array_type in (1, 2)):
                # Jagged and rectangular arrays write every null on its own.
                values.extend(codec.Null(self.take_libraries()) for _ in range(nulls))
            elif nulls:
                values.append(codec.NullRun(nulls, nulls >= 256, self.take_libraries()))

        assign_unique = node.element_type == OBJECT
        for value in node.values:
            if value is None:
                nulls += 1
                continue
            flush()
            nulls = 0
            if isinstance(value, Boxed):
                values.append(codec.Boxed(value.kind, value.value, self.take_libraries()))
            elif isinstance(value, StrNode):
                values.append(self.string(value))
            elif isinstance(value, ClassNode) and value.value_type and not assign_unique:
                values.append(self.write_object(value, self.nested_id()))
            elif isinstance(value, (ClassNode, ArrayNode)):
                values.append(codec.Ref(self.schedule(value, raw=True), self.take_libraries()))
            else:
                raise GraphError(f'unexpected element {value!r}')
        flush()
        record.values = values
        return record

    def run(self, graph):
        root_id = self.schedule(graph.root, raw=True)
        while self.queue:
            node, raw = self.queue.popleft()
            object_id = self.ids[id(node)]
            if raw:
                self.assembly_id(node_assembly(node))
            if isinstance(node, ClassNode):
                self.records.append(self.write_object(node, object_id))
            elif isinstance(node, ArrayNode):
                self.records.append(self.write_array(node, object_id))
            else:
                raise GraphError(f'unexpected queued object {node!r}')
        return codec.Stream(root_id, -1, graph.major, graph.minor, self.records, self.take_libraries())


def serialize(graph):
    """Write a graph as the CLR's BinaryFormatter would: a codec Stream."""
    return _Writer().run(graph)


def lift(document):
    """Both streams of a decoded `UC` save as graphs."""
    return [Graph.from_stream(stream) for stream in document.streams]


def write(graphs, wrapper=b'UC'):
    """Encode graphs (BGM, World) as a `UC` save."""
    return codec.encode(codec.Document(wrapper, [serialize(g) for g in graphs], b''))
