using System.Collections.ObjectModel;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-02 inert ExAV save reader: the decoded graph model. Nothing here names, loads or
// activates a CLR type; type and assembly names are data. The P10-03/04 adapters map this
// model onto the port's world. See doc/parity/parity-legacy-import-reader.md.

/// <summary>Bounds for one legacy read. The defaults equal <c>tools/legacy-import/parity_nrbf.py</c>'s
/// <c>Limits</c> (checked by <c>doc/parity/legacy-import-reader.json</c>); SOAP adds a bound on
/// primitive arrays expanded from sparse XML.</summary>
public sealed record LegacyReadLimits
{
    private const long DefaultFileBytes = 64 * 1024 * 1024;
    public long FileBytes { get; init; } = DefaultFileBytes;
    public int Objects { get; init; } = 500_000;
    public int Records { get; init; } = 2_000_000;
    public int StringBytes { get; init; } = 1024 * 1024;
    public long TotalStringBytes { get; init; } = 16 * 1024 * 1024;
    public int Members { get; init; } = 256;
    public int ArrayElements { get; init; } = 20_000_000;
    public long TotalArrayElements { get; init; } = 40_000_000;
    public int Depth { get; init; } = 100;
    /// <summary>SOAP only: little-endian bytes materialized for primitive arrays, whose XML may
    /// omit elements. Binary primitive arrays are bounded by the bytes actually present.</summary>
    public long ExpandedPrimitiveBytes { get; init; } = 64 * 1024 * 1024;
    public static LegacyReadLimits Default { get; } = new();

    /// <summary>The bounds for saves of up to <paramref name="fileBytes"/>. Objects and records grow with the
    /// file, so they scale from the defaults' 64 MiB (never below them); a real save needs about one record
    /// per 35 bytes (330 MB FreeTrain Ex .ftgt: 9.4 million). The other bounds follow the map, not
    /// the file's verbosity, and stay at the defaults.</summary>
    public static LegacyReadLimits ForFileBytes(long fileBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fileBytes);
        var scale = Math.Max(1, (double)fileBytes / DefaultFileBytes);
        return new()
        {
            FileBytes = fileBytes,
            Objects = (int)Math.Min(int.MaxValue, Default.Objects * scale),
            Records = (int)Math.Min(int.MaxValue, Default.Records * scale),
        };
    }
}

/// <summary>A rejected legacy save. <see cref="Code"/> is stable (P10-07 localizes it);
/// <see cref="Offset"/> is the byte offset in the file. SOAP errors add the line and column
/// inside the XML document that starts at <see cref="Offset"/>.</summary>
public sealed class LegacySaveFormatException : Exception
{
    public string Code { get; }
    public long Offset { get; }
    public int Line { get; }
    public int Column { get; }
    public LegacySaveFormatException(string code, long offset, int line = 0, int column = 0, string? detail = null, Exception? inner = null)
        : base(Describe(code, offset, line, column, detail), inner)
    { Code = code; Offset = offset; Line = line; Column = column; }

    private static string Describe(string code, long offset, int line, int column, string? detail)
    {
        var at = line > 0 ? $"{code} at byte {offset} line {line} column {column}" : $"{code} at byte {offset}";
        return detail is null ? at : $"{at}: {detail}";
    }
}

public enum LegacySaveEncoding { Binary, Soap }

/// <summary>MS-NRBF PrimitiveTypeEnumeration values (the SOAP reader maps xsd and System
/// names onto the same values).</summary>
public enum LegacyPrimitiveType : byte
{
    None = 0, Boolean = 1, Byte = 2, Char = 3, Decimal = 5, Double = 6, Int16 = 7, Int32 = 8, Int64 = 9,
    SByte = 10, Single = 11, TimeSpan = 12, DateTime = 13, UInt16 = 14, UInt32 = 15, UInt64 = 16, String = 18,
}

/// <summary>MS-NRBF BinaryTypeEnumeration values.</summary>
public enum LegacyBinaryType : byte
{
    Primitive = 0, String = 1, Object = 2, SystemClass = 3, Class = 4, ObjectArray = 5, StringArray = 6, PrimitiveArray = 7,
}

public enum LegacyValueKind : byte
{
    Null,
    /// <summary>An object ID in the same graph.</summary>
    Reference,
    /// <summary>A typed primitive. Fixed-width values are in <see cref="LegacyValue.Bits"/> (the
    /// little-endian encoding zero-extended to 64 bits). Char and Decimal, and SOAP DateTime and
    /// TimeSpan, are kept as <see cref="LegacyValue.Text"/>.</summary>
    Primitive,
    /// <summary>SOAP only: scalar text whose type is the declared member type (untyped), or a
    /// string without an object ID (<see cref="LegacyValue.PrimitiveType"/> String). In an
    /// adapted world (P10-03) every string is this inline form.</summary>
    Text,
    /// <summary>Adapted worlds only (P10-03): an enum value. <see cref="LegacyValue.PrimitiveType"/>
    /// is the underlying type, <see cref="LegacyValue.Bits"/> the value and
    /// <see cref="LegacyValue.EnumType"/> the CLR enum name. NRBF writes an enum as a class with
    /// one <c>value__</c> member, SOAP as its member name.</summary>
    Enum,
}

