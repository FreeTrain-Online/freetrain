using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Persistence.Legacy;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-02: the inert ExAV save reader. See doc/web-parity-legacy-import-reader.md.
public sealed class LegacySaveReaderTests(ITestOutputHelper output)
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "LegacyReader");
    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(Fixtures, name));
    private static JsonElement Record() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Fixtures, "legacy-import-reader.json"))).RootElement;

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static LegacySaveFormatException Rejects(byte[] data, LegacyReadLimits? limits = null) =>
        Assert.Throws<LegacySaveFormatException>(() => LegacySaveReader.Read(data, limits));

    // ------------------------------------------------------------------ Python cross-check

    [Fact]
    public void DefaultLimitsEqualTheReviewReader()
    {
        var limits = Record().GetProperty("limits");
        var d = LegacyReadLimits.Default;
        Assert.Equal(limits.GetProperty("file_bytes").GetInt64(), d.FileBytes);
        Assert.Equal(limits.GetProperty("objects").GetInt64(), d.Objects);
        Assert.Equal(limits.GetProperty("records").GetInt64(), d.Records);
        Assert.Equal(limits.GetProperty("string_bytes").GetInt64(), d.StringBytes);
        Assert.Equal(limits.GetProperty("total_string_bytes").GetInt64(), d.TotalStringBytes);
        Assert.Equal(limits.GetProperty("members").GetInt64(), d.Members);
        Assert.Equal(limits.GetProperty("array_elements").GetInt64(), d.ArrayElements);
        Assert.Equal(limits.GetProperty("total_array_elements").GetInt64(), d.TotalArrayElements);
        Assert.Equal(limits.GetProperty("depth").GetInt64(), d.Depth);
    }

    [Fact]
    public void OwnerSamplesMatchTheReviewReaderSummary()
    {
        var root = RepositoryRoot();
        var samples = Record().GetProperty("samples").EnumerateArray().ToArray();
        Assert.Equal(2, samples.Length);
        foreach (var sample in samples)
        {
            var path = Path.Combine(root, sample.GetProperty("localPath").GetString()!);
            if (!File.Exists(path))
            {
                // Owner samples are untracked; the Python record still holds the expectation.
                output.WriteLine($"skipped: sample absent: {path}");
                continue;
            }
            var raw = File.ReadAllBytes(path);
            Assert.Equal(sample.GetProperty("sampleSha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(raw)));
            var before = GC.GetTotalAllocatedBytes(true);
            var started = System.Diagnostics.Stopwatch.StartNew();
            var document = LegacySaveReader.Read(raw);
            output.WriteLine($"{sample.GetProperty("label").GetString()}: {started.ElapsedMilliseconds} ms, " +
                $"{(GC.GetTotalAllocatedBytes(true) - before) / (1024 * 1024)} MiB allocated");
            Assert.Equal(LegacySaveEncoding.Binary, document.Encoding);
            Assert.Equal(sample.GetProperty("trailingBytes").GetInt64(), document.TrailingBytes);
            Assert.Equal(raw.Length, document.TrailingOffset);
            var stats = document.Statistics;
            Assert.Equal(sample.GetProperty("objects").GetInt32(), stats.Objects);
            Assert.Equal(sample.GetProperty("stringBytes").GetInt64(), stats.StringBytes);
            Assert.Equal(sample.GetProperty("arrayElements").GetInt64(), stats.ArrayElements);
            Assert.Equal(sample.GetProperty("recordCounts").EnumerateObject().ToDictionary(p => int.Parse(p.Name), p => p.Value.GetInt32()),
                stats.RecordCounts.ToDictionary(p => p.Key, p => p.Value));
            var graphs = sample.GetProperty("graphs").EnumerateArray().ToArray();
            AssertGraph(graphs[0], document.Bgm);
            AssertGraph(graphs[1], document.World);
        }
    }

    private static void AssertGraph(JsonElement expected, LegacyGraph graph)
    {
        Assert.Equal(expected.GetProperty("offset").GetInt64(), graph.Offset);
        Assert.Equal(expected.GetProperty("endOffset").GetInt64(), graph.EndOffset);
        Assert.Equal(expected.GetProperty("rootId").GetInt32(), graph.RootId);
        Assert.Equal(expected.GetProperty("objects").GetInt32(), graph.Objects.Count);
        Assert.Equal(expected.GetProperty("referencedObjectIds").GetInt32(), graph.ReferencedObjectIds);
        Assert.Equal(expected.GetProperty("classLayouts").GetInt32(), graph.ClassLayouts.Count);
        Assert.Equal(expected.GetProperty("libraries").EnumerateObject().ToDictionary(p => int.Parse(p.Name), p => p.Value.GetString()!),
            graph.Libraries.ToDictionary(p => p.Key, p => p.Value));
        Assert.Equal(expected.GetProperty("typeCounts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()),
            TypeCounts(graph));
        Assert.Equal(expected.GetProperty("graphSha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(Canonical(graph))));
    }

    private static Dictionary<string, int> TypeCounts(LegacyGraph graph) => graph.Objects.Values
        .GroupBy(n => n switch { LegacyClass c => c.TypeName, LegacyArray => "array", _ => "string" })
        .ToDictionary(g => g.Key, g => g.Count());

    // The canonical text of scripts/review-legacy-reader.py canonical(), including the review
    // reader's quirk of carrying non-finite floats as text.
    private static string Text(string value) => $"{Encoding.UTF8.GetByteCount(value)}:{value}";

    private static string Info(LegacyTypeInfo info) =>
        info.Primitive != LegacyPrimitiveType.None ? $"p:{(int)info.Primitive}"
        : info.ClassName is null ? "~"
        : info.LibraryId is null ? "s:" + Text(info.ClassName) : $"c:{Text(info.ClassName)}:{info.LibraryId}";

    private static string Scalar(LegacyValue value)
    {
        switch (value.Kind)
        {
            case LegacyValueKind.Null: return "~";
            case LegacyValueKind.Reference: return "@" + value.ReferenceId;
            case LegacyValueKind.Text: return "t:" + Text(value.Text!);
        }
        if (value.Text is not null) return "s:" + Text(value.Text);
        switch (value.PrimitiveType)
        {
            case LegacyPrimitiveType.Single or LegacyPrimitiveType.Double:
                var d = value.Double;
                if (double.IsNaN(d)) return "s:3:nan";
                if (double.IsInfinity(d)) return d > 0 ? "s:3:inf" : "s:4:-inf";
                return "d:" + Convert.ToHexStringLower(BitConverter.GetBytes(d));
            case LegacyPrimitiveType.SByte or LegacyPrimitiveType.Int16 or LegacyPrimitiveType.Int32
                or LegacyPrimitiveType.Int64 or LegacyPrimitiveType.TimeSpan:
                return "i:" + value.Int64;
            default:
                return "i:" + value.Bits;
        }
    }

    internal static byte[] Canonical(LegacyGraph graph)
    {
        var lines = new List<string> { $"graph {graph.RootId} {graph.Offset} {graph.EndOffset} {graph.ReferencedObjectIds}" };
        lines.AddRange(graph.Libraries.OrderBy(p => p.Key).Select(p => $"lib {p.Key} {Text(p.Value)}"));
        foreach (var (id, layout) in graph.ClassLayouts.OrderBy(p => p.Key))
        {
            lines.Add($"layout {id} {Text(layout.Name)} {layout.LibraryId?.ToString() ?? "~"}");
            for (var i = 0; i < layout.MemberNames.Count; i++)
                lines.Add($" {Text(layout.MemberNames[i])} {(int)layout.MemberTypes[i]} {Info(layout.MemberInfo[i])}");
        }
        foreach (var (id, node) in graph.Objects.OrderBy(p => p.Key))
            switch (node)
            {
                case LegacyString s:
                    lines.Add($"string {id} {s.Offset} {Text(s.Value)}");
                    break;
                case LegacyClass c:
                    lines.Add($"class {id} {c.Offset} {Text(c.TypeName)} {c.LibraryId?.ToString() ?? "~"}");
                    lines.AddRange(c.Members.Select(m => $" {Text(m.Name)} {Scalar(m.Value)}"));
                    break;
                case LegacyArray a:
                    lines.Add($"array {id} {string.Join(',', a.Lengths)} {string.Join(',', a.LowerBounds)} {(int)a.ElementType} {Info(a.ElementInfo)}");
                    if (a.PrimitiveData is { } raw) lines.Add($" raw {raw.Length} {Convert.ToHexStringLower(SHA256.HashData(raw))}");
                    lines.AddRange(a.Values.OrderBy(p => p.Key).Select(p => $" {p.Key} {Scalar(p.Value)}"));
                    break;
            }
        return Encoding.UTF8.GetBytes(string.Join('\n', lines));
    }

    // ------------------------------------------------------------------ real formatter output

    private static LegacyClass Class(LegacyGraph graph, LegacyValue value) => Assert.IsType<LegacyClass>(graph.Objects[value.ReferenceId]);
    private static LegacyValue Member(LegacyClass node, string name) => node.Values(name).First();

    [Fact]
    public void MonoBinaryFixtureDecodes()
    {
        var document = LegacySaveReader.Read(Fixture("mono-graph.ftgd"));
        Assert.Equal(0, document.TrailingBytes);
        var bgm = Assert.IsType<LegacyArray>(document.Bgm.Root);
        Assert.Equal("freetrain.contributions.sound.BGMContribution", bgm.ElementInfo.ClassName);
        Assert.Equal(new[] { 1 }, bgm.Lengths);
        Assert.Empty(bgm.Values);

        var graph = document.World;
        var world = Assert.IsType<LegacyClass>(graph.Root);
        Assert.Equal("freetrain.world.World", world.TypeName);
        Assert.StartsWith("generate, Version=0.0.0.0", graph.Libraries[world.LibraryId!.Value]);
        // Hidden inherited field: two ordinal "type" slots.
        Assert.Equal(new[] { "ワールド", "structure" },
            world.Values("type").Select(v => Assert.IsType<LegacyString>(graph.Objects[v.ReferenceId]).Value));
        Assert.Equal(4, Member(world, "waterLevel").Int64);
        Assert.Equal(400, Member(Class(graph, Member(world, "size")), "x").Int64);
        Assert.Equal(graph.RootId, Member(world, "self").ReferenceId);
        Assert.True(Member(world, "location").ReferenceId < 0, "value types carry negative IDs");
        Assert.True(double.IsNaN(Member(world, "nan").Double));
        Assert.Equal(double.NegativeInfinity, Member(world, "negativeInfinity").Double);
        Assert.Equal("ア", Member(world, "letter").Text);
        Assert.Equal("1234.5", Member(world, "money").Text);
        Assert.Equal(ulong.MaxValue, Member(world, "unsigned").Bits);
        Assert.Equal(-5000000000L, Member(world, "big").Int64);
        Assert.Equal(-1, Member(world, "tiny").Int64);
        Assert.Equal(TimeSpan.FromMinutes(90).Ticks, Member(world, "span").Int64);
        Assert.True(Member(world, "nothing").IsNull);
        var contribution = Class(graph, Member(world, "contribution"));
        Assert.Equal("freetrain.world.Contribution+ReferenceImpl", contribution.TypeName);
        Assert.Equal(Member(world, "contribution"), Member(world, "sameContribution"));
        var objects = Assert.IsType<LegacyArray>(graph.Objects[Member(world, "objects").ReferenceId]);
        Assert.Equal(40, objects.Count);
        Assert.Equal(new long[] { 0, 1, 2, 30 }, objects.Values.Keys.Order());
        Assert.Equal(42, objects.Values[2].Int64);
    }

    [Fact]
    public void MonoSoapFixtureDecodesToTheSameGraph()
    {
        var binary = LegacySaveReader.Read(Fixture("mono-graph.ftgd"));
        var soap = LegacySaveReader.Read(Fixture("mono-graph.ftgt"));
        Assert.Equal(LegacySaveEncoding.Soap, soap.Encoding);
        Assert.Equal(0, soap.TrailingBytes);
        var bgm = Assert.IsType<LegacyArray>(soap.Bgm.Root);
        Assert.Equal("freetrain.contributions.sound.BGMContribution", bgm.ElementInfo.ClassName);
        Assert.Equal(LegacyBinaryType.Class, bgm.ElementType);
        Assert.Equal(binary.Bgm.Libraries.Values.Single(), soap.Bgm.Libraries[bgm.ElementInfo.LibraryId!.Value]);

        var graph = soap.World;
        var world = Assert.IsType<LegacyClass>(graph.Root);
        var binaryWorld = Assert.IsType<LegacyClass>(binary.World.Root);
        Assert.Equal(binaryWorld.TypeName, world.TypeName);
        Assert.Equal(binary.World.Libraries[binaryWorld.LibraryId!.Value], graph.Libraries[world.LibraryId!.Value]);
        Assert.Equal(binaryWorld.Members.Select(m => m.Name).Where(n => n != "nothing"), world.Members.Select(m => m.Name).Where(n => n != "nothing"));
        Assert.Equal(new[] { "ワールド", "structure" },
            world.Values("type").Select(v => Assert.IsType<LegacyString>(graph.Objects[v.ReferenceId]).Value));
        // Untyped scalars stay text for the layout adapters.
        Assert.Equal(LegacyValue.Untyped("4"), Member(world, "waterLevel"));
        Assert.Equal(LegacyValue.Untyped("NaN"), Member(world, "nan"));
        Assert.Equal(LegacyValue.Untyped("PT1H30M"), Member(world, "span"));
        Assert.Equal(graph.RootId, Member(world, "self").ReferenceId);
        Assert.True(Member(world, "nothing").IsNull);
        Assert.Equal(LegacyValue.Untyped("400"), Member(Class(graph, Member(world, "size")), "x"));
        // A struct field written inline has no type name; a boxed one names its type.
        var location = Class(graph, Member(world, "location"));
        Assert.True(Member(world, "location").ReferenceId < 0);
        Assert.Equal("", location.TypeName);
        Assert.Equal(new[] { "x", "y", "z" }, location.Members.Select(m => m.Name));
        Assert.Equal("freetrain.world.Location", Class(graph, Member(world, "boxedLocation")).TypeName);
        var locations = Assert.IsType<LegacyArray>(graph.Objects[Member(world, "locations").ReferenceId]);
        Assert.All(locations.Values.Values, v => Assert.Equal("freetrain.world.Location", Class(graph, v).TypeName));
        var contribution = Class(graph, Member(world, "contribution"));
        Assert.Equal("freetrain.world.Contribution+ReferenceImpl", contribution.TypeName);
        Assert.Equal("{9B087AEA-6E9C-48cd-A1F3-1B774500752E}", Assert.IsType<LegacyString>(graph.Objects[Member(contribution, "id").ReferenceId]).Value);
        Assert.Equal(Member(world, "contribution"), Member(world, "sameContribution"));

        // Primitive arrays decode to the same little-endian bytes as the binary graph.
        foreach (var name in new[] { "heights", "grid" })
        {
            var a = Assert.IsType<LegacyArray>(binary.World.Objects[Member(binaryWorld, name).ReferenceId]);
            var b = Assert.IsType<LegacyArray>(graph.Objects[Member(world, name).ReferenceId]);
            Assert.Equal(a.Lengths, b.Lengths);
            Assert.Equal(a.ElementInfo.Primitive, b.ElementInfo.Primitive);
            Assert.Equal(a.PrimitiveData, b.PrimitiveData);
        }
        var jaggedBinary = Assert.IsType<LegacyArray>(binary.World.Objects[Member(binaryWorld, "jagged").ReferenceId]);
        var jagged = Assert.IsType<LegacyArray>(graph.Objects[Member(world, "jagged").ReferenceId]);
        Assert.Equal((jaggedBinary.ElementType, jaggedBinary.ElementInfo.Primitive), (jagged.ElementType, jagged.ElementInfo.Primitive));
        var objects = Assert.IsType<LegacyArray>(graph.Objects[Member(world, "objects").ReferenceId]);
        Assert.Equal(40, objects.Count);
        Assert.Equal(new long[] { 0, 1, 2, 30 }, objects.Values.Keys.Order());
        Assert.Equal(LegacyValue.Primitive(LegacyPrimitiveType.Int32, 42), objects.Values[2]);
        var names = Assert.IsType<LegacyArray>(graph.Objects[Member(world, "names").ReferenceId]);
        Assert.Equal(new[] { "a", "" }, names.Values.Values.Select(v => Assert.IsType<LegacyString>(graph.Objects[v.ReferenceId]).Value));
        var table = Class(graph, Member(world, "otherObjects"));
        Assert.Equal("System.Collections.Hashtable", table.TypeName);
        Assert.Null(table.LibraryId);
        Assert.Equal(TypeCounts(binary.World).Where(p => p.Key != "freetrain.world.Location").OrderBy(p => p.Key),
            TypeCounts(graph).Where(p => p.Key is not ("freetrain.world.Location" or "")).OrderBy(p => p.Key));
    }

    // ------------------------------------------------------------------ wrapper and headers

    [Fact]
    public void BzWrapperIsRejectedNamingTheStretchGoal()
    {
        var error = Rejects("BZh91AY&SY"u8.ToArray());
        Assert.Equal(LegacySaveReader.BzipUnsupported, error.Code);
        Assert.Equal(0, error.Offset);
        Assert.Contains("STRETCH-OG-SAVES", error.Message);
    }

    [Theory]
    [InlineData(new byte[0], "truncated")]
    [InlineData(new byte[] { (byte)'U' }, "truncated")]
    [InlineData(new byte[] { (byte)'G', (byte)'Z', 0 }, "unsupportedWrapper")]
    [InlineData(new byte[] { 0, 1, 0, 0, 0, 255, 255, 255, 255 }, "unsupportedWrapper")]
    [InlineData(new byte[] { (byte)'U', (byte)'C' }, "expectedTwoRoots")]
    public void UnrecognisedWrappersAreRejected(byte[] data, string code) => Assert.Equal(code, Rejects(data).Code);

    [Theory]
    [InlineData(0, -1, 1, 0, "unsupportedStreamHeader")]
    [InlineData(1, 0, 1, 0, "unsupportedStreamHeader")]
    [InlineData(1, -1, 2, 0, "unsupportedStreamHeader")]
    [InlineData(1, -1, 1, 1, "unsupportedStreamHeader")]
    public void BadStreamHeadersAreRejected(int root, int header, int major, int minor, string code)
    {
        var w = new Nrbf();
        w.Header(root, header, major, minor);
        Assert.Equal(code, Rejects(w.Bytes()).Code);
    }

    [Fact]
    public void MissingSecondGraphOrHeaderByteIsRejected()
    {
        var one = new Nrbf().Bgm();
        Assert.Equal("expectedTwoRoots", Rejects(one.Bytes()).Code);
        one.Raw(7);
        var error = Rejects(one.Bytes());
        Assert.Equal("missingStreamHeader", error.Code);
    }

    // ------------------------------------------------------------------ records

    /// <summary>World (id 1) with an int, a string and a reference to itself.</summary>
    private static Nrbf Minimal(Action<Nrbf>? extra = null)
    {
        var w = new Nrbf().Bgm();
        w.Header(1).Library(2, "FreeTrain.Core, Version=2.1.1.12, Culture=neutral, PublicKeyToken=null");
        w.ClassStart(1, "freetrain.world.World", 2, ("waterLevel", 0, 8), ("name", 1, null), ("self", 2, null));
        w.Int(4).String(2, "ワールド").Reference(1);
        extra?.Invoke(w);
        return w.End();
    }

    [Fact]
    public void MinimalGraphWithCycleDecodes()
    {
        var document = LegacySaveReader.Read(Minimal().Bytes());
        var world = Assert.IsType<LegacyClass>(document.World.Root);
        Assert.Equal(1, Member(world, "self").ReferenceId);
        Assert.Equal("ワールド", Assert.IsType<LegacyString>(document.World.Objects[2]).Value);
        Assert.Equal(1, document.World.ReferencedObjectIds);
        Assert.Equal(3, document.Statistics.Objects);
    }

    [Fact]
    public void TrailingBytesAreAcceptedAndReported()
    {
        // IMPORT-F05: ExAV's File.OpenWrite leaves the tail of a longer earlier save.
        var clean = Minimal().Bytes();
        var stale = clean.Concat(Enumerable.Range(0, 37).Select(i => (byte)i)).ToArray();
        var document = LegacySaveReader.Read(stale);
        Assert.Equal(clean.Length, document.TrailingOffset);
        Assert.Equal(37, document.TrailingBytes);
        Assert.Equal(Canonical(LegacySaveReader.Read(clean).World), Canonical(document.World));
    }

    [Fact]
    public void EveryTruncationIsAPreciseRejection()
    {
        foreach (var data in new[] { Minimal().Bytes(), Fixture("mono-graph.ftgd"), Fixture("mono-graph.ftgt") })
            for (var length = 0; length < data.Length; length++)
            {
                var error = Rejects(data[..length]);
                Assert.InRange(error.Offset, 0, length);
            }
    }

    [Fact]
    public void DuplicateAndZeroObjectIdsAreRejected()
    {
        var duplicate = new Nrbf().Bgm().Header(1).StringRecord(1, "a").StringRecord(1, "b").End();
        Assert.Equal("duplicateOrZeroObjectId", Rejects(duplicate.Bytes()).Code);
        var zero = new Nrbf().Bgm().Header(1).StringRecord(0, "a").End();
        Assert.Equal("duplicateOrZeroObjectId", Rejects(zero.Bytes()).Code);
        var library = new Nrbf().Bgm().Header(1).Library(2, "A").Library(2, "B").StringRecord(1, "a").End();
        Assert.Equal("duplicateOrInvalidLibrary", Rejects(library.Bytes()).Code);
    }

    [Fact]
    public void DanglingReferencesAreRejected()
    {
        var reference = new Nrbf().Bgm().Header(1);
        reference.ClassStart(1, "X", null, ("a", 2, null));
        reference.Reference(99);
        Assert.Equal("danglingObjectReference", Rejects(reference.End().Bytes()).Code);
        var missingRoot = new Nrbf().Bgm().Header(5).StringRecord(1, "a").End();
        Assert.Equal("danglingObjectReference", Rejects(missingRoot.Bytes()).Code);
        var library = new Nrbf().Bgm().Header(1);
        library.ClassStart(1, "X", 3, ("a", 0, 8));
        library.Int(1);
        Assert.Equal("danglingLibraryReference", Rejects(library.End().Bytes()).Code);
        var metadata = new Nrbf().Bgm().Header(1).Raw(1).I32(1).I32(77).End();
        Assert.Equal("missingClassMetadata", Rejects(metadata.Bytes()).Code);
    }

    [Fact]
    public void OversizedArraysAreRejectedBeforeAllocation()
    {
        var single = new Nrbf().Bgm().Header(1).Raw(15).I32(1).I32(20_000_001).Raw(8).End();
        Assert.Equal("lengthLimit", Rejects(single.Bytes()).Code);
        // 5,000 × 5,000 rectangular: each length is legal, the product is not.
        var rect = new Nrbf().Bgm().Header(1).Raw(7).I32(1).Raw(2).I32(2).I32(5000).I32(5000).Raw(0).Raw(8).End();
        Assert.Equal("arrayLimit", Rejects(rect.Bytes()).Code);
        // Declared primitive payload larger than the file.
        var payload = new Nrbf().Bgm().Header(1).Raw(15).I32(1).I32(1_000_000).Raw(9).End();
        Assert.Equal("truncated", Rejects(payload.Bytes()).Code);
        var total = new LegacyReadLimits { TotalArrayElements = 2 };
        var two = new Nrbf().Bgm().Header(1).Raw(16).I32(1).I32(2).Raw(14).I32(2).End();
        Assert.Equal("arrayLimit", Rejects(two.Bytes(), total).Code);
        var shape = new Nrbf().Bgm().Header(1).Raw(7).I32(1).Raw(0).I32(2).I32(1).I32(1).Raw(2).End();
        Assert.Equal("invalidArrayShape", Rejects(shape.Bytes()).Code);
    }

    [Fact]
    public void NullRunsAreBounded()
    {
        var over = new Nrbf().Bgm().Header(1).Raw(16).I32(1).I32(3).Raw(13).Raw(4).End();
        Assert.Equal("invalidNullRun", Rejects(over.Bytes()).Code);
        var zero = new Nrbf().Bgm().Header(1).Raw(16).I32(1).I32(3).Raw(14).I32(0).End();
        Assert.Equal("invalidNullRun", Rejects(zero.Bytes()).Code);
        var outside = new Nrbf().Bgm().Header(1);
        outside.ClassStart(1, "X", null, ("a", 2, null));
        outside.Raw(13).Raw(1);
        Assert.Equal("nullRunOutsideArray", Rejects(outside.End().Bytes()).Code);
        var huge = new Nrbf().Bgm().Header(1).Raw(16).I32(1).I32(20_000_000).Raw(14).I32(20_000_000).End();
        Assert.Empty(Assert.IsType<LegacyArray>(LegacySaveReader.Read(huge.Bytes()).World.Root).Values);
    }

    [Fact]
    public void BudgetsAreEnforced()
    {
        var data = Minimal().Bytes();
        Assert.Equal("fileLimit", Rejects(data, new() { FileBytes = data.Length - 1 }).Code);
        Assert.Equal("objectLimit", Rejects(data, new() { Objects = 2 }).Code);
        Assert.Equal("recordLimit", Rejects(data, new() { Records = 4 }).Code);
        Assert.Equal("stringLimit", Rejects(data, new() { StringBytes = 5 }).Code);
        Assert.Equal("stringLimit", Rejects(data, new() { TotalStringBytes = 20 }).Code);
        Assert.Equal("lengthLimit", Rejects(data, new() { Members = 2 }).Code);
        var stream = Assert.Throws<LegacySaveFormatException>(() => LegacySaveReader.Read(new MemoryStream(data), new() { FileBytes = 10 }));
        Assert.Equal("fileLimit", stream.Code);
    }

    [Fact]
    public void NestingDepthIsBounded()
    {
        var w = new Nrbf().Bgm().Header(1);
        for (var i = 1; i <= 6; i++) w.ClassStart(i, "Box", null, ("inner", 2, null));
        w.Null();
        var data = w.End().Bytes();
        Assert.Equal(6, LegacySaveReader.Read(data).World.Objects.Count);
        Assert.Equal("depthLimit", Rejects(data, new() { Depth = 4 }).Code);
    }

    [Fact]
    public void InvalidValuesAreRejected()
    {
        var boolean = new Nrbf().Bgm().Header(1);
        boolean.ClassStart(1, "X", null, ("a", 0, 1));
        boolean.Raw(2);
        Assert.Equal("invalidBoolean", Rejects(boolean.End().Bytes()).Code);
        var utf8 = new Nrbf().Bgm().Header(1).Raw(6).I32(1).Raw(2).Raw(0xc3).Raw(0x28).End();
        Assert.Equal("invalidUtf8", Rejects(utf8.Bytes()).Code);
        var primitive = new Nrbf().Bgm().Header(1);
        primitive.ClassStart(1, "X", null, ("a", 2, null));
        primitive.Raw(8).Raw(18);
        Assert.Equal("unsupportedPrimitive:18", Rejects(primitive.End().Bytes()).Code);
        var method = new Nrbf().Bgm().Header(1).Raw(21).End();
        var error = Rejects(method.Bytes());
        Assert.Equal("unsupportedRecord:21", error.Code);
        Assert.Equal(method.Bytes().Length - 2, error.Offset);
        var end = new Nrbf().Bgm().Header(1);
        end.ClassStart(1, "X", null, ("a", 2, null));
        end.Raw(11);
        Assert.Equal("unexpectedMessageEnd", Rejects(end.End().Bytes()).Code);
        var length = new Nrbf().Bgm().Header(1).Raw(6).I32(1).Raw(0xff).Raw(0xff).Raw(0xff).Raw(0xff).Raw(0x7f).End();
        Assert.Equal("invalidStringLength", Rejects(length.Bytes()).Code);
    }

    [Fact]
    public void RandomCorruptionIsAlwaysAPreciseRejectionOrAGraph()
    {
        var random = new Random(20261216);
        var sources = new[] { Fixture("mono-graph.ftgd"), Fixture("mono-graph.ftgt"), Minimal().Bytes() };
        var outcomes = new Dictionary<string, int>();
        for (var round = 0; round < 3000; round++)
        {
            var data = (byte[])sources[round % sources.Length].Clone();
            for (var edits = random.Next(1, 5); edits > 0; edits--)
                data[random.Next(2, data.Length)] = (byte)(random.Next(4) == 0 ? random.Next(256) : data[random.Next(2, data.Length)]);
            string key;
            try { LegacySaveReader.Read(data); key = "ok"; }
            catch (LegacySaveFormatException error) { key = error.Code.Split(':')[0]; }
            outcomes[key] = outcomes.GetValueOrDefault(key) + 1;
        }
        output.WriteLine(string.Join(", ", outcomes.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")));
        Assert.True(outcomes.Count > 5);
    }

    // ------------------------------------------------------------------ SOAP

    private const string Namespaces = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" " +
        "xmlns:SOAP-ENC=\"http://schemas.xmlsoap.org/soap/encoding/\" xmlns:SOAP-ENV=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
        "xmlns:clr=\"http://schemas.microsoft.com/clr/\" xmlns:a1=\"http://schemas.microsoft.com/clr/nsassem/freetrain.world/FreeTrain.Core%2C%20Version%3D2.1.1.12\"";
    private const string BgmBody = "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:anyType[1]\"></SOAP-ENC:Array>";

    private static string Envelope(string body, string prolog = "") =>
        $"{prolog}<SOAP-ENV:Envelope {Namespaces}>\r\n<SOAP-ENV:Body>\r\n{body}\r\n</SOAP-ENV:Body>\r\n</SOAP-ENV:Envelope>";

    private static byte[] Soap(string world, string tail = "", string prolog = "") =>
        Encoding.UTF8.GetBytes("UC" + Envelope(BgmBody) + "\r\n" + Envelope(world, prolog) + tail);

    [Fact]
    public void SoapSparseArraysAndTypedItemsDecode()
    {
        var document = LegacySaveReader.Read(Soap(
            "<a1:World id=\"ref-1\"><grid href=\"#ref-2\"/><list href=\"#ref-3\"/><name xsi:type=\"xsd:string\">x</name></a1:World>" +
            "<SOAP-ENC:Array id=\"ref-2\" SOAP-ENC:arrayType=\"xsd:short[2,3]\" SOAP-ENC:offset=\"[0,1]\"><item>7</item><item SOAP-ENC:position=\"[1,2]\">-9</item></SOAP-ENC:Array>" +
            "<SOAP-ENC:Array id=\"ref-3\" SOAP-ENC:arrayType=\"xsd:anyType[5]\"><item SOAP-ENC:position=\"[3]\" xsi:type=\"xsd:double\">INF</item></SOAP-ENC:Array>",
            tail: "\r\n"));
        Assert.Equal(0, document.TrailingBytes);
        var grid = Assert.IsType<LegacyArray>(document.World.Objects[2]);
        Assert.Equal(new byte[] { 0, 0, 7, 0, 0, 0, 0, 0, 0, 0, 0xf7, 0xff }, grid.PrimitiveData);
        var list = Assert.IsType<LegacyArray>(document.World.Objects[3]);
        Assert.Equal(double.PositiveInfinity, Assert.Single(list.Values).Value.Double);
        Assert.Equal(3, list.Values.Keys.Single());
        Assert.Equal(LegacyValue.InlineString("x"), Member(Assert.IsType<LegacyClass>(document.World.Root), "name"));
    }

    [Fact]
    public void SoapTrailingBytesAreReported()
    {
        var document = LegacySaveReader.Read(Soap("<a1:World id=\"ref-1\"/>", tail: "\r\n</SOAP-ENV:Body>stale"));
        Assert.Equal(21, document.TrailingBytes);
    }

    [Theory]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]>", "<a1:World id=\"ref-1\"><n>&e;</n></a1:World>", "invalidXml")]
    [InlineData("<!DOCTYPE x [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;\">]>", "<a1:World id=\"ref-1\"><n>&b;</n></a1:World>", "invalidXml")]
    [InlineData("", "<a1:World id=\"ref-1\"><n href=\"#ref-9\"/></a1:World>", "danglingObjectReference")]
    [InlineData("", "<a1:World id=\"ref-1\"/><a1:Other id=\"ref-1\"/>", "duplicateOrZeroObjectId")]
    [InlineData("", "<a1:World/>", "invalidSoapId")]
    [InlineData("", "<a1:World id=\"ref-1\"><n href=\"ref-2\"/></a1:World>", "invalidSoapId")]
    [InlineData("", "<x:World id=\"ref-1\" xmlns:x=\"urn:other\"/>", "unsupportedSoapType")]
    [InlineData("", "<a1:World id=\"ref-1\"><n xsi:type=\"xsd:QName\">a</n></a1:World>", "unsupportedSoapType")]
    [InlineData("", "<a1:World id=\"ref-1\"><n xsi:type=\"xsd:int\">four</n></a1:World>", "invalidSoapPrimitive")]
    [InlineData("", "<a1:World id=\"ref-1\"><n xsi:type=\"xsd:int\">99999999999</n></a1:World>", "invalidSoapPrimitive")]
    [InlineData("", "<a1:World id=\"ref-1\"><n>text<x/></n></a1:World>", "unexpectedSoapText")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:int[20000001]\"/>", "lengthLimit")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:double[5000,5000]\"/>", "arrayLimit")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:int[2]\"><item>1</item><item>2</item><item>3</item></SOAP-ENC:Array>", "invalidSoapArrayIndex")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:int[2]\"><item SOAP-ENC:position=\"[2]\">1</item></SOAP-ENC:Array>", "invalidSoapArrayIndex")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:int[2]\"><item xsi:null=\"1\"/></SOAP-ENC:Array>", "invalidSoapPrimitive")]
    [InlineData("", "<SOAP-ENC:Array id=\"ref-1\"/>", "invalidArrayShape")]
    [InlineData("", "<xsd:int id=\"ref-1\">3</xsd:int>", "unsupportedSoapBoxedPrimitive")]
    public void HostileOrMalformedSoapIsRejected(string prolog, string world, string code)
    {
        var error = Rejects(Soap(world, prolog: prolog));
        Assert.Equal(code, error.Code);
        Assert.True(error.Offset > 2);
    }

    [Fact]
    public void SoapStructureErrorsAreRejected()
    {
        var header = Encoding.UTF8.GetBytes("UC" + Envelope(BgmBody) +
            $"<SOAP-ENV:Envelope {Namespaces}><SOAP-ENV:Header/><SOAP-ENV:Body/></SOAP-ENV:Envelope>");
        Assert.Equal("unsupportedSoapHeader", Rejects(header).Code);
        Assert.Equal("expectedTwoRoots", Rejects(Encoding.UTF8.GetBytes("UC" + Envelope(BgmBody) + "\r\n")).Code);
        Assert.Equal("unterminatedSoapEnvelope", Rejects(Encoding.UTF8.GetBytes("UC" + Envelope(BgmBody)[..40])).Code);
        var empty = Encoding.UTF8.GetBytes("UC" + Envelope(BgmBody) + Envelope(""));
        Assert.Equal("missingSoapRoot", Rejects(empty).Code);
    }

    [Fact]
    public void SoapBudgetsAreEnforced()
    {
        string Nested(int depth) => depth == 0 ? "1" : $"<v>{Nested(depth - 1)}</v>";
        var deep = Soap($"<a1:World id=\"ref-1\">{Nested(6)}</a1:World>");
        Assert.NotNull(LegacySaveReader.Read(deep));
        Assert.Equal("depthLimit", Rejects(deep, new() { Depth = 4 }).Code);
        var wide = Soap("<a1:World id=\"ref-1\"><a>1</a><b>2</b><c>3</c></a1:World>");
        Assert.Equal("memberLimit", Rejects(wide, new() { Members = 2 }).Code);
        Assert.Equal("recordLimit", Rejects(wide, new() { Records = 4 }).Code);
        var sparse = Soap("<SOAP-ENC:Array id=\"ref-1\" SOAP-ENC:arrayType=\"xsd:long[100000]\"/>");
        Assert.Equal("arrayLimit", Rejects(sparse, new() { ExpandedPrimitiveBytes = 799_999 }).Code);
        var text = Soap($"<a1:World id=\"ref-1\"><n id=\"ref-2\">{new string('x', 100)}</n></a1:World>");
        Assert.Equal("stringLimit", Rejects(text, new() { StringBytes = 99 }).Code);
    }

    // ------------------------------------------------------------------ inertness

    [Fact]
    public void PersistenceAssemblyReferencesNoActivationApi()
    {
        // The reader must never name, load or construct a CLR type from save data (SAVE-002).
        var forbiddenTypes = new HashSet<string>
        {
            "BinaryFormatter", "SoapFormatter", "NetDataContractSerializer", "ObjectStateFormatter", "LosFormatter",
            "SerializationBinder", "ISerializationSurrogate", "SurrogateSelector", "FormatterServices", "ObjectManager",
            "Activator", "AppDomain", "AssemblyLoadContext",
        };
        var forbiddenMembers = new HashSet<(string, string)>
        {
            ("Type", "GetType"), ("Type", "InvokeMember"), ("Assembly", "Load"), ("Assembly", "LoadFrom"), ("Assembly", "LoadFile"),
            ("RuntimeHelpers", "GetUninitializedObject"), ("XmlUrlResolver", ".ctor"),
        };
        var path = typeof(LegacySaveReader).Assembly.Location;
        using var pe = new PEReader(File.OpenRead(path));
        var md = pe.GetMetadataReader();
        var types = md.TypeReferences.Select(h => md.GetString(md.GetTypeReference(h).Name)).ToHashSet();
        Assert.Empty(types.Intersect(forbiddenTypes));
        foreach (var handle in md.MemberReferences)
        {
            var member = md.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference) continue;
            var owner = md.GetString(md.GetTypeReference((TypeReferenceHandle)member.Parent).Name);
            var name = md.GetString(member.Name);
            // Object.GetType() is parameterless reflection on a live object, not name lookup.
            if (owner == "Type" && name == "GetType") Assert.Fail("Type.GetType(string) referenced");
            Assert.DoesNotContain((owner, name), forbiddenMembers);
        }
    }

    // ------------------------------------------------------------------ NRBF writer

    /// <summary>Minimal MS-NRBF record writer for hand-built cases.</summary>
    private sealed class Nrbf
    {
        private readonly MemoryStream stream = new();
        private readonly BinaryWriter w;
        public Nrbf() { w = new BinaryWriter(stream, Encoding.UTF8); w.Write("UC"u8); }
        public byte[] Bytes() => stream.ToArray();
        public Nrbf Raw(byte b) { w.Write(b); return this; }
        public Nrbf I32(int v) { w.Write(v); return this; }
        public Nrbf Header(int root, int header = -1, int major = 1, int minor = 0)
        { w.Write((byte)0); w.Write(root); w.Write(header); w.Write(major); w.Write(minor); return this; }
        public Nrbf Library(int id, string name) { w.Write((byte)12); w.Write(id); w.Write(name); return this; }
        public Nrbf End() { w.Write((byte)11); return this; }
        public Nrbf Null() { w.Write((byte)10); return this; }
        public Nrbf Int(int v) { w.Write(v); return this; }
        public Nrbf Reference(int id) { w.Write((byte)9); w.Write(id); return this; }
        public Nrbf String(int id, string value) => StringRecord(id, value);
        public Nrbf StringRecord(int id, string value) { w.Write((byte)6); w.Write(id); w.Write(value); return this; }
        /// <summary>One-element null BGMContribution array, as ExAV writes graph 1.</summary>
        public Nrbf Bgm() => Header(1).Raw(16).I32(1).I32(1).Null().End();
        /// <summary>Class record header; members are (name, binary type, primitive type or null).</summary>
        public Nrbf ClassStart(int id, string name, int? library, params (string Name, byte Type, byte? Primitive)[] members)
        {
            w.Write((byte)(library is null ? 4 : 5));
            w.Write(id);
            w.Write(name);
            w.Write(members.Length);
            foreach (var m in members) w.Write(m.Name);
            foreach (var m in members) w.Write(m.Type);
            foreach (var m in members) if (m.Primitive is { } p) w.Write(p);
            if (library is not null) w.Write(library.Value);
            return this;
        }
    }
}
