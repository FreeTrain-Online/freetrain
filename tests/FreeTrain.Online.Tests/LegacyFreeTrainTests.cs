using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// Saves of FreeTrain and FreeTrain Ex (FreeTrain.Core 1.0.*). The two sample pairs were saved by FreeTrain Ex of
// 2005-09-03 and FreeTrain of 2007-06-04, each world in both formats.
// FREETRAIN_LEGACY_REPORT_OUTPUT=<dir> writes their EN/JA reports there, to review and refresh the golden files.
public sealed class LegacyFreeTrainTests
{
    private const string Samples = "tests/fixtures/legacy-samples/";
    private const string Ex = "freetrainex-20050903", Original = "freetrain-20070604";
    // Not in the repository: a 330 MB FreeTrain Ex save of a 1000 × 1000 map from 2008.
    private const string Horitake = "tmp/堀竹鉄道株式会社.ftgt";
    // Not in the repository: a map of FreeTrain Ex's signal test build of March 2008.
    private const string Signals = "tmp/新信号システム導入マップ.ftgd";
    private const string FenceId = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-0";

    private static readonly Lazy<LegacyContributionCatalog> catalog = new(() =>
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(
            PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()));
    });
    private static readonly Lazy<LegacyPortDefinitions> definitions = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));

    private static string PathOf(string path) => Path.Combine(LegacyPortWorldTests.Root(), path);
    private static byte[] Sample(string name) => File.ReadAllBytes(PathOf(Samples + name));
    private static LegacyImportAnalysis Analyse(byte[] data, string name) => LegacyImportAnalysis.Run(data, name, catalog.Value, definitions.Value);
    private static LegacyPortWorld Build(LegacyImportPlan plan)
    {
        Assert.True(plan.Valid, string.Join("; ", plan.Violations));
        return LegacyPortWorldBuilder.Build(plan, catalog.Value, RailwayProfiles.Bundled, new string('0', 64));
    }

    // ------------------------------------------------------------------ samples

    [Theory]
    [InlineData(Ex, "1.0.2072.24972")]
    [InlineData(Original, "1.0.2711.20970")]
    public void BothFormatsOfASampleAreOneWorldOfReviewedLayouts(string sample, string version)
    {
        var binary = LegacyImport.Read(Sample(sample + ".ftgd"));
        var soap = LegacyImport.Read(Sample(sample + ".ftgt"));
        foreach (var world in new[] { binary, soap })
        {
            Assert.Equal(LegacyProfileId.FreeTrain10, world.Profile.Id);
            Assert.Equal(version, world.Profile.CoreVersion);
            Assert.DoesNotContain(world.Adaptations, a => a.Kind is LegacyAdaptationKind.UnknownType or LegacyAdaptationKind.UnmeasuredLayout);
        }
        // SOAP shortens this system assembly's name.
        static IEnumerable<string> Lines(LegacyWorld world) => LegacyWorld.CanonicalLines(world.World)
            .Select(l => l.Replace("81:System.Drawing, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", "14:System.Drawing"));
        Assert.Equal(Lines(binary), Lines(soap));
        var model = LegacyWorldMapper.Map(binary);
        Assert.Empty(model.Omissions);
        Assert.Equal((3, 15), (model.Trains.Count, model.Trains.Sum(t => t.Cars.Count)));
    }

    [Fact]
    public void TheOriginalFreeTrainSampleImportsWholeWithTheBundledPlugins()
    {
        var report = Analyse(Sample(Original + ".ftgd"), Original + ".ftgd").Report;
        AssertGolden(report, Original);
        Assert.False(report.Partial);
        Assert.Equal((18, 18), (report.Totals.Ids, report.Totals.IdsImported));
    }

    [Fact]
    public void TheFreeTrainExSampleLacksOnlyOptionalPlugins()
    {
        var report = Analyse(Sample(Ex + ".ftgd"), Ex + ".ftgd").Report;
        AssertGolden(report, Ex);
        // The seven others are all in AdditionalPluginSet; with it, every one imports.
        Assert.Equal((18, 11, 7), (report.Totals.Ids, report.Totals.IdsImported, report.Totals.IdsOmitted));
        Assert.All(report.Plugins, p => Assert.Equal("v2", p.Suite));
    }

    private static void AssertGolden(LegacyImportReport report, string name)
    {
        string[] locales = ["en", "ja"];
        if (Environment.GetEnvironmentVariable("FREETRAIN_LEGACY_REPORT_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            foreach (var locale in locales) File.WriteAllText(Path.Combine(output, $"{name}.{locale}.txt"), report.ToText(locale));
        }
        foreach (var locale in locales)
        {
            var text = report.ToText(locale);
            Assert.DoesNotContain("ExAV", text.Replace("FreeTrainExAVer", ""));
            Assert.Equal(File.ReadAllText(PathOf($"{Samples}reports/{name}.{locale}.txt")), text);
        }
    }

    [Theory]
    [InlineData(Ex)]
    [InlineData(Original)]
    public void SamplesConvertAndRunForADay(string sample)
    {
        var world = Build(Analyse(Sample(sample + ".ftgt"), sample + ".ftgt").Plan);
        var session = LegacyPortWorldBuilder.Admit(world.Save, RailwayProfiles.Bundled);
        Assert.Equal(world.Save, SaveCodec.Write(session));
        var before = session.World.Fleet!.Trains.Select(t => t.Head.State).ToArray();
        for (var minute = 0; minute < 24 * 60; minute++) session.AdvanceOneMinute();
        Assert.NotEqual(before, session.World.Fleet!.Trains.Select(t => t.Head.State));
        var save = SaveCodec.Write(session);
        Assert.Equal(save, SaveCodec.Write(LegacyPortWorldBuilder.Admit(save, RailwayProfiles.Bundled)));
    }

    [LegacySampleFact(Horitake)]
    public void TheLargeFreeTrainExMapConverts()
    {
        using var stream = File.OpenRead(PathOf(Horitake));
        var analysis = LegacyImportAnalysis.Run(stream, Path.GetFileName(Horitake), catalog.Value, definitions.Value,
            limits: LegacyReadLimits.ForFileBytes(512L * 1024 * 1024));
        var model = analysis.Model;
        Assert.Equal(new LegacyLocation(1000, 1000, 21), model.Size);
        // A block signal plugin's own object.
        Assert.Equal("freetrain.world.rail.signal.blocksystem.BlockAreaHolder", Assert.Single(model.Omissions).TypeName);
        // Slopes and piers do not name their owners in the file; every one is found.
        var rails = model.Traffic.Where(t => t.Rail is not null).ToDictionary(t => t.SourceId);
        var slopes = rails.Values.Where(t => t.Rail!.Kind == LegacyRailKind.Slope).ToLookup(t => t.Rail!.SlopeEntityId!.Value);
        Assert.NotEmpty(slopes);
        Assert.All(slopes, s => Assert.Equal([0, 1, 2, 3], s.Select(t => t.Rail!.Pattern.Level!.Value).Order()));
        var piers = model.DerivedVoxels.Where(d => d.Kind == LegacyVoxelKind.BridgePier).ToArray();
        Assert.NotEmpty(piers);
        Assert.All(piers, p => Assert.True(rails.ContainsKey(p.OwnerId) || slopes.Contains(p.OwnerId)));
        var world = Build(analysis.Plan);
        Assert.Equal(1000, world.State!.World.Terrain.Space.HorizontalSize);
        Assert.Equal(7, world.Notes.Count(n => n.Detail.StartsWith("terrace buried", StringComparison.Ordinal)));
    }

    [LegacySampleFact(Signals)]
    public void TheMapOfTheSignalTestBuildConverts()
    {
        var analysis = Analyse(File.ReadAllBytes(PathOf(Signals)), Path.GetFileName(Signals));
        Assert.Equal("freetrain.world.rail.signal.passmonitor.RelationHolder", Assert.Single(analysis.Model.Omissions).TypeName);
        // 22 signals, 25 monitoring points and an ordinary signal of an optional plugin.
        Assert.Equal(48, analysis.Plan.Removals.Count(r => r.Kind == LegacyObjectKind.Signal));
        Assert.Equal(48, analysis.Plan.Adjustments.Count(a => a.Kind == LegacyAdjustmentKind.PlainTrack));
        Assert.Equal(1823, analysis.Model.Development.Ulvs.Count);
        Assert.True(analysis.Plan.Valid);
    }

    // ------------------------------------------------------------------ what FreeTrain saves differently

    /// <summary>The Ex sample with objects added to its world, as FreeTrain Ex saves them.</summary>
    private sealed class Patch
    {
        private readonly LegacyWorld source = LegacyImport.Read(Sample(Ex + ".ftgd"));
        private readonly Dictionary<int, LegacyNode> objects;
        private readonly LegacyLocation size;
        private int next;

        public Patch()
        {
            objects = new(source.World.Objects);
            next = objects.Keys.Max() + 1;
            var root = (LegacyClass)objects[source.World.RootId];
            var s = (LegacyClass)objects[root.Values("size").Single().ReferenceId];
            size = new((int)s.Values("x").Single().Int64, (int)s.Values("y").Single().Int64, (int)s.Values("z").Single().Int64);
        }

        public static LegacyValue Int(int value) => LegacyValue.Primitive(LegacyPrimitiveType.Int32, unchecked((ulong)value));

        public int Add(string type, params (string Name, LegacyValue Value)[] members)
        {
            objects.Add(next, new LegacyClass(type, null, members.Select(m => new LegacyMember(m.Name, m.Value)).ToArray(), 0));
            return next++;
        }

        public int AddArray(int length, Dictionary<long, LegacyValue> values)
        {
            objects.Add(next, new LegacyArray([length], [0], LegacyBinaryType.Object, default, length, null, values, 0));
            return next++;
        }

        public LegacyValue At(LegacyLocation p) => LegacyValue.Reference(Add("freetrain.world.Location", ("x", Int(p.X)), ("y", Int(p.Y)), ("z", Int(p.Z))));

        public void Place(LegacyLocation p, int voxel)
        {
            var at = new WorldSpace(size.X, size.Y, size.Z).ToStorage(new(p.X, p.Y, p.Z));
            int h = at.H, v = at.V;
            var root = (LegacyClass)objects[source.World.RootId];
            var store = (LegacyClass)objects[root.Values("voxels").Single().ReferenceId];
            var indexId = store.Values("index").Single().ReferenceId;
            var index = (LegacyArray)objects[indexId];
            var outer = ((long)(h / 8) * index.Lengths[1] + v / 8) * index.Lengths[2] + p.Z;
            if (!index.Values.TryGetValue(outer, out var reference))
            {
                reference = LegacyValue.Reference(next);
                objects.Add(next++, new LegacyArray([8, 8], [0, 0], LegacyBinaryType.Object, default, 64, null, [], 0));
                objects[indexId] = With(index, outer, reference);
            }
            var block = (LegacyArray)objects[reference.ReferenceId];
            var inner = h % 8 * 8 + v % 8;
            Assert.False(block.Values.ContainsKey(inner), $"{p} is occupied");
            objects[reference.ReferenceId] = With(block, inner, LegacyValue.Reference(voxel));
        }

        private static LegacyArray With(LegacyArray a, long at, LegacyValue value) =>
            new([.. a.Lengths], [.. a.LowerBounds], a.ElementType, a.ElementInfo, a.Count, null, new(a.Values) { [at] = value }, a.Offset);

        /// <summary>Changes the first object of a type.</summary>
        public void Change(string type, Func<LegacyClass, LegacyMember[]> members)
        {
            var (id, node) = objects.Where(o => o.Value is LegacyClass c && c.TypeName == type).OrderBy(o => o.Key).First();
            objects[id] = new LegacyClass(type, null, members((LegacyClass)node), 0);
        }

        public LegacyWorldModel Map() => LegacyWorldMapper.Map(new(source.Profile, source.Source, ".ftgd", source.Bgm,
            new(0, 0, source.World.RootId, objects, new(source.World.Libraries), new(source.World.ClassLayouts), objects.Count), source.Adaptations, source.Normalization));
    }

    private const string Rail = "freetrain.world.rail.";
    // An empty stretch of the sample, two voxels above its ground.
    private static readonly LegacyLocation SlopeBase = new(90, 60, 4);

    /// <summary>SlopeRailRoad.createSlope, climbing east, with its bridge piers down to the ground.</summary>
    private static int AddSlope(Patch patch)
    {
        var entity = patch.Add(Rail + "SlopeEntity", ("onEntityRemoved", LegacyValue.Null));
        for (var i = 0; i < 4; i++)
        {
            LegacyLocation low = SlopeBase with { X = SlopeBase.X + i }, high = low with { Z = low.Z + 1 };
            var (rail, other) = i < 2 ? (low, high) : (high, low);
            // Slope patterns 28 + 4 per direction (north, east, south, west) + level.
            var pattern = patch.Add(Rail + "RailPattern+ReferenceImpl", ("id", Patch.Int(28 + 4 + i)));
            var road = patch.Add(Rail + "SlopeRailRoad", ("pattern", LegacyValue.Reference(pattern)));
            patch.Place(rail, patch.Add("freetrain.world.TrafficVoxel", ("loc", patch.At(rail)), ("_railRoad", LegacyValue.Reference(road))));
            patch.Place(other, patch.Add(Rail + (i < 2 ? "SlopeRailRoad+SlopeFillerVoxel" : "SlopeRailRoad+SlopeSupportVoxel"),
                ("loc", patch.At(other)), ("_entity", LegacyValue.Reference(entity))));
            for (var z = low.Z - 1; z >= 2; z--)
                patch.Place(low with { Z = z }, patch.Add(Rail + "BridgePierVoxel+DefaultImpl", ("loc", patch.At(low with { Z = z }))));
        }
        return entity;
    }

    [Fact]
    public void SlopesAndPiersFindTheOwnersFreeTrainDoesNotSave()
    {
        var patch = new Patch();
        var entity = AddSlope(patch);
        var model = patch.Map();
        Assert.Empty(model.Omissions);
        var slope = model.Traffic.Where(t => t.Rail?.SlopeEntityId == entity).ToArray();
        Assert.Equal([0, 1, 2, 3], slope.Select(t => t.Rail!.Pattern.Level!.Value).Order());
        var piers = model.DerivedVoxels.Where(d => d.Kind == LegacyVoxelKind.BridgePier && d.OwnerId == entity).ToArray();
        Assert.Equal(8, piers.Length);

        var plan = LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value);
        var world = Build(plan);
        var id = Assert.Single(world.State!.World.Slopes).EntityId;
        var voxels = world.State.World.Voxels.Where(v => v.Position.Y == SlopeBase.Y && v.Position.X >= SlopeBase.X && v.Position.X < SlopeBase.X + 4).ToArray();
        Assert.Equal(8, voxels.Count(v => v.Kind == RailwayVoxelKind.Pier && v.SupportedOwnerId == id));
    }

    [Fact]
    public void APierUnderNothingIsOmitted()
    {
        var patch = new Patch();
        var pier = patch.Add(Rail + "BridgePierVoxel+DefaultImpl", ("loc", patch.At(SlopeBase)));
        patch.Place(SlopeBase, pier);
        var omission = Assert.Single(patch.Map().Omissions);
        Assert.Equal((pier, LegacyOmissionReason.UnexpectedLayout), (omission.SourceId, omission.Reason));
    }

    [Fact]
    public void FencesOnEmptyGroundKeepTheirPlace()
    {
        var patch = new Patch();
        var ground = SlopeBase with { Z = 2 };
        var fence = LegacyValue.Reference(patch.Add("freetrain.framework.plugin.Contribution+ReferenceImpl", ("id", LegacyValue.InlineString(FenceId))));
        int Dummy(LegacyLocation p, Dictionary<long, LegacyValue> sides) => patch.Add(LegacyWorldMapper.FenceVoxel, ("loc", patch.At(p)),
            ("fence", LegacyValue.Reference(patch.AddArray(4, sides))), ("showFence", LegacyValue.Primitive(LegacyPrimitiveType.Boolean, 1)));
        patch.Place(ground, Dummy(ground, new() { [1] = fence }));
        // Its fences taken away again, the placeholder is nothing.
        var bare = ground with { X = ground.X + 1 };
        patch.Place(bare, Dummy(bare, []));
        var model = patch.Map();
        Assert.Empty(model.Omissions);
        Assert.Equal(ground, Assert.Single(model.FenceHosts).Location);

        var plan = LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value);
        var city = Build(plan).State!.World.City!.State;
        var built = Assert.Single(city.Fences);
        Assert.Equal((new Location(ground.X, ground.Y, ground.Z), 1), (built.Location, built.Side));
    }

    [Fact]
    public void AMultipliedPopulationNamesItsContribution()
    {
        const string listener = "freetrain.world.structs.StationListenerImpl";
        var before = LegacyWorldMapper.Map(LegacyImport.Read(Sample(Ex + ".ftgd"))).Listeners;
        var patch = new Patch();
        patch.Change(listener, c => c.Members.Select(m => m.Name != "population" ? m : new LegacyMember("population", LegacyValue.Reference(
            patch.Add("freetrain.contributions.population.MultiplierPopulation", ("factor", Patch.Int(3)), ("core", m.Value))))).ToArray());
        var after = patch.Map().Listeners;
        Assert.NotNull(before[0].Population);
        Assert.Equal(before.Select(l => l.Population), after.Select(l => l.Population));
    }

    [Fact]
    public void AnUnknownPluginObjectOfTheWorldIsOmitted()
    {
        var data = Sample(Ex + ".ftgd");
        var name = "freetrain.world.subsidiaries.SubsidiaryMarket"u8;
        var renamed = "freetrain.world.subsidiaries.SubsidiaryMarkeX"u8;
        var count = 0;
        for (int at; (at = data.AsSpan().IndexOf(name)) >= 0; count++) renamed.CopyTo(data.AsSpan(at));
        Assert.True(count > 0);
        var omission = Assert.Single(LegacyWorldMapper.Map(LegacyImport.Read(data)).Omissions);
        Assert.Equal((Encoding.ASCII.GetString(renamed), LegacyOmissionReason.UnknownPlacedType, "World.otherObjects"), (omission.TypeName, omission.Reason, omission.Where));
    }

    /// <summary>The Ex sample as read, with one object of a class it does not have.</summary>
    private static LegacySaveDocument Declaring(string type, params (string Name, LegacyBinaryType Type, LegacyTypeInfo Info, LegacyValue Value)[] members)
    {
        var d = LegacySaveReader.Read(Sample(Ex + ".ftgd"));
        var id = d.World.Objects.Keys.Max() + 1;
        var objects = new Dictionary<int, LegacyNode>(d.World.Objects)
            { [id] = new LegacyClass(type, null, members.Select(m => new LegacyMember(m.Name, m.Value)).ToArray(), 0) };
        var layouts = new Dictionary<int, LegacyClassLayout>(d.World.ClassLayouts)
            { [id] = new(type, null, members.Select(m => m.Name).ToArray(), members.Select(m => m.Type).ToArray(), members.Select(m => m.Info).ToArray()) };
        return new(d.Encoding, d.Bgm, new(0, 0, d.World.RootId, objects, new(d.World.Libraries), layouts, objects.Count), 0, 0, d.Statistics);
    }

    [Fact]
    public void CachedLandValuesAreWidened()
    {
        const string ulv = "freetrain.world.development.ULV";
        var info = new LegacyTypeInfo(LegacyPrimitiveType.Int32, null, null);
        var world = LegacyImport.Adapt(Declaring(ulv, ("landValue", LegacyBinaryType.Primitive, info, Patch.Int(-7)),
            ("entityValue", LegacyBinaryType.Primitive, info, Patch.Int(1200))));
        var lifted = Assert.Single(world.World.Objects.Values.OfType<LegacyClass>(), c => c.TypeName == ulv);
        Assert.Equal([(LegacyPrimitiveType.Int64, -7L), (LegacyPrimitiveType.Int64, 1200L)], lifted.Members.Select(m => (m.Value.PrimitiveType, m.Value.Int64)));
    }

    [Fact]
    public void ADelegateOfAStaticMethodHasNoTarget()
    {
        const string holder = "System.DelegateSerializationHolder";
        var world = LegacyImport.Adapt(Declaring(holder,
            ("Delegate", LegacyBinaryType.SystemClass, new(LegacyPrimitiveType.None, holder + "+DelegateEntry", null), LegacyValue.Null)));
        Assert.Contains(world.World.Objects.Values.OfType<LegacyClass>(), c => c.TypeName == holder && c.Members.Count == 1);
        // ExAV ran on .NET 2.0, which writes the method.
        Assert.False(LegacyProfileTable.Default.VariableLayouts[holder].Fits(["Delegate"], null));
    }

    [Theory]
    [InlineData("passmonitor.PassMonitorSignal")]
    [InlineData("passmonitor.MonitoringPoint")]
    [InlineData("blocksystem.BlockSystemSignal")]
    public void ASignalOfAPluginLeavesPlainTrack(string type)
    {
        var patch = new Patch();
        LegacyValue Object(string name, string member, LegacyValue value) => LegacyValue.Reference(patch.Add(name, (member, value)));
        // Straight north-south track (pattern 0), the signal facing north.
        var signal = patch.Add(Rail + "signal." + type, ("pattern", Object(Rail + "RailPattern+ReferenceImpl", "id", Patch.Int(0))),
            ("type", Object("freetrain.framework.plugin.Contribution+ReferenceImpl", "id", LegacyValue.InlineString("{39356D8C-87AB-479B-AD30-4F46892D6DFE}"))),
            ("direction", Object("freetrain.world.Direction+ReferenceImpl", "index", Patch.Int(0))));
        patch.Place(SlopeBase, patch.Add("freetrain.world.TrafficVoxel", ("loc", patch.At(SlopeBase)), ("_railRoad", LegacyValue.Reference(signal))));
        var model = patch.Map();
        Assert.Empty(model.Omissions);
        var plan = LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value);
        Assert.Contains(plan.Removals, r => r.SourceId == signal && r.Kind == LegacyObjectKind.Signal);
        var rail = Build(plan).State!.World.At(new(SlopeBase.X, SlopeBase.Y, SlopeBase.Z))!.Traffic!.Rail!;
        Assert.Equal((RailwayHandler.Normal, 0), (RailwayProfiles.Bundled.Resolve(rail.Definition).Handler, rail.Pattern));
    }

    [Fact]
    public void ATrainHeldAtAPluginSignalMovesOn()
    {
        var patch = new Patch();
        patch.Change(Rail + "Train", c => c.Members.Select(m => m.Name != "__state" ? m
            : new LegacyMember(m.Name, LegacyValue.Enum(Rail + "Train+State", LegacyPrimitiveType.Byte, 5))).ToArray());
        var model = patch.Map();
        var held = Assert.Single(model.Trains, t => t.State == 5);
        var built = Build(LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value));
        var id = built.Identities[held.SourceId]; var session = built.State!;
        Assert.Equal(TrainOperationalState.StoppingAtSignal, session.World.Fleet!.Train(id).State);
        for (var minute = 0; minute < 60; minute++) session.AdvanceOneMinute();
        Assert.NotEqual(TrainOperationalState.StoppingAtSignal, session.World.Fleet!.Train(id).State);
    }

    [Fact]
    public void TerrainAboveTheGroundIsLeftOut()
    {
        var patch = new Patch();
        var fence = LegacyValue.Reference(patch.Add("freetrain.framework.plugin.Contribution+ReferenceImpl", ("id", LegacyValue.InlineString(FenceId))));
        var slope = patch.Add("freetrain.world.terrain.MountainVoxel", ("loc", patch.At(SlopeBase)), ("heightData", Patch.Int(0x1234)), ("treePrice", Patch.Int(0)),
            ("owned", LegacyValue.Primitive(LegacyPrimitiveType.Boolean, 0)), ("fence", LegacyValue.Reference(patch.AddArray(4, new() { [1] = fence }))));
        patch.Place(SlopeBase, slope);
        var model = patch.Map();
        Assert.Empty(model.Omissions);
        var world = Build(LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value));
        Assert.StartsWith("mountain voxel off ground level", Assert.Single(world.Notes, n => n.SourceId == slope).Detail);
        Assert.Empty(world.State!.World.City!.State.Fences);
    }

    [Fact]
    public void AMapWithTooManyObjectsIsNotAnInvalidSave()
    {
        var patch = new Patch();
        var model = patch.Map();
        var space = new WorldSpace(model.Size.X, model.Size.Y, model.Size.Z);
        var taken = model.Voxels.Select(v => v.Location).ToHashSet();
        var added = 0;
        for (var v = 0; v < space.VerticalSize && added <= ProtocolIdentity.MaximumRailwayVoxels; v++)
            for (var h = 0; h < space.HorizontalSize && added <= ProtocolIdentity.MaximumRailwayVoxels; h++)
            {
                var ground = model.GroundLevels[h * space.VerticalSize + v];
                var at = space.ToLocation(new(h, v, ground));
                var p = new LegacyLocation(at.X, at.Y, at.Z);
                if (ground < model.WaterLevel || taken.Contains(p)) continue;
                patch.Place(p, patch.Add("freetrain.world.land.LandPropertyVoxel", ("loc", patch.At(p)), ("fence", LegacyValue.Null)));
                added++;
            }
        Assert.Equal(ProtocolIdentity.MaximumRailwayVoxels + 1, added);
        model = patch.Map();
        var plan = LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value);
        var refused = Assert.Throws<LegacyConversionException>(() => Build(plan));
        Assert.Equal(("worldObjectLimit", null), ImportJobWorker.Failure(refused));
        Assert.Equal("invalidSave", ImportJobWorker.Failure(new LegacyConversionException("conversion: other")).Code);
    }
}
