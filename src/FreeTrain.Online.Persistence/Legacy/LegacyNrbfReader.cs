using System.Buffers.Binary;
using System.Text;

namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>Bounded MS-NRBF record decoder for the two ExAV BinaryFormatter graphs.
/// <para>A port of <c>tools/legacy-import/parity_nrbf.py</c> (the P0 review reader) with the same records,
/// limits, error codes and counters; <c>doc/parity/legacy-import-reader.json</c> cross-checks the
/// two on the owner samples. One deliberate difference: bytes after the second graph are
/// accepted and reported (IMPORT-F05) where the review reader rejects them.</para>
/// Layout: [MS-NRBF] 2.1, 2.3, 2.4 and 2.5.</summary>
internal sealed class LegacyNrbfReader
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly byte[] data;
    private readonly LegacyReadLimits limits;
    private int pos;
    private readonly Dictionary<int, int> recordCounts = new();
    private int records, objectCount;
    private long stringBytes, arrayElements;

    // Per graph.
    private Dictionary<int, LegacyNode> nodes = new();
    private Dictionary<int, LegacyClassLayout> metadata = new();
    private Dictionary<int, string> libraries = new();
    private HashSet<int> references = new(), libraryRefs = new();

    public LegacyNrbfReader(byte[] data, LegacyReadLimits limits) { this.data = data; this.limits = limits; }

    public LegacySaveDocument Read()
    {
        pos = 2; // after "UC"
        var bgm = Graph();
        var world = Graph();
        var stats = new LegacyReadStatistics(new SortedDictionary<int, int>(recordCounts), objectCount, stringBytes, arrayElements);
        return new LegacySaveDocument(LegacySaveEncoding.Binary, bgm, world, pos, data.Length - pos, stats);
    }

    private LegacyGraph Graph()
    {
        if (pos >= data.Length) Fail("expectedTwoRoots");
        var start = pos;
        if (Byte() != 0) Fail("missingStreamHeader");
        int root = Int32(), header = Int32(), major = Int32(), minor = Int32();
        if (root <= 0 || header != -1 || major != 1 || minor != 0) Fail("unsupportedStreamHeader");
        nodes = new(); metadata = new(); libraries = new();
        references = new() { root }; libraryRefs = new();
        while (!Value(0, array: false, top: true, out _)) { }
        foreach (var id in references) if (!nodes.ContainsKey(id)) Fail("danglingObjectReference");
        foreach (var id in libraryRefs) if (!libraries.ContainsKey(id)) Fail("danglingLibraryReference");
        return new LegacyGraph(start, pos, root, nodes, libraries, metadata, references.Count);
    }

    private void Fail(string code) => throw new LegacySaveFormatException(code, pos);

    private int Take(int count)
    {
        if (count < 0 || count > data.Length - pos) Fail("truncated");
        var start = pos;
        pos += count;
        return start;
    }

    private byte Byte() => data[Take(1)];
    private int Int32() => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(Take(4), 4));

    private int Length(int maximum)
    {
        var value = Int32();
        if (value < 0 || value > maximum) Fail("lengthLimit");
        return value;
    }

    private string String()
    {
        long size = 0;
        for (var shift = 0; ; shift += 7)
        {
            var value = Byte();
            if (shift == 28 && value > 7) Fail("invalidStringLength");
            size |= (long)(value & 127) << shift;
            if ((value & 128) == 0) break;
        }
        stringBytes += size;
        if (size > limits.StringBytes || stringBytes > limits.TotalStringBytes) Fail("stringLimit");
        var start = Take((int)size);
        try { return Utf8.GetString(data, start, (int)size); }
        catch (DecoderFallbackException) { pos = start + (int)size; Fail("invalidUtf8"); throw; }
    }

    /// <summary>Encoded width of a fixed-width primitive, or 0 (Char, Decimal, unsupported).</summary>
    internal static int Width(LegacyPrimitiveType type) => type switch
    {
        LegacyPrimitiveType.Boolean or LegacyPrimitiveType.Byte or LegacyPrimitiveType.SByte => 1,
        LegacyPrimitiveType.Int16 or LegacyPrimitiveType.UInt16 => 2,
        LegacyPrimitiveType.Int32 or LegacyPrimitiveType.UInt32 or LegacyPrimitiveType.Single => 4,
        LegacyPrimitiveType.Int64 or LegacyPrimitiveType.UInt64 or LegacyPrimitiveType.Double
            or LegacyPrimitiveType.TimeSpan or LegacyPrimitiveType.DateTime => 8,
        _ => 0,
    };

    private LegacyValue Primitive(LegacyPrimitiveType type)
    {
        var width = Width(type);
        if (width > 0)
        {
            var start = Take(width);
            ulong bits = 0;
            for (var i = width - 1; i >= 0; i--) bits = bits << 8 | data[start + i];
            if (type == LegacyPrimitiveType.Boolean && bits > 1) Fail("invalidBoolean");
            return LegacyValue.Primitive(type, bits);
        }
        if (type == LegacyPrimitiveType.Char)
        {
            var lead = data.Length > pos ? data[pos] : -1;
            if (lead < 0) Fail("truncated");
            var size = lead < 128 ? 1 : lead is >= 0xc2 and <= 0xdf ? 2 : lead is >= 0xe0 and <= 0xef ? 3 : 0;
            if (size == 0) { pos++; Fail("unsupportedChar"); }
            var start = Take(size);
            try { return LegacyValue.PrimitiveText(type, Utf8.GetString(data, start, size)); }
            catch (DecoderFallbackException) { Fail("invalidChar"); throw; }
        }
        // Decimal's wire representation is a string; no numeric coercion.
        if (type == LegacyPrimitiveType.Decimal) return LegacyValue.PrimitiveText(type, String());
        Fail("unsupportedPrimitive:" + (int)type);
        throw new InvalidOperationException();
    }

    private LegacyPrimitiveType PrimitiveKind()
    {
        var kind = (LegacyPrimitiveType)Byte();
        if (Width(kind) == 0 && kind is not LegacyPrimitiveType.Char and not LegacyPrimitiveType.Decimal)
            Fail("unsupportedPrimitive:" + (int)kind);
        return kind;
    }

    private LegacyTypeInfo Additional(LegacyBinaryType type)
    {
        switch (type)
        {
            case LegacyBinaryType.Primitive or LegacyBinaryType.PrimitiveArray:
                return new(PrimitiveKind(), null, null);
            case LegacyBinaryType.SystemClass:
                return new(LegacyPrimitiveType.None, String(), null);
            case LegacyBinaryType.Class:
                var name = String();
                var library = Int32();
                libraryRefs.Add(library);
                return new(LegacyPrimitiveType.None, name, library);
            case LegacyBinaryType.String or LegacyBinaryType.Object or LegacyBinaryType.ObjectArray or LegacyBinaryType.StringArray:
                return default;
            default:
                Fail("unsupportedBinaryType:" + (int)type);
                throw new InvalidOperationException();
        }
    }

    private void Add(int id, LegacyNode? node)
    {
        if (id == 0 || nodes.ContainsKey(id)) Fail("duplicateOrZeroObjectId");
        if (++objectCount > limits.Objects) Fail("objectLimit");
        nodes[id] = node!;
    }

    private void Array(int id, int[] lengths, int[] lower, LegacyBinaryType type, LegacyTypeInfo info, int depth, long offset)
    {
        long count = 1;
        foreach (var length in lengths) count = count > long.MaxValue / Math.Max(length, 1) ? long.MaxValue : count * length;
        arrayElements += count;
        if (count > limits.ArrayElements || arrayElements > limits.TotalArrayElements) Fail("arrayLimit");
        var width = type == LegacyBinaryType.Primitive ? Width(info.Primitive) : 0;
        if (width > 0)
        {
            // The ID is registered before the payload is read, as the review reader does.
            Add(id, null!);
            var start = Take(checked((int)Math.Min(count * width, int.MaxValue)));
            if (info.Primitive == LegacyPrimitiveType.Boolean)
                for (var i = start; i < pos; i++) if (data[i] > 1) Fail("invalidBoolean");
            nodes[id] = new LegacyArray(lengths, lower, type, info, count, data.AsSpan(start, pos - start).ToArray(), null, offset);
            return;
        }
        var values = new Dictionary<long, LegacyValue>();
        Add(id, new LegacyArray(lengths, lower, type, info, count, null, values, offset));
        long index = 0;
        while (index < count)
        {
            if (type == LegacyBinaryType.Primitive)
            {
                values[index++] = Primitive(info.Primitive);
                continue;
            }
            Value(depth + 1, array: true, top: false, out var value, out var run);
            if (run != 0)
            {
                if (run < 0 || index + run > count) Fail("invalidNullRun");
                index += run;
                continue;
            }
            if (!value.IsNull) values[index] = value;
            index++;
        }
    }

    private bool Value(int depth, bool array, bool top, out LegacyValue value) => Value(depth, array, top, out value, out _);

    /// <summary>Reads one value record. Returns true at MessageEnd; <paramref name="run"/> is a
    /// null run length inside an array.</summary>
    private bool Value(int depth, bool array, bool top, out LegacyValue value, out long run)
    {
        value = LegacyValue.Null;
        run = 0;
        if (depth > limits.Depth) Fail("depthLimit");
        int offset, kind;
        while (true)
        {
            offset = pos;
            kind = Byte();
            recordCounts[kind] = recordCounts.GetValueOrDefault(kind) + 1;
            if (++records > limits.Records) Fail("recordLimit");
            if (kind != 12) break;
            int library = Int32();
            var name = String();
            if (library <= 0 || libraries.ContainsKey(library)) Fail("duplicateOrInvalidLibrary");
            libraries[library] = name;
        }
        switch (kind)
        {
            case 11:
                if (!top) Fail("unexpectedMessageEnd");
                return true;
            case 10:
                return false;
            case 13 or 14:
                if (!array) Fail("nullRunOutsideArray");
                run = kind == 13 ? Byte() : Int32();
                if (run <= 0) Fail("invalidNullRun");
                return false;
            case 9:
            {
                var id = Int32();
                references.Add(id);
                value = LegacyValue.Reference(id);
                return false;
            }
            case 8:
                value = Primitive((LegacyPrimitiveType)Byte());
                return false;
            case 6:
            {
                var id = Int32();
                Add(id, new LegacyString(String(), offset));
                value = LegacyValue.Reference(id);
                return false;
            }
            case 1 or 4 or 5:
            {
                var id = Int32();
                LegacyClassLayout layout;
                if (kind == 1)
                {
                    var metadataId = Int32();
                    if (!metadata.TryGetValue(metadataId, out layout!)) Fail("missingClassMetadata");
                }
                else
                {
                    var name = String();
                    var count = Length(limits.Members);
                    var names = new string[count];
                    for (var i = 0; i < count; i++) names[i] = String();
                    var types = new LegacyBinaryType[count];
                    for (var i = 0; i < count; i++) types[i] = (LegacyBinaryType)Byte();
                    var infos = new LegacyTypeInfo[count];
                    for (var i = 0; i < count; i++) infos[i] = Additional(types[i]);
                    int? library = null;
                    if (kind == 5)
                    {
                        library = Int32();
                        libraryRefs.Add(library.Value);
                    }
                    layout = new LegacyClassLayout(name, library, names, types, infos);
                    if (metadata.ContainsKey(id)) Fail("duplicateClassMetadata");
                    metadata[id] = layout;
                }
                var members = new LegacyMember[layout.MemberNames.Count];
                Add(id, new LegacyClass(layout.Name, layout.LibraryId, members, offset));
                for (var i = 0; i < members.Length; i++)
                {
                    LegacyValue member;
                    if (layout.MemberTypes[i] == LegacyBinaryType.Primitive) member = Primitive(layout.MemberInfo[i].Primitive);
                    else Value(depth + 1, array: false, top: false, out member);
                    members[i] = new(layout.MemberNames[i], member);
                }
                value = LegacyValue.Reference(id);
                return false;
            }
            case 7 or 15 or 16 or 17:
            {
                var id = Int32();
                int[] lengths, lower;
                LegacyBinaryType type;
                if (kind == 7)
                {
                    var arrayType = Byte();
                    var rank = Length(8);
                    if (rank == 0 || arrayType > 5 || (arrayType is 0 or 1 or 3 or 4 && rank != 1)) Fail("invalidArrayShape");
                    lengths = new int[rank];
                    for (var i = 0; i < rank; i++) lengths[i] = Length(limits.ArrayElements);
                    lower = new int[rank];
                    if (arrayType >= 3) for (var i = 0; i < rank; i++) lower[i] = Int32();
                    type = (LegacyBinaryType)Byte();
                }
                else
                {
                    lengths = new[] { Length(limits.ArrayElements) };
                    lower = new[] { 0 };
                    type = kind switch { 15 => LegacyBinaryType.Primitive, 16 => LegacyBinaryType.Object, _ => LegacyBinaryType.String };
                }
                var info = Additional(type);
                Array(id, lengths, lower, type, info, depth, offset);
                value = LegacyValue.Reference(id);
                return false;
            }
            default:
                pos = offset;
                Fail("unsupportedRecord:" + kind);
                return false;
        }
    }
}
