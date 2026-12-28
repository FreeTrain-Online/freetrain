using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Persistence.Legacy;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-03: profile detection and layout adapters. See doc/parity/parity-legacy-import-profiles.md.
public sealed class LegacyImportTests(ITestOutputHelper output)
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string StableSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt";
    private const string Buildings = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd";
    private const string BuildingsSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt";
    // The owner's first real stadium (17 December): the buildings world grown further, with a bundled SoccerStadium.
    private const string Stadium = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd";
    private const string StadiumSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt";
    // Third-party cities, untracked (doc/parity/legacy-import-samples.json); skipped when absent.
    private const string Exav04 = "tmp/000-001-sample-save/データ０１.ftgd";
    private const string Exav062 = "tmp/チョココロネB400x600x16.ftgd";

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static byte[] Sample(string path) => File.ReadAllBytes(Path.Combine(RepositoryRoot(), path));

    private byte[]? OptionalSample(string path)
    {
        var full = Path.Combine(RepositoryRoot(), path);
        if (File.Exists(full)) return File.ReadAllBytes(full);
        output.WriteLine($"skipped: sample absent: {full}");
        return null;
    }

    private static LegacySaveFormatException Rejects(byte[] data, string? fileName = null) =>
        Assert.Throws<LegacySaveFormatException>(() => LegacyImport.Read(data, fileName));

    /// <summary>Replaces every occurrence of an ASCII string of the same length.</summary>
    private static byte[] Patch(byte[] data, string from, string to)
    {
        Assert.Equal(from.Length, to.Length);
        var result = (byte[])data.Clone();
        var needle = Encoding.ASCII.GetBytes(from);
        var count = 0;
        for (var i = result.AsSpan().IndexOf(needle); i >= 0;)
        {
            Encoding.ASCII.GetBytes(to).CopyTo(result, i);
            count++;
            var next = result.AsSpan(i + 1).IndexOf(needle);
            i = next < 0 ? -1 : i + 1 + next;
        }
        Assert.True(count > 0, $"'{from}' not found");
        return result;
    }

    private static LegacyClass Single(LegacyWorld world, string type) =>
        world.World.Objects.Values.OfType<LegacyClass>().First(c => c.TypeName == type);

    private static LegacyValue Member(LegacyClass c, string name) => c.Values(name).Single();

    // ------------------------------------------------------------------ table

    [Fact]
    public void ProfileTableMatchesItsReviewRecord()
    {
        var root = RepositoryRoot();
        var record = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "doc/parity/legacy-import-profiles.json"))).RootElement;
        var runtime = record.GetProperty("runtimeTable");
        var bytes = File.ReadAllBytes(Path.Combine(root, runtime.GetProperty("path").GetString()!));
        Assert.Equal(runtime.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var table = LegacyProfileTable.Default;
        Assert.Equal(record.GetProperty("typeCount").GetInt32(), table.Layouts.Count);
        Assert.Equal(14, table.Enums.Count);
        Assert.Equal(8, table.OtherObjectValues.Count);
    }

    [Fact]
    public void AdapterRulesMirrorTheReviewedTable()
    {
        var table = LegacyProfileTable.Default;
        Assert.Equal(table.AdapterRules.Keys.Order(StringComparer.Ordinal), LegacyLayoutAdapters.Rules.Keys.Order(StringComparer.Ordinal));
        foreach (var (type, rules) in LegacyLayoutAdapters.Rules)
            Assert.Equal(table.AdapterRules[type], rules.Select(r => (r.Member, LegacyLayoutAdapters.RuleName(r.Rule))).ToArray());
    }

    [Fact]
    public void EveryReviewedVariantHasExactAdapterRules()
    {
        // Each older variant must lift to the stable variant with exactly the listed edits.
        var lifted = 0;
        foreach (var layouts in LegacyProfileTable.Default.Layouts.Values)
        {
            if (layouts.Stable is not { } stable) continue;
            foreach (var variant in layouts.Variants.Where(v => v != stable))
            {
                LegacyLayoutAdapters.Verify(layouts.Name, variant, stable);
                lifted++;
            }
        }
        // 13 reviewed in P10-03, plus the 0.4 SearchPlan → stable SearchPlan (P10-07a FIXTURE-F03; measured by the stadium sample).
        Assert.Equal(14, lifted);
        // Repairs have their targets: the summary views and the recorder arrays.
        foreach (var type in LegacyLayoutAdapters.HistorySummaries.Values)
            Assert.Equal("history", Assert.Single(LegacyProfileTable.Default.Layouts[type].Stable!.Members).Name);
    }

    // ------------------------------------------------------------------ stable profile

    [Fact]
    public void StableSamplesNeedNoLayoutAdapter()
    {
        foreach (var path in new[] { Stable, Buildings, Stadium, StableSoap, BuildingsSoap, StadiumSoap })
        {
            var world = LegacyImport.Read(Sample(path), Path.GetFileName(path));
            Assert.Equal(LegacyProfileId.Exav21112, world.Profile.Id);
            Assert.Equal("2.1.1.12", world.Profile.CoreVersion);
            Assert.Equal(path.EndsWith(".ftgt") ? LegacySaveEncoding.Soap : LegacySaveEncoding.Binary, world.Profile.Encoding);
            Assert.Equal(path[^5..], world.FileExtension);
            Assert.DoesNotContain(world.Adaptations, a => a.Kind is LegacyAdaptationKind.MemberDefaulted or LegacyAdaptationKind.MemberRepaired
                or LegacyAdaptationKind.MemberDropped or LegacyAdaptationKind.MemberWidened or LegacyAdaptationKind.FormatterFromContent);
            Assert.DoesNotContain(world.Adaptations, a => a.Kind == LegacyAdaptationKind.UnknownType);
            Assert.Equal(0, world.Normalization.SoapUntypedScalarsKept);
            Assert.Equal(0, world.Normalization.SoapUntypedStructsKept);
            // Strings and enums are inline; libraries are numbered by sorted name.
            Assert.DoesNotContain(world.World.Objects.Values, n => n is LegacyString);
            Assert.DoesNotContain(world.World.Objects.Values, n => n is LegacyClass { Members: [{ Name: "value__" }] });
            Assert.Equal(world.World.Libraries.Values.Order(StringComparer.Ordinal), world.World.Libraries.OrderBy(p => p.Key).Select(p => p.Value));
            // The buildings sample's construction sites keep their typed enum members.
            if (path.StartsWith(Buildings[..^5]))
            {
                var voxel = Single(world, "freetrain.world.structs.ConstructionSite+VoxelImpl");
                Assert.Equal("freetrain.world.structs.ConstructionSite+VoxelImpl+State", Member(voxel, "state").EnumType);
            }
            output.WriteLine($"{path}: {world.Normalization}");
        }
    }

    [Fact]
    public void BinaryAndSoapSavesOfOneWorldAdaptToEqualWorlds()
    {
        // The P10-03 gate: test1.ftgd and test2.ftgt (and the buildings and stadium pairs) are one world saved
        // in both encodings; adapted, they differ only in the name the owner typed.
        foreach (var (binaryPath, soapPath, names) in new[] { (Stable, StableSoap, ("test1", "test2")), (Buildings, BuildingsSoap, ("test3", "test4")), (Stadium, StadiumSoap, ("test5", "test6")) })
        {
            var binary = LegacyImport.Read(Sample(binaryPath));
            var soap = LegacyImport.Read(Sample(soapPath));
            Assert.Equal(names.Item1, Member(binary.WorldRoot, "name").String);
            Assert.Equal(names.Item2, Member(soap.WorldRoot, "name").String);
            Assert.Equal(LegacyWorld.CanonicalLines(binary.Bgm), LegacyWorld.CanonicalLines(soap.Bgm));
            var a = LegacyWorld.CanonicalLines(binary.World);
            var b = LegacyWorld.CanonicalLines(soap.World);
            Assert.Equal(a.Count, b.Count);
            var differing = Enumerable.Range(0, a.Count).Where(i => a[i] != b[i]).ToArray();
            Assert.Equal([0], differing);
            Assert.Equal(a[0].Replace($"s:5:{names.Item1}", $"s:5:{names.Item2}"), b[0]);
            Assert.DoesNotContain(a, l => l.StartsWith("unreachable"));
            Assert.Equal(binary.World.Libraries, soap.World.Libraries);
            // SOAP typed every untyped scalar and struct from the reviewed layouts.
            Assert.True(soap.Normalization.SoapScalarsTyped > 0);
            Assert.True(soap.Normalization.SoapStructsTyped >= 339 || binaryPath != Stable);
            output.WriteLine($"{soapPath}: {soap.Normalization}; {a.Count} objects");
        }
    }

    [Fact]
    public void SoapEnumNamesTakeThePinnedValues()
    {
        // .NET writes <__state>Unplaced</__state> and <_type>TARGET</_type>; NRBF writes value__.
        var binary = LegacyImport.Read(Sample(Stable));
        var soap = LegacyImport.Read(Sample(StableSoap));
        foreach (var world in new[] { binary, soap })
        {
            var states = world.World.Objects.Values.OfType<LegacyClass>().Where(c => c.TypeName == "freetrain.world.rail.Train")
                .Select(t => Member(t, "__state")).ToArray();
            Assert.Equal(4, states.Length);
            Assert.All(states, s => Assert.Equal(LegacyPrimitiveType.Byte, s.PrimitiveType));
            Assert.Equal(new long[] { 0, 0, 0, 1 }, states.Select(s => s.Int64).Order().ToArray());
            var view = Single(world, "freetrain.views.GlobalViewOptions");
            Assert.Equal(LegacyValue.Enum("freetrain.views.NightSpriteMode", LegacyPrimitiveType.Int32, 0), Member(view, "_nightSpriteMode"));
        }
    }

    [Fact]
    public void AdaptationIsDeterministic()
    {
        var data = Sample(BuildingsSoap);
        Assert.Equal(LegacyWorld.CanonicalSha256(LegacyImport.Read(data).World), LegacyWorld.CanonicalSha256(LegacyImport.Read(data).World));
    }

    [Fact]
    public void ExtensionIsOnlyALabel()
    {
        // ExAV reads exactly ".ftgd" as binary and anything else as SOAP (IMPORT-F03).
        var world = LegacyImport.Read(Sample(Stable), "test1.FTGD");
        Assert.Equal(".ftgd", world.FileExtension);
        var entry = Assert.Single(world.Adaptations, a => a.Kind == LegacyAdaptationKind.FormatterFromContent);
        Assert.Contains("SoapFormatter", entry.Detail);
        Assert.DoesNotContain(LegacyImport.Read(Sample(StableSoap), "a.ftgt").Adaptations, a => a.Kind == LegacyAdaptationKind.FormatterFromContent);
        Assert.Contains(LegacyImport.Read(Sample(StableSoap), "a.ftgd").Adaptations, a => a.Kind == LegacyAdaptationKind.FormatterFromContent);
        Assert.Null(LegacyImport.Read(Sample(Stable)).FileExtension);
    }

    // ------------------------------------------------------------------ older profiles

    [Fact]
    public void Exav04SampleLiftsToTheStableLayout()
    {
        if (OptionalSample(Exav04) is not { } data) return;
        var world = LegacyImport.Read(data, "データ０１.ftgd");
        Assert.Equal(LegacyProfileId.Exav04, world.Profile.Id);
        Assert.Equal("0.4.3255.7465", world.Profile.CoreVersion);
        var adapted = world.Adaptations.Where(a => a.Kind is LegacyAdaptationKind.MemberDefaulted or LegacyAdaptationKind.MemberRepaired
            or LegacyAdaptationKind.MemberDropped or LegacyAdaptationKind.MemberWidened).Select(a => a.TypeName).ToHashSet();
        // All thirteen reviewed 0.4 differences occur in this city.
        Assert.Equal(LegacyLayoutAdapters.Rules.Keys.Order(StringComparer.Ordinal), adapted.Order(StringComparer.Ordinal));
        var table = LegacyProfileTable.Default;
        foreach (var c in world.World.Objects.Values.OfType<LegacyClass>())
            if (table.Layouts.TryGetValue(c.TypeName, out var layouts) && layouts.Stable is { } stable)
                Assert.Equal(stable.Members.Select(m => m.Name), c.Members.Select(m => m.Name));
        // The [OnDeserialized] repairs: zeroed history arrays and summary views on their history.
        var recorder = Single(world, "freetrain.world.accounting.TransactionHistory+Recorder");
        Assert.Equal([32], Assert.IsType<LegacyArray>(world.World.Objects[Member(recorder, "_dayAgoTotal").ReferenceId]).Lengths);
        Assert.Equal(13 * 8, Assert.IsType<LegacyArray>(world.World.Objects[Member(recorder, "_monthAgoTotal").ReferenceId]).PrimitiveData!.Length);
        var history = world.World.Objects.First(p => p.Value is LegacyClass { TypeName: "freetrain.world.accounting.TransactionHistory" });
        var summary = Assert.IsType<LegacyClass>(world.World.Objects[Member((LegacyClass)history.Value, "dayAgo").ReferenceId]);
        Assert.Equal("freetrain.world.accounting.TransactionHistory+DayAgoTransactionSummary", summary.TypeName);
        Assert.Equal(LegacyValue.Reference(history.Key), Member(summary, "history"));
        // Widened and defaulted members.
        Assert.Equal(LegacyPrimitiveType.Int64, Member(Single(world, "freetrain.world.terrain.MountainVoxel"), "treePrice").PrimitiveType);
        Assert.True(Member(Single(world, "freetrain.world.rail.Train"), "boughtThisTrain").IsNull);
        Assert.Equal(LegacyValue.Enum("freetrain.world.rail.ThinPlatform+PassagewayRailType", LegacyPrimitiveType.Int32, 0),
            Member(Single(world, "freetrain.world.rail.ThinPlatform+StairPlatform"), "passagewayRailType"));
        Assert.Equal(LegacyValue.Primitive(LegacyPrimitiveType.Int32, 0), Member(Single(world, "freetrain.world.structs.StationListenerImpl"), "XYSize"));
        // Every source object survives apart from inlined strings and enums.
        Assert.Equal(world.Source.World.Objects.Values.Count(n => n is not LegacyString && !(n is LegacyClass { Members: [{ Name: "value__" }] })) +
                     world.Normalization.SyntheticObjects, world.World.Objects.Count);
        foreach (var a in world.Adaptations) output.WriteLine($"{a.Kind} {a.TypeName}.{a.Member} ×{a.Count} {a.Detail}");
    }

    [Fact]
    public void Exav062SampleLiftsItsThreeDifferences()
    {
        if (OptionalSample(Exav062) is not { } data) return;
        var world = LegacyImport.Read(data);
        Assert.Equal(LegacyProfileId.Exav06, world.Profile.Id);
        var adapted = world.Adaptations.Where(a => a.Kind is LegacyAdaptationKind.MemberDefaulted or LegacyAdaptationKind.MemberWidened)
            .Select(a => a.TypeName).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["freetrain.finance.stock.Economy", "freetrain.world.rail.Train", "freetrain.world.terrain.MountainVoxel"], adapted);
        Assert.Equal(61_501, world.Adaptations.Single(a => a.Kind == LegacyAdaptationKind.MemberWidened).Count);
        Assert.DoesNotContain(world.Adaptations, a => a.Kind is LegacyAdaptationKind.MemberRepaired or LegacyAdaptationKind.MemberDropped
            or LegacyAdaptationKind.UnknownType or LegacyAdaptationKind.UnmeasuredLayout);
    }

    // ------------------------------------------------------------------ rejections

    [Theory]
    [InlineData("3.1.1.40", LegacyImport.Alpha3Unsupported, ".ftgd3")]
    [InlineData("1.0.2345", LegacyImport.FreeTrainExUnsupported, "STRETCH-OG-SAVES")]
    [InlineData("1.0.1.00", LegacyImport.UnknownProfile, "1.0.1.00")]
    [InlineData("2.0.2.11", LegacyImport.UnknownProfile, "OWNER-IMPORT-D6")]
    [InlineData("0.5.3326", LegacyImport.UnknownProfile, "0.5.3326")]
    public void CoreVersionsOutsideTheProfilesAreRejected(string version, string code, string detail)
    {
        var error = Rejects(Patch(Sample(Stable), "Version=2.1.1.12", "Version=" + version));
        Assert.Equal(code, error.Code);
        Assert.Contains(detail, error.Message);
        Assert.True(error.Offset > 0);
    }

    [Fact]
    public void SoapCoreVersionIsReadFromTheNamespace()
    {
        var error = Rejects(Patch(Sample(StableSoap), "Version%3D2.1.1.12", "Version%3D3.1.1.40"));
        Assert.Equal(LegacyImport.Alpha3Unsupported, error.Code);
        Assert.True(error.Line > 0);
    }

    [Fact]
    public void AnOlderProfileWithStableLayoutsIsAMismatch()
    {
        // A stable save claiming core 0.4 has stable Station/Train layouts where 0.4's are measured.
        var error = Rejects(Patch(Sample(Stable), "Version=2.1.1.12", "Version=0.4.3255"));
        Assert.Equal(LegacyImport.LayoutProfileMismatch, error.Code);
        Assert.Contains("exav-0.4", error.Message);
    }

    [Fact]
    public void UnknownRootLevelTypesAreRejectedWithTheirOffset()
    {
        var data = Sample(Stable);
        var other = Rejects(Patch(data, "freetrain.world.rail.SpeedLimit", "freetrain.world.rail.SpeedLimiX"));
        Assert.Equal(LegacyImport.UnknownRootType, other.Code);
        Assert.Contains("World.otherObjects Values", other.Message);
        Assert.Contains("SpeedLimiX", other.Message);
        Assert.True(other.Offset > 0);
        var member = Rejects(Patch(data, "freetrain.views.GlobalViewOptions", "freetrain.views.GlobalViewOptionX"));
        Assert.Equal(LegacyImport.UnknownRootType, member.Code);
        Assert.Contains("World.viewOptions holds freetrain.views.GlobalViewOptionX", member.Message);
        var bgm = Rejects(Patch(data, "freetrain.contributions.sound.BGMContribution", "freetrain.contributions.sound.BGMContributioX"));
        Assert.Equal(LegacyImport.UnknownRootType, bgm.Code);
        // The World root itself (a length-prefixed name: only exact "freetrain.world.World" strings).
        var root = Rejects(Patch(data, "\u0015freetrain.world.World", "\u0015freetrain.world.Worle"));
        Assert.Equal(LegacyImport.UnknownRootType, root.Code);
    }

    [Fact]
    public void AKnownTypeWithAnUnreviewedLayoutIsRejected()
    {
        var error = Rejects(Patch(Sample(Stable), "boughtThisTrain", "boughtThisTraiX"));
        Assert.Equal(LegacyImport.UnknownLayout, error.Code);
        Assert.Contains("freetrain.world.rail.Train", error.Message);
        // The SOAP members are empty elements (a reference or xsi:null).
        var soap = Rejects(Patch(Sample(StableSoap), "<boughtThisTrain ", "<boughtThisTraiX "));
        Assert.Equal(LegacyImport.UnknownLayout, soap.Code);
        Assert.True(soap.Line > 0);
    }

    [Fact]
    public void BzipAndUnknownWrappersStayReaderRejections()
    {
        var data = Sample(Stable);
        data[0] = (byte)'B';
        data[1] = (byte)'Z';
        var error = Rejects(data, "old.ftgd");
        Assert.Equal(LegacySaveReader.BzipUnsupported, error.Code);
        Assert.Contains("STRETCH-OG-SAVES", error.Message);
    }

    [Fact]
    public void BadSoapScalarsAreRejectedPrecisely()
    {
        var data = Sample(StableSoap);
        var state = Rejects(Patch(data, "<__state>Unplaced</__state>", "<__state>Unplacex</__state>"));
        Assert.Equal(LegacyImport.InvalidSoapEnum, state.Code);
        Assert.Contains("Unplacex", state.Message);
        Assert.True(state.Line > 0);
        var water = Rejects(Patch(data, "<waterLevel>2</waterLevel>", "<waterLevel>x</waterLevel>"));
        Assert.Equal(LegacyImport.UntypedSoapValue, water.Code);
        Assert.Contains("freetrain.world.World.waterLevel", water.Message);
    }
}