public readonly struct LegacyValue : IEquatable<LegacyValue>
{
    public LegacyValueKind Kind { get; }
    public LegacyPrimitiveType PrimitiveType { get; }
    public int ReferenceId { get; }
    public ulong Bits { get; }
    public string? Text { get; }
    private LegacyValue(LegacyValueKind kind, LegacyPrimitiveType type, int reference, ulong bits, string? text)
    { Kind = kind; PrimitiveType = type; ReferenceId = reference; Bits = bits; Text = text; }

    public static LegacyValue Null => default;
    public static LegacyValue Reference(int id) => new(LegacyValueKind.Reference, LegacyPrimitiveType.None, id, 0, null);
    public static LegacyValue Primitive(LegacyPrimitiveType type, ulong bits) => new(LegacyValueKind.Primitive, type, 0, bits, null);
    public static LegacyValue PrimitiveText(LegacyPrimitiveType type, string text) => new(LegacyValueKind.Primitive, type, 0, 0, text);
    public static LegacyValue Untyped(string text) => new(LegacyValueKind.Text, LegacyPrimitiveType.None, 0, 0, text);
    public static LegacyValue InlineString(string text) => new(LegacyValueKind.Text, LegacyPrimitiveType.String, 0, 0, text);
    public static LegacyValue Enum(string type, LegacyPrimitiveType underlying, ulong bits) => new(LegacyValueKind.Enum, underlying, 0, bits, type);

    /// <summary>The CLR enum name of an <see cref="LegacyValueKind.Enum"/> value; otherwise null.</summary>
    public string? EnumType => Kind == LegacyValueKind.Enum ? Text : null;
    /// <summary>The text of an inline string (<see cref="LegacyValueKind.Text"/> with
    /// <see cref="LegacyPrimitiveType.String"/>); otherwise null.</summary>
    public string? String => Kind == LegacyValueKind.Text && PrimitiveType == LegacyPrimitiveType.String ? Text : null;

    public bool IsNull => Kind == LegacyValueKind.Null;
    public long Int64 => PrimitiveType switch
    {
        LegacyPrimitiveType.SByte => (sbyte)Bits, LegacyPrimitiveType.Int16 => (short)Bits,
        LegacyPrimitiveType.Int32 => (int)Bits, _ => (long)Bits,
    };
    public double Double => PrimitiveType == LegacyPrimitiveType.Single
        ? BitConverter.Int32BitsToSingle((int)Bits) : BitConverter.Int64BitsToDouble((long)Bits);

    public bool Equals(LegacyValue other) => Kind == other.Kind && PrimitiveType == other.PrimitiveType &&
        ReferenceId == other.ReferenceId && Bits == other.Bits && Text == other.Text;
    public override bool Equals(object? obj) => obj is LegacyValue v && Equals(v);
    public override int GetHashCode() => HashCode.Combine(Kind, PrimitiveType, ReferenceId, Bits, Text);
    public override string ToString() => Kind switch
    {
        LegacyValueKind.Null => "null",
        LegacyValueKind.Reference => "@" + ReferenceId,
        LegacyValueKind.Text => PrimitiveType == LegacyPrimitiveType.String ? $"\"{Text}\"" : $"'{Text}'",
        LegacyValueKind.Enum => $"{Text}:{Int64}",
        _ => Text ?? $"{PrimitiveType}:{Bits}",
    };
}

/// <summary>An NRBF additional type: a primitive, a system class name, a class name in a library,
/// or nothing (String, Object and the array kinds).</summary>
public readonly record struct LegacyTypeInfo(LegacyPrimitiveType Primitive, string? ClassName, int? LibraryId);

public sealed record LegacyClassLayout(string Name, int? LibraryId, IReadOnlyList<string> MemberNames,
    IReadOnlyList<LegacyBinaryType> MemberTypes, IReadOnlyList<LegacyTypeInfo> MemberInfo);

public readonly record struct LegacyMember(string Name, LegacyValue Value);

public abstract class LegacyNode
{
    /// <summary>Binary: the record's byte offset. SOAP: the containing document's byte offset,
    /// with <see cref="Line"/> and <see cref="Column"/> inside it.</summary>
    public long Offset { get; }
    public int Line { get; }
    public int Column { get; }
    private protected LegacyNode(long offset, int line, int column) { Offset = offset; Line = line; Column = column; }
}

public sealed class LegacyString : LegacyNode
{
    public string Value { get; }
    internal LegacyString(string value, long offset, int line = 0, int column = 0) : base(offset, line, column) => Value = value;
}

