using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml;

namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>Bounded reader for the two SoapFormatter documents of a <c>.ftgt</c> save.
/// <para>ExAV's <c>World.save</c> runs SoapFormatter twice on one stream, so the file is "UC"
/// followed by two concatenated <c>SOAP-ENV:Envelope</c> documents. Each document is cut at its
/// closing tag (which cannot occur inside well-formed character data) and parsed with DTDs
/// prohibited and no resolver, so no entity or external resource is ever loaded.</para>
/// <para>The graph is mapped onto the NRBF model: <c>id="ref-N"</c> is object N, <c>href</c> a
/// reference, a CLR namespace URI a library. A value written inline without <c>xsi:type</c>
/// (a struct field) becomes a class with an empty type name and a negative ID, as NRBF gives
/// value types negative IDs. Scalars without a type stay text for the layout adapters
/// (P10-03), which know the declared field types. The format follows SoapFormatter output from
/// Mono 6.14 (tests/fixtures/legacy-reader) and from .NET Framework 2.0 (the owner's ExAV
/// 2.1.1.12 .ftgt, which decodes to the same graph as its .ftgd pair).</para></summary>
internal sealed class LegacySoapReader
{
    private const string EnvelopeNs = "http://schemas.xmlsoap.org/soap/envelope/";
    private const string EncodingNs = "http://schemas.xmlsoap.org/soap/encoding/";
    private const string InstanceNs = "http://www.w3.org/2001/XMLSchema-instance";
    private const string SchemaNs = "http://www.w3.org/2001/XMLSchema";
    private const string ClrNs = "http://schemas.microsoft.com/clr/ns/";
    private const string ClrAssemblyNs = "http://schemas.microsoft.com/clr/assem/";
    private const string ClrNsAssemblyNs = "http://schemas.microsoft.com/clr/nsassem/";
    private static readonly byte[] EnvelopeEnd = Encoding.ASCII.GetBytes("</SOAP-ENV:Envelope>");

    private static readonly Dictionary<string, LegacyPrimitiveType> SchemaPrimitives = new()
    {
        ["boolean"] = LegacyPrimitiveType.Boolean, ["unsignedByte"] = LegacyPrimitiveType.Byte,
        ["char"] = LegacyPrimitiveType.Char, ["decimal"] = LegacyPrimitiveType.Decimal,
        ["double"] = LegacyPrimitiveType.Double, ["short"] = LegacyPrimitiveType.Int16,
        ["int"] = LegacyPrimitiveType.Int32, ["long"] = LegacyPrimitiveType.Int64,
        ["byte"] = LegacyPrimitiveType.SByte, ["float"] = LegacyPrimitiveType.Single,
        ["duration"] = LegacyPrimitiveType.TimeSpan, ["dateTime"] = LegacyPrimitiveType.DateTime,
        ["unsignedShort"] = LegacyPrimitiveType.UInt16, ["unsignedInt"] = LegacyPrimitiveType.UInt32,
        ["unsignedLong"] = LegacyPrimitiveType.UInt64, ["string"] = LegacyPrimitiveType.String,
    };

    private static readonly Dictionary<string, LegacyPrimitiveType> SystemPrimitives = new()
    {
        ["Boolean"] = LegacyPrimitiveType.Boolean, ["Byte"] = LegacyPrimitiveType.Byte, ["Char"] = LegacyPrimitiveType.Char,
        ["Decimal"] = LegacyPrimitiveType.Decimal, ["Double"] = LegacyPrimitiveType.Double, ["Int16"] = LegacyPrimitiveType.Int16,
        ["Int32"] = LegacyPrimitiveType.Int32, ["Int64"] = LegacyPrimitiveType.Int64, ["SByte"] = LegacyPrimitiveType.SByte,
        ["Single"] = LegacyPrimitiveType.Single, ["TimeSpan"] = LegacyPrimitiveType.TimeSpan,
        ["DateTime"] = LegacyPrimitiveType.DateTime, ["UInt16"] = LegacyPrimitiveType.UInt16,
        ["UInt32"] = LegacyPrimitiveType.UInt32, ["UInt64"] = LegacyPrimitiveType.UInt64, ["String"] = LegacyPrimitiveType.String,
    };