/// <summary>A class instance. Members keep their written order and duplicate names: hidden
/// inherited fields (Station.type and Structure.type) are separate ordinal slots.</summary>
public sealed class LegacyClass : LegacyNode
{
    /// <summary>The full CLR type name; empty for a SOAP inline value written without
    /// <c>xsi:type</c>, whose type is the declared member type.</summary>
    public string TypeName { get; }
    /// <summary>Null for system (mscorlib) classes.</summary>
    public int? LibraryId { get; }
    public IReadOnlyList<LegacyMember> Members { get; }
    internal LegacyClass(string type, int? library, LegacyMember[] members, long offset, int line = 0, int column = 0)
        : base(offset, line, column) { TypeName = type; LibraryId = library; Members = members; }
    public IEnumerable<LegacyValue> Values(string name) => Members.Where(m => m.Name == name).Select(m => m.Value);
}

public sealed class LegacyArray : LegacyNode
{
    public IReadOnlyList<int> Lengths { get; }
    public IReadOnlyList<int> LowerBounds { get; }
    public LegacyBinaryType ElementType { get; }
    public LegacyTypeInfo ElementInfo { get; }
    public long Count { get; }
    /// <summary>Fixed-width primitive elements, little-endian, row-major; otherwise null.</summary>
    public byte[]? PrimitiveData { get; }
    /// <summary>Non-null elements by row-major index (all other arrays).</summary>
    public IReadOnlyDictionary<long, LegacyValue> Values { get; }
    internal LegacyArray(int[] lengths, int[] lower, LegacyBinaryType type, LegacyTypeInfo info, long count,
        byte[]? data, Dictionary<long, LegacyValue>? values, long offset, int line = 0, int column = 0) : base(offset, line, column)
    {
        Lengths = lengths; LowerBounds = lower; ElementType = type; ElementInfo = info; Count = count; PrimitiveData = data;
        Values = values is null ? Empty : new ReadOnlyDictionary<long, LegacyValue>(values);
    }
    private static readonly IReadOnlyDictionary<long, LegacyValue> Empty = new ReadOnlyDictionary<long, LegacyValue>(new Dictionary<long, LegacyValue>());
}

/// <summary>One formatter graph. ExAV writes two: the current BGM (a one-element
/// BGMContribution array) and the World.</summary>
public sealed class LegacyGraph
{
    public long Offset { get; }
    public long EndOffset { get; }
    public int RootId { get; }
    public IReadOnlyDictionary<int, LegacyNode> Objects { get; }
    public IReadOnlyDictionary<int, string> Libraries { get; }
    /// <summary>NRBF class metadata by the object ID that declared it; empty for SOAP.</summary>
    public IReadOnlyDictionary<int, LegacyClassLayout> ClassLayouts { get; }
    /// <summary>Distinct object IDs referenced, including the root.</summary>
    public int ReferencedObjectIds { get; }
    internal LegacyGraph(long offset, long end, int root, Dictionary<int, LegacyNode> objects, Dictionary<int, string> libraries,
        Dictionary<int, LegacyClassLayout> layouts, int referenced)
    {
        Offset = offset; EndOffset = end; RootId = root; ReferencedObjectIds = referenced;
        Objects = new ReadOnlyDictionary<int, LegacyNode>(objects);
        Libraries = new ReadOnlyDictionary<int, string>(libraries);
        ClassLayouts = new ReadOnlyDictionary<int, LegacyClassLayout>(layouts);
    }
    public LegacyNode Root => Objects[RootId];
}

/// <summary>Counters over the whole file, as <c>parity_nrbf</c> keeps them. SOAP counts each
/// XML element as one record (key 0).</summary>
public sealed record LegacyReadStatistics(IReadOnlyDictionary<int, int> RecordCounts, int Objects, long StringBytes, long ArrayElements);

public sealed class LegacySaveDocument
{
    public LegacySaveEncoding Encoding { get; }
    public LegacyGraph Bgm { get; }
    public LegacyGraph World { get; }
    /// <summary>Where the bytes after the second graph start (the file length when there are none).</summary>
    public long TrailingOffset { get; }
    /// <summary>Bytes after the second graph. ExAV's non-truncating writer leaves the old tail of a
    /// longer earlier save (IMPORT-F05); ExAV ignores it, so this reader reports it instead.</summary>
    public long TrailingBytes { get; }
    public LegacyReadStatistics Statistics { get; }
    internal LegacySaveDocument(LegacySaveEncoding encoding, LegacyGraph bgm, LegacyGraph world, long trailingOffset, long trailing, LegacyReadStatistics statistics)
    { Encoding = encoding; Bgm = bgm; World = world; TrailingOffset = trailingOffset; TrailingBytes = trailing; Statistics = statistics; }
}