    /// <summary>A resolved SOAP type name.</summary>
    private readonly record struct SoapType(LegacyBinaryType Kind, LegacyPrimitiveType Primitive, string? Name, int? Library)
    {
        public LegacyTypeInfo Info => new(Primitive, Name, Library);
    }

    private readonly LegacyByteSource data;
    private readonly LegacyReadLimits limits;
    private int records, objectCount;
    private long stringBytes, arrayElements, expandedBytes;

    // Per document.
    private XmlReader reader = null!;
    private long documentOffset;
    private Dictionary<int, LegacyNode> nodes = new();
    private Dictionary<int, string> libraries = new();
    private Dictionary<string, int> libraryIds = new(StringComparer.Ordinal);
    private HashSet<int> references = new();
    private int nextInlineId;
    // One type name string per type rather than per object.
    private Dictionary<(string? Namespace, string Local), SoapType> types = new();

    private LegacySoapReader(LegacyByteSource data, LegacyReadLimits limits) { this.data = data; this.limits = limits; }

    public static LegacySaveDocument Read(LegacyByteSource data, LegacyReadLimits limits) => new LegacySoapReader(data, limits).Read();

    private LegacySaveDocument Read()
    {
        data.Seek(2);
        var graphs = new LegacyGraph[2];
        for (var i = 0; i < 2; i++)
        {
            SkipWhitespace();
            var start = data.Position;
            if (data.Remaining == 0) throw new LegacySaveFormatException("expectedTwoRoots", start);
            var end = data.Find(EnvelopeEnd);
            if (end < 0) throw new LegacySaveFormatException("unterminatedSoapEnvelope", start);
            end += EnvelopeEnd.Length;
            graphs[i] = Document(start, end);
            data.Seek(end);
        }
        // Line breaks after an envelope are formatter layout, not a stale tail.
        SkipWhitespace();
        var stats = new LegacyReadStatistics(new SortedDictionary<int, int> { [0] = records }, objectCount, stringBytes, arrayElements);
        return new LegacySaveDocument(LegacySaveEncoding.Soap, graphs[0], graphs[1], data.Position, data.Remaining, stats);
    }

    private void SkipWhitespace()
    {
        while (data.Remaining > 0 && data.Peek(1)[0] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') data.Take(1);
    }

    private LegacyGraph Document(long start, long end)
    {
        documentOffset = start;
        nodes = new(); libraries = new(); libraryIds = new(StringComparer.Ordinal); references = new();
        types = new();
        nextInlineId = 0;
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = limits.FileBytes, IgnoreComments = true, IgnoreProcessingInstructions = true,
            IgnoreWhitespace = false, CloseInput = true,
        };
        int root = 0;
        try
        {
            using (reader = XmlReader.Create(data.Slice(start, end), settings))
            {
                reader.MoveToContent();
                Expect(EnvelopeNs, "Envelope");
                if (reader.IsEmptyElement) Fail("missingSoapBody");
                reader.Read();
                SkipLayout();
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == EnvelopeNs && reader.LocalName == "Header")
                    Fail("unsupportedSoapHeader");
                Expect(EnvelopeNs, "Body");
                if (reader.IsEmptyElement) Fail("missingSoapRoot");
                reader.Read();
                SkipLayout();
                while (reader.NodeType == XmlNodeType.Element)
                {
                    var id = TopLevel(root == 0);
                    if (root == 0) root = id;
                    SkipLayout();
                }
                if (root == 0) Fail("missingSoapRoot");
                reader.ReadEndElement(); // Body
                SkipLayout();
                if (reader.NodeType != XmlNodeType.EndElement) Fail("unexpectedSoapContent");
                reader.ReadEndElement(); // Envelope
                SkipLayout();
                if (!reader.EOF) Fail("unexpectedSoapContent");
            }
        }
        catch (XmlException error)
        {
            throw new LegacySaveFormatException("invalidXml", documentOffset, error.LineNumber, error.LinePosition, error.Message, error);
        }
        references.Add(root);
        foreach (var id in references)
            if (!nodes.ContainsKey(id)) throw new LegacySaveFormatException("danglingObjectReference", documentOffset);
        return new LegacyGraph(start, end, root, nodes, libraries, new Dictionary<int, LegacyClassLayout>(), references.Count);
    }

    private (int Line, int Column) Location => reader is IXmlLineInfo info ? (info.LineNumber, info.LinePosition) : (0, 0);

    private void Fail(string code, string? detail = null)
    {
        var (line, column) = Location;
        throw new LegacySaveFormatException(code, documentOffset, line, column, detail);
    }

    private void Expect(string ns, string local)
    {
        if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != ns || reader.LocalName != local)
            Fail("unexpectedSoapElement", reader.Name);
    }

    /// <summary>Skips formatter whitespace between elements; any other text is an error.</summary>
    private void SkipLayout()
    {
        while (reader.NodeType is XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.XmlDeclaration)
            reader.Read();
        if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) Fail("unexpectedSoapText");
    }

    private void Count()
    {
        if (++records > limits.Records) Fail("recordLimit");
    }

    private void Add(int id, LegacyNode node)
    {
        if (id == 0 || nodes.ContainsKey(id)) Fail("duplicateOrZeroObjectId");
        if (++objectCount > limits.Objects) Fail("objectLimit");
        nodes[id] = node;
    }

    private LegacyString StringNode(string value)
    {
        CountString(value);
        var (line, column) = Location;
        return new LegacyString(value, documentOffset, line, column);
    }

    private void CountString(string value)
    {
        var size = Encoding.UTF8.GetByteCount(value);
        stringBytes += size;
        if (size > limits.StringBytes || stringBytes > limits.TotalStringBytes) Fail("stringLimit");
    }

    private int ParseId(string text, string prefix)
    {
        var id = 0;
        if (!text.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(text.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0)
            Fail("invalidSoapId", text);
        return id;
    }

    private int? Id()
    {
        var id = reader.GetAttribute("id");
        return id is null ? null : ParseId(id, "ref-");
    }

    private int Library(string assembly)
    {
        if (!libraryIds.TryGetValue(assembly, out var id))
        {
            id = libraryIds.Count + 1;
            libraryIds[assembly] = id;
            libraries[id] = assembly;
        }
        return id;
    }

    /// <summary>Maps a namespace URI and local name to a type. Primitive and string names come
    /// from xsd, SOAP-ENC or System; everything else must be a CLR namespace URI.</summary>
    private SoapType Resolve(string? ns, string local)
    {
        if (!types.TryGetValue((ns, local), out var type)) types[(ns, local)] = type = ResolveNew(ns, local);
        return type;
    }

    private SoapType ResolveNew(string? ns, string local)
    {
        if (ns == SchemaNs)
        {
            if (local == "anyType") return new(LegacyBinaryType.Object, LegacyPrimitiveType.None, null, null);
            if (SchemaPrimitives.TryGetValue(local, out var p))
                return p == LegacyPrimitiveType.String ? new(LegacyBinaryType.String, p, null, null) : new(LegacyBinaryType.Primitive, p, null, null);
        }
        else if (ns == EncodingNs && local == "string") return new(LegacyBinaryType.String, LegacyPrimitiveType.String, null, null);
        else if (ns is not null && ns.StartsWith(ClrNs, StringComparison.Ordinal))
        {
            var space = Uri.UnescapeDataString(ns[ClrNs.Length..]);
            var name = XmlConvert.DecodeName(local);
            if (space == "System")
            {
                if (name == "Object") return new(LegacyBinaryType.Object, LegacyPrimitiveType.None, null, null);
                if (SystemPrimitives.TryGetValue(name, out var p))
                    return p == LegacyPrimitiveType.String ? new(LegacyBinaryType.String, p, null, null) : new(LegacyBinaryType.Primitive, p, null, null);
            }
            return new(LegacyBinaryType.SystemClass, LegacyPrimitiveType.None, space + "." + name, null);
        }
        else if (ns is not null && ns.StartsWith(ClrNsAssemblyNs, StringComparison.Ordinal))
        {
            var rest = ns[ClrNsAssemblyNs.Length..];
            var slash = rest.IndexOf('/');
            if (slash > 0)
                return new(LegacyBinaryType.Class, LegacyPrimitiveType.None,
                    Uri.UnescapeDataString(rest[..slash]) + "." + XmlConvert.DecodeName(local), Library(Uri.UnescapeDataString(rest[(slash + 1)..])));
        }
        else if (ns is not null && ns.StartsWith(ClrAssemblyNs, StringComparison.Ordinal))
            return new(LegacyBinaryType.Class, LegacyPrimitiveType.None, XmlConvert.DecodeName(local), Library(Uri.UnescapeDataString(ns[ClrAssemblyNs.Length..])));
        Fail("unsupportedSoapType", $"{{{ns}}}{local}");
        throw new InvalidOperationException();
    }

    private SoapType ResolveQualified(string qualified)
    {
        var colon = qualified.IndexOf(':');
        var prefix = colon < 0 ? "" : qualified[..colon];
        var ns = reader.LookupNamespace(prefix);
        if (ns is null) Fail("unsupportedSoapType", qualified);
        return Resolve(ns, colon < 0 ? qualified : qualified[(colon + 1)..]);
    }

    /// <summary>A top-level object in the Body; returns its ID. <paramref name="first"/> marks the
    /// graph root, which .NET Framework 2.0 may write without an id (the ExAV 2.1.1.12 sample's
    /// BGM array); it then takes ID 1, the root ID both formatters otherwise assign.</summary>
    private int TopLevel(bool first)
    {
        Count();
        var id = Id() ?? (first ? 1 : 0);
        if (id == 0) Fail("invalidSoapId", "top-level element without id");
        if (reader.NamespaceURI == EncodingNs && reader.LocalName == "Array")
        {
            Array(id, 0);
            return id;
        }
        if (reader.GetAttribute("href") is not null || reader.GetAttribute("null", InstanceNs) is not null)
            Fail("unexpectedSoapElement", reader.Name);
        var type = Resolve(reader.NamespaceURI, reader.LocalName);
        if (type.Kind == LegacyBinaryType.String)
        {
            Add(id, StringNode(Text()));
            return id;
        }
        if (type.Kind is not (LegacyBinaryType.Class or LegacyBinaryType.SystemClass))
            Fail("unsupportedSoapBoxedPrimitive", reader.Name);
        Class(id, type.Name!, type.Library, 0);
        return id;
    }

    /// <summary>Reads the class element under the reader into node <paramref name="id"/>.</summary>
    private void Class(int id, string type, int? library, int depth)
    {
        var (line, column) = Location;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            Add(id, new LegacyClass(type, library, System.Array.Empty<LegacyMember>(), documentOffset, line, column));
            return;
        }
        reader.Read();
        if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
        {
            // A typed element holding text is an enum: SoapFormatter writes its member name where
            // NRBF writes a class with one value__ member. Keep the NRBF shape; the P10-03
            // adapters map the name to its value from the pinned enum declaration.
            var text = new StringBuilder();
            while (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                text.Append(reader.Value);
                if (text.Length > limits.StringBytes) Fail("stringLimit");
                reader.Read();
            }
            if (reader.NodeType != XmlNodeType.EndElement) Fail("unexpectedSoapContent", reader.Name);
            reader.Read();
            CountString(text.ToString());
            Add(id, new LegacyClass(type, library, [new("value__", LegacyValue.Untyped(text.ToString()))], documentOffset, line, column));
            return;
        }
        SkipLayout();
        ClassBody(id, type, library, depth, line, column);
    }

    /// <summary>Reads members from the first child (or the end tag) through the end tag.</summary>
    private void ClassBody(int id, string type, int? library, int depth, int line, int column)
    {
        var members = new List<LegacyMember>();
        while (reader.NodeType == XmlNodeType.Element)
        {
            if (members.Count >= limits.Members) Fail("memberLimit");
            var name = XmlConvert.DecodeName(reader.LocalName);
            members.Add(new(name, Member(depth + 1, null)));
            SkipLayout();
        }
        if (reader.NodeType != XmlNodeType.EndElement) Fail("unexpectedSoapContent");
        reader.Read();
        Add(id, new LegacyClass(type, library, members.ToArray(), documentOffset, line, column));
    }

    /// <summary>Reads a member or array item element; leaves the reader after it.
    /// <paramref name="declared"/> is an array's element type, used when the item has no xsi:type.</summary>
    private LegacyValue Member(int depth, SoapType? declared)
    {
        if (depth > limits.Depth) Fail("depthLimit");
        Count();
        var href = reader.GetAttribute("href");
        if (href is not null)
        {
            var target = ParseId(href, "#ref-");
            references.Add(target);
            Skip();
            return LegacyValue.Reference(target);
        }
        var nil = reader.GetAttribute("null", InstanceNs);
        if (nil is "1" or "true")
        {
            Skip();
            return LegacyValue.Null;
        }
        var id = Id();
        var typeName = reader.GetAttribute("type", InstanceNs);
        SoapType? type = typeName is null ? declared : ResolveQualified(typeName);
        if (type is { Kind: LegacyBinaryType.Primitive } primitive)
        {
            if (id is not null) Fail("unsupportedSoapBoxedPrimitive", reader.Name);
            return Primitive(primitive.Primitive, Text());
        }
        if (type is { Kind: LegacyBinaryType.Class or LegacyBinaryType.SystemClass } cls)
        {
            var boxed = id ?? --nextInlineId;
            Class(boxed, cls.Name!, cls.Library, depth);
            return LegacyValue.Reference(boxed);
        }
        if (type is not null && type.Value.Kind != LegacyBinaryType.String)
            Fail("unsupportedSoapType", typeName ?? reader.Name);
        var isString = type is not null;
        string text;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            text = "";
        }
        else
        {
            var (line, column) = Location;
            reader.Read();
            var buffer = new StringBuilder();
            while (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                buffer.Append(reader.Value);
                if (buffer.Length > limits.StringBytes) Fail("stringLimit");
                reader.Read();
            }
            if (reader.NodeType == XmlNodeType.Element && !isString)
            {
                // A struct written inline; its type is the declared member type.
                for (var i = 0; i < buffer.Length; i++) if (!char.IsWhiteSpace(buffer[i])) Fail("unexpectedSoapText");
                var inline = id ?? --nextInlineId;
                ClassBody(inline, "", null, depth, line, column);
                return LegacyValue.Reference(inline);
            }
            if (reader.NodeType != XmlNodeType.EndElement) Fail("unexpectedSoapContent", reader.Name);
            reader.Read();
            text = buffer.ToString();
        }
        if (id is not null)
        {
            Add(id.Value, StringNode(text));
            return LegacyValue.Reference(id.Value);
        }
        CountString(text);
        return isString ? LegacyValue.InlineString(text) : LegacyValue.Untyped(text);
    }

    /// <summary>Reads the text content of the element under the reader and moves past it.</summary>
    private string Text()
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return "";
        }
        var text = new StringBuilder();
        reader.Read();
        while (reader.NodeType != XmlNodeType.EndElement)
        {
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                text.Append(reader.Value);
            else if (reader.NodeType == XmlNodeType.Element) Fail("unexpectedSoapElement", reader.Name);
            reader.Read();
        }
        reader.Read();
        return text.ToString();
    }

    private void Skip()
    {
        if (!reader.IsEmptyElement) Fail("unexpectedSoapContent", reader.Name);
        reader.Read();
    }

    private LegacyValue Primitive(LegacyPrimitiveType type, string text)
    {
        if (!TryParsePrimitive(type, text, out var value))
            Fail("invalidSoapPrimitive", $"{type} '{(text.Length > 40 ? text[..40] : text)}'");
        return value;
    }

    /// <summary>Parses SOAP scalar text as <paramref name="type"/>: xsi-typed values here, and
    /// untyped member text in the P10-03 adapters, which know the declared member type.</summary>
    internal static bool TryParsePrimitive(LegacyPrimitiveType type, string text, out LegacyValue value)
    {
        try
        {
            value = type switch
            {
                LegacyPrimitiveType.Char when text.Length == 1 => LegacyValue.PrimitiveText(type, text),
                LegacyPrimitiveType.Char => throw new FormatException(),
                // Validated, but kept as text like NRBF's Decimal.
                LegacyPrimitiveType.Decimal => XmlConvert.ToDecimal(text) is var _ ? LegacyValue.PrimitiveText(type, text) : default,
                // SOAP writes DateTime and TimeSpan as text with no NRBF bit pattern; P10-04 maps them.
                LegacyPrimitiveType.DateTime or LegacyPrimitiveType.TimeSpan => LegacyValue.PrimitiveText(type, text),
                _ => LegacyValue.Primitive(type, Bits(type, text)),
            };
            return true;
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            value = default;
            return false;
        }
    }

    private static ulong Bits(LegacyPrimitiveType type, string text) => type switch
    {
        // .NET Framework 2.0 writes xsd:boolean[] items with Boolean.ToString() ("True"/"False";
        // ConstructionSite voxels' connection arrays in the owner's 2.1.1.12 .ftgt), members as xsd.
        LegacyPrimitiveType.Boolean => text switch { "True" => 1UL, "False" => 0UL, _ => XmlConvert.ToBoolean(text) ? 1UL : 0UL },
        LegacyPrimitiveType.Byte => XmlConvert.ToByte(text),
        LegacyPrimitiveType.SByte => (byte)XmlConvert.ToSByte(text),
        LegacyPrimitiveType.Int16 => (ushort)XmlConvert.ToInt16(text),
        LegacyPrimitiveType.UInt16 => XmlConvert.ToUInt16(text),
        LegacyPrimitiveType.Int32 => (uint)XmlConvert.ToInt32(text),
        LegacyPrimitiveType.UInt32 => XmlConvert.ToUInt32(text),
        LegacyPrimitiveType.Int64 => (ulong)XmlConvert.ToInt64(text),
        LegacyPrimitiveType.UInt64 => XmlConvert.ToUInt64(text),
        LegacyPrimitiveType.Single => (uint)BitConverter.SingleToInt32Bits(XmlConvert.ToSingle(text)),
        LegacyPrimitiveType.Double => (ulong)BitConverter.DoubleToInt64Bits(XmlConvert.ToDouble(text)),
        _ => throw new FormatException(),
    };

    private int[] Indices(string? text, int rank, string code)
    {
        if (text is null || text.Length < 2 || text[0] != '[' || text[^1] != ']') Fail(code, text);
        var parts = text![1..^1].Split(',');
        if (parts.Length != rank) Fail(code, text);
        var result = new int[rank];
        for (var i = 0; i < rank; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out result[i])) Fail(code, text);
        return result;
    }

    private long Flatten(int[] index, int[] lengths)
    {
        long flat = 0;
        for (var i = 0; i < index.Length; i++)
        {
            if (index[i] >= lengths[i]) Fail("invalidSoapArrayIndex");
            flat = flat * lengths[i] + index[i];
        }
        return flat;
    }

    /// <summary>A top-level SOAP-ENC:Array: arrayType "T[n]", "T[n,m]" or jagged "T[][n]",
    /// optional SOAP-ENC:offset and per-item SOAP-ENC:position; or a base64 byte array.</summary>
    private void Array(int id, int depth)
    {
        var (line, column) = Location;
        var xsiType = reader.GetAttribute("type", InstanceNs);
        if (xsiType is not null && reader.GetAttribute("arrayType", EncodingNs) is null)
        {
            var colon = xsiType.IndexOf(':');
            var ns = reader.LookupNamespace(colon < 0 ? "" : xsiType[..colon]);
            var local = xsiType[(colon + 1)..];
            if (!((ns == EncodingNs && local == "base64") || (ns == SchemaNs && local == "base64Binary"))) Fail("unsupportedSoapType", xsiType);
            var encoded = Text();
            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch (FormatException) { Fail("invalidSoapPrimitive", "base64"); throw; }
            CountElements(bytes.Length);
            Add(id, new LegacyArray(new[] { bytes.Length }, new[] { 0 }, LegacyBinaryType.Primitive,
                new(LegacyPrimitiveType.Byte, null, null), bytes.Length, bytes, null, documentOffset, line, column));
            return;
        }
        var arrayType = reader.GetAttribute("arrayType", EncodingNs);
        if (arrayType is null) Fail("invalidArrayShape", "missing SOAP-ENC:arrayType");
        var open = arrayType!.LastIndexOf('[');
        if (open <= 0 || arrayType[^1] != ']') Fail("invalidArrayShape", arrayType);
        var dims = arrayType[(open + 1)..^1].Split(',');
        if (dims.Length is 0 or > 8) Fail("invalidArrayShape", arrayType);
        var lengths = new int[dims.Length];
        for (var i = 0; i < dims.Length; i++)
            if (!int.TryParse(dims[i], NumberStyles.None, CultureInfo.InvariantCulture, out lengths[i]) || lengths[i] > limits.ArrayElements)
                Fail("lengthLimit", arrayType);
        var elementName = arrayType[..open];
        SoapType element;
        var jagged = elementName.EndsWith(']');
        if (jagged)
        {
            // Jagged: the elements are themselves arrays. NRBF names an array of class arrays
            // by its element array type ("freetrain.world.Voxel[,]" in the library), so do the same.
            var bracket = elementName.IndexOf('[');
            var inner = ResolveQualified(elementName[..bracket]);
            var nested = bracket != elementName.LastIndexOf('[');
            element = inner.Kind is LegacyBinaryType.Class or LegacyBinaryType.SystemClass
                ? new(inner.Kind, LegacyPrimitiveType.None, inner.Name + elementName[bracket..], inner.Library)
                : nested || inner.Kind == LegacyBinaryType.Object
                ? new(LegacyBinaryType.ObjectArray, LegacyPrimitiveType.None, null, null)
                : inner.Kind == LegacyBinaryType.String ? new(LegacyBinaryType.StringArray, LegacyPrimitiveType.None, null, null)
                : new(LegacyBinaryType.PrimitiveArray, inner.Primitive, null, null);
        }
        else element = ResolveQualified(elementName);
        long count = 1;
        foreach (var length in lengths) count = count > long.MaxValue / Math.Max(length, 1) ? long.MaxValue : count * length;
        CountElements(count);
        var offset = reader.GetAttribute("offset", EncodingNs);
        var next = offset is null ? 0 : Flatten(Indices(offset, lengths.Length, "invalidSoapArrayIndex"), lengths);

        var width = element.Kind == LegacyBinaryType.Primitive && element.Primitive is not (LegacyPrimitiveType.DateTime or LegacyPrimitiveType.TimeSpan)
            ? LegacyNrbfReader.Width(element.Primitive) : 0;
        byte[]? raw = null;
        Dictionary<long, LegacyValue>? values = null;
        if (width > 0)
        {
            expandedBytes += count * width;
            if (expandedBytes > limits.ExpandedPrimitiveBytes) Fail("arrayLimit");
            raw = new byte[count * width];
        }
        else values = new();
        Add(id, new LegacyArray(lengths, new int[lengths.Length], element.Kind, element.Info, count, raw, values, documentOffset, line, column));
        if (!reader.IsEmptyElement)
        {
            reader.Read();
            SkipLayout();
            while (reader.NodeType == XmlNodeType.Element)
            {
                var position = reader.GetAttribute("position", EncodingNs);
                var index = position is null ? next : Flatten(Indices(position, lengths.Length, "invalidSoapArrayIndex"), lengths);
                if (index >= count) Fail("invalidSoapArrayIndex");
                // Items of a typed array may omit xsi:type; object and jagged items may not.
                var value = Member(depth + 1, !jagged && element.Kind is LegacyBinaryType.Primitive or LegacyBinaryType.String
                    or LegacyBinaryType.Class or LegacyBinaryType.SystemClass ? element : null);
                if (raw is not null)
                {
                    if (value.Kind != LegacyValueKind.Primitive || value.PrimitiveType != element.Primitive) Fail("invalidSoapPrimitive", "array element");
                    Write(raw.AsSpan(checked((int)(index * width)), width), value.Bits);
                }
                else if (!value.IsNull) values![index] = value;
                next = index + 1;
                SkipLayout();
            }
            if (reader.NodeType != XmlNodeType.EndElement) Fail("unexpectedSoapContent");
        }
        reader.Read();
    }

    private void CountElements(long count)
    {
        arrayElements += count;
        if (count > limits.ArrayElements || arrayElements > limits.TotalArrayElements) Fail("arrayLimit");
    }

    private static void Write(Span<byte> target, ulong bits)
    {
        Span<byte> all = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(all, bits);
        all[..target.Length].CopyTo(target);
    }
}
