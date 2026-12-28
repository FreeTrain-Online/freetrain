using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Persistence.Legacy;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-04: the typed legacy world model. See doc/parity/parity-legacy-import-model.md.
public sealed class LegacyWorldMapperTests(ITestOutputHelper output)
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
    private const string ContributionType = "freetrain.framework.plugin.Contribution+ReferenceImpl";

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static JsonElement Record(string path) => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path))).RootElement;

    private static LegacyWorld Adapt(string path) =>
        LegacyImport.Read(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path)), Path.GetFileName(path));

    private LegacyWorld? OptionalAdapt(string path)
    {
        var full = Path.Combine(RepositoryRoot(), path);
        if (File.Exists(full)) return LegacyImport.Read(File.ReadAllBytes(full), Path.GetFileName(full));
        output.WriteLine($"skipped: sample absent: {full}");
        return null;
    }

    private IEnumerable<(string Path, LegacyWorld World)> Samples()
    {
        foreach (var path in new[] { Stable, Buildings, Stadium, Exav04, Exav062 })
            if (OptionalAdapt(path) is { } world) yield return (path, world);
    }

    // ------------------------------------------------------------------ records

    [Fact]
    public void ModelRecordMatchesTheMapper()
    {
        var record = Record("doc/parity/legacy-import-model.json");
        Assert.Equal("P10-04", record.GetProperty("slice").GetString());
        Assert.Equal(LegacyWorldMapper.SourceDerivedTypes.Order(StringComparer.Ordinal),
            record.GetProperty("sourceDerivedTypes").EnumerateArray().Select(e => e.GetString()!));
        var handlers = record.GetProperty("reviewedClockHandlers");
        Assert.Equal(LegacyWorldMapper.ReviewedRepeated.Select(p => $"{p.Key.Type}.{p.Key.Method}/{p.Value}").Order(StringComparer.Ordinal),
            handlers.GetProperty("repeated").EnumerateArray().Select(e => $"{e.GetProperty("type").GetString()}.{e.GetProperty("method").GetString()}/{e.GetProperty("intervalMinutes").GetInt64()}"));
        Assert.Equal(LegacyWorldMapper.ReviewedOneShots.Select(p => $"{p.Type}.{p.Method}").Order(StringComparer.Ordinal),
            handlers.GetProperty("oneShot").EnumerateArray().Select(e => $"{e.GetProperty("type").GetString()}.{e.GetProperty("method").GetString()}"));
        Assert.Equal(LegacyWorldMapper.Limits.Select(l => l.Id), record.GetProperty("continuationLimits").EnumerateArray().Select(e => e.GetString()!));
        // Every source-derived type has a pinned source file in the record.
        var sources = record.GetProperty("sourceDerivedPaths").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
        Assert.Equal(LegacyWorldMapper.SourceDerivedTypes.Order(StringComparer.Ordinal), sources.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ContributionSlotsMirrorTheContract()
    {
        var contract = Record("doc/parity/legacy-import-contract.json");
        var slots = new SortedSet<string>(StringComparer.Ordinal);
        var clrTypes = new List<string>();
        var families = new HashSet<string>(StringComparer.Ordinal);
        foreach (var family in contract.GetProperty("families").EnumerateArray())
        {
            var id = family.GetProperty("id").GetString()!;
            families.Add(id);
            if (family.TryGetProperty("slots", out var s))
                foreach (var slot in s.EnumerateArray().Where(x => !x.TryGetProperty("via", out _)))
                    slots.Add($"{slot.GetProperty("type").GetString()}.{slot.GetProperty("member").GetString()}={id}");
            if (family.TryGetProperty("children", out var child))
                slots.Add($"{child.GetProperty("type").GetString()}.{child.GetProperty("member").GetString()}={id}");
            if (family.TryGetProperty("clrTypes", out var t)) clrTypes.AddRange(t.EnumerateArray().Select(x => x.GetString()!));
            if (family.TryGetProperty("arrays", out var a))
                Assert.Equal(["freetrain.world.Fence"], a.EnumerateArray().Select(x => x.GetProperty("elementType").GetString()));
        }
        Assert.Equal(slots, LegacyWorldMapper.ContributionSlots.Select(p => $"{p.Key.Type}.{p.Key.Member}={p.Value}").ToHashSet().Order(StringComparer.Ordinal));
        Assert.Subset(LegacyWorldMapper.MappedTypes().ToHashSet(StringComparer.Ordinal), clrTypes.ToHashSet(StringComparer.Ordinal));
        Assert.Contains("fences", families);
        Assert.Contains("account-genre-history", families);
    }

    // ------------------------------------------------------------------ samples against the P10-01 measurement

    [Fact]
    public void FamilyInstancesEqualTheContractMeasurement()
    {
        var measured = Record("doc/parity/legacy-import-samples.json").GetProperty("samples").EnumerateArray()
            .ToDictionary(s => s.GetProperty("localPath").GetString()!, s => s);
        var checkedSamples = 0;
        foreach (var (path, world) in Samples())
        {
            var model = LegacyWorldMapper.Map(world);
            Assert.Empty(model.Omissions);
            var sample = measured[path];
            Assert.Equal(sample.GetProperty("world").GetProperty("waterLevel").GetInt32(), model.WaterLevel);
            foreach (var family in sample.GetProperty("families").EnumerateArray())
            {
                var id = family.GetProperty("family").GetString()!;
                var instances = family.GetProperty("instances");
                if (instances.ValueKind == JsonValueKind.Object)
                    Assert.Equal(instances.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()), ByType(model, id));
                else
                    Assert.True(instances.GetInt32() == Count(model, id), $"{path} {id}: measured {instances.GetInt32()}, model {Count(model, id)}");
                if (family.TryGetProperty("children", out var children))
                    Assert.Equal(children.GetProperty("instances").GetInt32(), model.Trains.Sum(t => t.Cars.Count));
            }
            checkedSamples++;
        }
        Assert.True(checkedSamples >= 2);
    }

    /// <summary>Instances per type of a CLR-type family.</summary>
    private static Dictionary<string, int> ByType(LegacyWorldModel m, string family)
    {
        IEnumerable<string> types = family switch
        {
            "terrain" => m.Mountains.Select(_ => "freetrain.world.terrain.MountainVoxel").Concat(m.Terraces.Select(_ => "freetrain.world.terrain.terrace.TerraceVoxel")),
            "track" => m.Traffic.Where(t => t.Rail is { Kind: not (LegacyRailKind.PlatformLane or LegacyRailKind.Signal) }).Select(t => t.Rail!.TypeName)
                .Concat(m.DerivedVoxels.Where(d => d.Kind == LegacyVoxelKind.BridgePier).Select(d => d.TypeName))
                .Concat(m.Traffic.Where(t => t.Accessory?.Kind == LegacyAccessoryKind.RailroadCrossing).Select(t => t.Accessory!.TypeName)),
            "platforms" => m.Platforms.Select(p => p.TypeName),
            "land-property" => m.LandProperty.Select(_ => "freetrain.world.land.LandPropertyVoxel"),
            _ => throw new InvalidOperationException(family),
        };
        return types.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>Holder instances of a contribution family, as the P10-01 measurement counts them.</summary>
    private static int Count(LegacyWorldModel m, string family) => family switch
    {
        "departure-bells" => m.Platforms.Count,
        "stations" => m.Stations.Count,
        "signals" => m.Traffic.Count(t => t.Rail?.Kind == LegacyRailKind.Signal),
        "electric-poles" => m.Traffic.Count(t => t.Accessory?.Kind == LegacyAccessoryKind.ElectricPole),
        "trains" => m.Trains.Count,
        "roads" => m.Traffic.Count(t => t.Road is not null),
        "static-land" => m.Land.Count(l => l.Kind == LegacyLandKind.Static),
        "creeks" => m.Land.Count(l => l.Kind == LegacyLandKind.Creek),
        "plugin-land" => m.Land.Count(l => l.Kind is LegacyLandKind.Forest or LegacyLandKind.RiceField or LegacyLandKind.VinylHouse),
        "rail-side-structures" => m.Structures.Count(s => s.Kind == LegacyStructureKind.RailStationary),
        "commercial-structures" => m.Structures.Count(s => s.Kind == LegacyStructureKind.Commercial),
        "var-height-buildings" => m.Structures.Count(s => s.Kind == LegacyStructureKind.VarHeightBuilding),
        "half-voxel-structures" => m.Structures.Sum(s => (s.Fore is null ? 0 : 1) + (s.Back is null ? 0 : 1)),
        "stadiums" => m.Structures.Count(s => s.Kind == LegacyStructureKind.Stadium),
        "construction-sites" => m.ConstructionSites.Where(s => s.Completion is not null).Select(s => s.Completion!.TargetId)
            .Concat(m.Development.StationPlans.Where(p => p.Plan is not null && LegacyWorldMapper.CompletionTypes.Contains(p.Plan.TypeName)).Select(p => p.Plan!.SourceId))
            .Distinct().Count(),
        "account-genre-history" => m.Histories.Count(h => h.Genre is not null),
        "fences" => Fences(m).Sum(f => f.Slots.Count(s => s is not null)),
        "parked-cars" => m.Traffic.Count(t => t.Accessory?.Kind == LegacyAccessoryKind.ParkedCar),
        "road-accessories" => m.Traffic.Count(t => t.Accessory?.Kind == LegacyAccessoryKind.RoadAccessory),
        "land-plans" => m.Development.StationPlans.Count(p => p.Plan?.TypeName == "freetrain.world.development.LandPlan"),
        "account-genre-instruments" => m.Account.Debts.Count + (m.Bank?.Loans.Count ?? 0) + (m.Bank?.Deposits.Count ?? 0),
        "manual-train-controllers" => m.TrainControllers.Count(c => c.Kind == LegacyControllerKind.Manual),
        _ => throw new InvalidOperationException(family),
    };

    private static IEnumerable<LegacyFences> Fences(LegacyWorldModel m) => m.Mountains.Select(v => v.Fences).Concat(m.Terraces.Select(v => v.Fences))
        .Concat(m.Traffic.Select(v => v.Fences)).Concat(m.DerivedVoxels.Select(v => v.Fences)).Concat(m.Land.Select(v => v.Fences))
        .Concat(m.LandProperty.Select(v => v.Fences));

    [Fact]
    public void EveryContributionReferenceIsReadIntoAFamily()
    {
        foreach (var (path, world) in Samples())
        {
            var model = LegacyWorldMapper.Map(world);
            var graph = world.World;
            bool IsReference(LegacyValue v) => v.Kind == LegacyValueKind.Reference && graph.Objects[v.ReferenceId] is LegacyClass { TypeName: ContributionType };
            var references = graph.Objects.Values.Sum(n => n switch
            {
                LegacyClass c => c.Members.Count(m => IsReference(m.Value)),
                LegacyArray a => a.Values.Values.Count(IsReference),
                _ => 0,
            });
            Assert.True(references == model.Contributions.Count, $"{path}: {references} references, {model.Contributions.Count} read");
            Assert.All(model.Contributions, r => Assert.False(string.IsNullOrEmpty(r.Id)));
        }
    }

    // ------------------------------------------------------------------ binary and SOAP

    [Fact]
    public void BinaryAndSoapSavesMapToEqualModels()
    {
        foreach (var (binary, soap) in new[] { (Stable, StableSoap), (Buildings, BuildingsSoap), (Stadium, StadiumSoap) })
        {
            var a = Adapt(binary);
            var b = Adapt(soap);
            var left = Canonical(LegacyWorldMapper.Map(a), a.World);
            var right = Canonical(LegacyWorldMapper.Map(b), b.World);
            Assert.Equal(left, right);
        }
    }

    [Fact]
    public void MappingIsDeterministic()
    {
        var world = Adapt(Buildings);
        Assert.Equal(Json(LegacyWorldMapper.Map(world)), Json(LegacyWorldMapper.Map(Adapt(Buildings))));
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private static string Json(LegacyWorldModel model) => JsonSerializer.Serialize(model, Options);

    /// <summary>The model as JSON with source IDs replaced by breadth-first graph numbers (as
    /// <see cref="LegacyWorld.CanonicalLines"/> numbers objects), lists re-sorted by those numbers,
    /// and the encoding, profile and world name removed.</summary>
    private static string Canonical(LegacyWorldModel model, LegacyGraph graph)
    {
        var numbers = new Dictionary<int, int>();
        var queue = new Queue<int>();
        void Visit(LegacyValue v)
        {
            if (v.Kind == LegacyValueKind.Reference && numbers.TryAdd(v.ReferenceId, numbers.Count)) queue.Enqueue(v.ReferenceId);
        }
        Visit(LegacyValue.Reference(graph.RootId));
        while (queue.Count > 0)
            switch (graph.Objects[queue.Dequeue()])
            {
                case LegacyClass c: foreach (var m in c.Members) Visit(m.Value); break;
                case LegacyArray a: foreach (var (_, v) in a.Values.OrderBy(p => p.Key)) Visit(v); break;
            }
        var root = JsonNode.Parse(Json(model))!.AsObject();
        root.Remove("Profile");
        root.Remove("Name");
        return Renumber(root, numbers)!.ToJsonString();

        static JsonNode? Renumber(JsonNode? node, Dictionary<int, int> numbers)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (name, value) in o.ToArray())
                    {
                        var isId = (name.EndsWith("Id", StringComparison.Ordinal) || name.EndsWith("Ids", StringComparison.Ordinal)) &&
                                   name is not ("Id" or "InsertionId" or "NextInsertionId");
                        o[name] = isId ? MapIds(value, numbers) : Renumber(value?.DeepClone(), numbers);
                    }
                    return o;
                case JsonArray a:
                    var items = a.Select(i => Renumber(i?.DeepClone(), numbers)).ToList();
                    if (items.All(i => i is JsonObject x && (x.ContainsKey("SourceId") || x.ContainsKey("HolderId"))))
                        items = items.OrderBy(i => (int)(i!["SourceId"] ?? i["HolderId"])!).ThenBy(i => i!.ToJsonString(), StringComparer.Ordinal).ToList();
                    return new JsonArray(items.ToArray());
                default:
                    return node?.DeepClone();
            }
        }

        static JsonNode? MapIds(JsonNode? value, Dictionary<int, int> numbers) => value switch
        {
            null => null,
            JsonArray a => new JsonArray(a.Select(i => (JsonNode?)JsonValue.Create(numbers[(int)i!])).OrderBy(i => (int)i!).ToArray()),
            JsonObject o => Renumber(o.DeepClone(), numbers),
            _ => JsonValue.Create(numbers[(int)value]),
        };
    }

    // ------------------------------------------------------------------ stable sample in detail

    [Fact]
    public void StableSampleIsTypedInDetail()
    {
        var m = LegacyWorldMapper.Map(Adapt(Stable));
        Assert.Equal(("test1", new LegacyLocation(127, 127, 12), 2), (m.Name, m.Size, m.WaterLevel));
        Assert.Equal(127 * 127, m.GroundLevels.Count);
        // Voxels: the index's isometric positions agree with each voxel's own location (toXYZ).
        Assert.Equal(171, m.Voxels.Count);
        Assert.Equal([(LegacyVoxelKind.Mountain, 88), (LegacyVoxelKind.Traffic, 71), (LegacyVoxelKind.FatPlatform, 10), (LegacyVoxelKind.Structure, 2)],
            m.Voxels.GroupBy(v => v.Kind).OrderBy(g => g.Key).Select(g => (g.Key, g.Count())));
        // The station voxels belong to their stations.
        Assert.Equal(m.Stations.Select(s => s.SourceId).Order(), m.Voxels.Where(v => v.Kind == LegacyVoxelKind.Structure).Select(v => v.OwnerId!.Value).Order());
        Assert.Contains(m.Mountains, v => v.Location == new LegacyLocation(62, 22, 2) && v.HeightData == 272 && v.SouthWest == 1);
        Assert.All(m.Traffic, t => Assert.NotNull(t.Rail));
        Assert.Equal(61, m.Traffic.Count(t => t.Rail!.Kind == LegacyRailKind.Single));
        Assert.All(m.Traffic, t => Assert.Equal(4, t.Fences.Slots.Count));

        // Stations and platforms.
        Assert.Equal(["ST 1", "ST 2"], m.Stations.Select(s => s.Name));
        Assert.DoesNotContain(m.Stations, s => s.Detached);
        Assert.DoesNotContain(m.Platforms, p => p.Detached);
        Assert.All(m.Stations, s =>
        {
            Assert.Equal("{E1C41DF8-6C9B-465d-A798-2624551AC4FD}", s.Contribution);
            Assert.Equal(s.Contribution, s.StructureContribution);
            Assert.Null(s.HourHandle);
            Assert.NotNull(s.HourJustHandle);
            Assert.NotNull(s.SpecialListenerIds);
        });
        Assert.Equal([4, 2], m.Stations.Select(s => s.Trains.Today));
        Assert.All(m.Platforms, p =>
        {
            Assert.Equal((LegacyPlatformKind.Fat, 5, "{9B087AEA-6E9C-48cd-A1F3-1B774500752E}"), (p.Kind, p.Length, p.BellContribution));
            Assert.Equal(5, p.LaneRailIds.Count);
            Assert.Equal(5, p.PlatformVoxelIds.Count);
            Assert.Contains(p.HostId!.Value, m.Stations.Select(s => s.SourceId));
            Assert.All(p.LaneRailIds, id => Assert.Contains(m.Traffic, t => t.Rail!.SourceId == id && t.Rail.PlatformId == p.SourceId));
        });

        // Fleet: three starter trains without a purchase time, and TR1 bought at 131962.
        Assert.Equal(["３両高速編成", "５両中速編成", "７両低速編成", "TR1"], m.Trains.Select(t => t.Name));
        Assert.Equal([null, null, null, 131962L], m.Trains.Select(t => t.BoughtAt?.Minutes));
        var tr1 = m.Trains[3];
        Assert.Equal(("Moving", 3, LegacyControllerKind.Simple), (tr1.StateName, tr1.Cars.Count, tr1.Controller!.Kind));
        Assert.All(tr1.Cars, c => Assert.Equal(LegacyCarStateKind.Inside, c.State.Kind));
        Assert.Equal("{3983B298-ADB1-4905-94E5-03B7AAE5A221}-t", tr1.Cars.Single(c => c.Index == 2).Contribution);
        var root = Assert.Single(m.TrainGroups);
        Assert.Equal(("保有する列車", m.RootTrainGroupId), (root.Name, root.SourceId));
        Assert.Equal(m.Trains.Select(t => t.SourceId).Order(), root.ItemIds.Order());

        // Clock: due order, the one-shot of TR1 and 18 reviewed repeated timers.
        Assert.Equal((132234L, 177), (m.Clock.Current.Minutes, m.Clock.NextInsertionId));
        Assert.Equal(19, m.Clock.Entries.Count);
        var oneShot = Assert.Single(m.Clock.Entries, e => e.Kind == LegacyClockHandlerKind.OneShot);
        Assert.Equal((132236L, 176, "clockHandler", tr1.SourceId), (oneShot.Due.Minutes, oneShot.InsertionId, oneShot.Handler.Method, oneShot.Handler.TargetId));
        Assert.Equal(18, m.Clock.RepeatedTimers.Count);
        Assert.All(m.Clock.RepeatedTimers, t => Assert.True(t.Reviewed));
        var timers = m.Clock.RepeatedTimers.Select(t => t.SourceId).ToHashSet();
        Assert.All(m.Clock.Entries.Where(e => e.Kind == LegacyClockHandlerKind.Repeated), e => Assert.Contains(e.RepeatedTimerId!.Value, timers));
        foreach (var handle in m.Stations.SelectMany(s => new[] { s.HourJustHandle, s.DayJustHandle }).Concat(m.Platforms.Select(p => p.RepeatHandle))
                     .Append(m.StockMarket!.MajorHandle).Append(m.StockMarket.MinorHandle))
            Assert.Contains(handle!.RepeatedTimerId, timers);

        // Economy roots.
        Assert.Equal(14370240000L, m.Account.LiquidAssets);
        var history = Assert.Single(m.Histories);
        Assert.Equal((32, 13), (history.Sales.DayAgo.Count, history.Sales.MonthAgo.Count));
        Assert.Equal((71, 39, 56), (m.StockMarket.Companies.Count, m.StockMarket.BusinessTypes.Count, m.StockMarket.Random!.Seeds.Count));
        Assert.NotNull(m.Bank);
        Assert.NotNull(m.SpeedLimit);
        Assert.Equal((129, 129, 129 * 129), (m.LandValue.Width, m.LandValue.Height, m.LandValue.Q.Count));

        // Dropped state and port defaults.
        Assert.Null(m.Dropped.CurrentBgmContribution);
        Assert.Null(m.Dropped.CurrentBgmFile);
        Assert.Equal((0, 2), (m.Dropped.NightSpriteMode, m.Dropped.VoxelChangeListeners));
        Assert.Equal(new LegacyPortDefaults(GrowthEnabled: true, ColorTestOverride: false), m.Defaults);
        Assert.Equal(6, m.ContinuationLimits.Count);
    }

    [Fact]
    public void BuildingsSampleKeepsStructuresSitesAndListeners()
    {
        var m = LegacyWorldMapper.Map(Adapt(Buildings));
        var commercial = m.Structures.Where(s => s.Kind == LegacyStructureKind.Commercial).ToArray();
        Assert.Equal(5, commercial.Length);
        Assert.All(commercial, s =>
        {
            Assert.Equal(s.Contribution, s.StructureContribution);
            Assert.NotEmpty(s.VoxelIds);
            Assert.Contains(m.Subsidiaries, x => x.SourceId == s.SubsidiaryId && x.OwnerId == s.SourceId);
        });
        Assert.Equal(4, m.Listeners.Count);
        Assert.All(m.Listeners, l => Assert.Equal(LegacyListenerReach.AsWritten, l.Reach));
        Assert.All(m.Listeners, l => Assert.Contains(commercial, s => s.ListenerId == l.SourceId && l.HolderId == s.SourceId));
        Assert.Equal(2, m.ConstructionSites.Count);
        Assert.All(m.ConstructionSites, s =>
        {
            Assert.Equal("freetrain.framework.plugin.generic.MultiSelectorController+CompletionHandler", s.Completion!.TargetType);
            Assert.Equal("handle", s.Completion.Method);
            Assert.EndsWith("-0:0", s.Completion.Contribution);
            Assert.Equal(s.Size.X * s.Size.Y * s.Size.Z, s.VoxelIds.Count);
        });
        // The sites' voxels each have a queued one-shot.
        Assert.Equal(46, m.Clock.Entries.Count(e => e.Handler.DeclaringType == "freetrain.world.structs.ConstructionSite+VoxelImpl"));
        Assert.Equal(["SubsidiaryMarketsell"], m.SubsidiaryMarkets.Select(x => x.Key));
    }

    // ------------------------------------------------------------------ older profiles (untracked samples)

    [Fact]
    public void Exav04CityIsTypedInDetail()
    {
        if (OptionalAdapt(Exav04) is not { } world) return;
        var m = LegacyWorldMapper.Map(world);
        Assert.Equal(LegacyProfileId.Exav04, m.Profile.Id);
        // MODEL-F01: the 0.4 listeners' reach loads as 0; land takes (1, 1), structures their footprint.
        Assert.Equal(273, m.Listeners.Count);
        Assert.All(m.Listeners, l => Assert.Equal((0, 0), (l.XYSize, l.ZSize)));
        Assert.Equal(270, m.Listeners.Count(l => l.Reach == LegacyListenerReach.LandDefault));
        Assert.Equal(3, m.Listeners.Count(l => l.Reach == LegacyListenerReach.StructureFootprint));
        Assert.All(m.Listeners, l => Assert.NotNull(l.HolderId));
        // MODEL-F03: 0.4 stations have no handles; their 0.4 hour/day timers stay queued.
        Assert.All(m.Stations, s => Assert.True(s.HourHandle is null && s.HourJustHandle is null && s.DayJustHandle is null));
        Assert.Equal(25, m.Clock.RepeatedTimers.Count(t => t.Handler.Method == "clockHandlerHour" && t.IntervalMinutes == 60));
        Assert.All(m.Clock.RepeatedTimers, t => Assert.True(t.Reviewed));
        Assert.Equal(151, m.Clock.Entries.Count);
        // IMPORT-F10 repairs reach the typed history.
        var history = Assert.Single(m.Histories);
        Assert.Equal((32, 13), (history.Sales.DayAgo.Count, history.Expenditures.MonthAgo.Count));
        Assert.All(history.Sales.DayAgo, v => Assert.Equal(0, v));
        Assert.All(m.Trains, t => Assert.Null(t.BoughtAt));
        // TAT: six controllers with their junctions and station handlers.
        Assert.Equal(6, m.TrainControllers.Count(c => c.Kind == LegacyControllerKind.Tat));
        Assert.Equal((67, 94), (m.TrainControllers.Sum(c => c.Junctions.Count), m.TrainControllers.Sum(c => c.Stations.Count)));
        Assert.Contains(m.TrainControllers.SelectMany(c => c.Stations), h => h.Kind == LegacyTatHandlerKind.Advanced && h.Rules!.Count > 0);
        // MODEL-F08: removed objects kept reachable by queued timers and the subsidiary market.
        Assert.Equal(12, m.Platforms.Count(p => p.Detached));
        var timerTargets = m.Clock.RepeatedTimers.Select(t => t.Handler.TargetId).ToHashSet();
        Assert.All(m.Platforms.Where(p => p.Detached), p => Assert.Contains(p.SourceId, timerTargets));
        Assert.Equal(2, m.Stations.Count(s => s.Detached));
        var detached = m.Structures.Where(s => s.Detached).ToArray();
        Assert.Equal(10, detached.Length);
        var onSale = m.SubsidiaryMarkets.SelectMany(x => x.OnSaleIds).ToHashSet();
        Assert.All(detached, s => Assert.Contains(s.SubsidiaryId!.Value, onSale));
        // MODEL-F05: the one construction site is detached and has no completion handler.
        var site = Assert.Single(m.ConstructionSites);
        Assert.Null(site.Completion);
        Assert.True(site.Detached);
        // Slopes, tunnels and thin-platform outlooks.
        // The city's 52 slopes use both slope tables (28–43 and underground 44–59).
        var slopes = m.Traffic.Where(t => t.Rail?.Kind == LegacyRailKind.Slope).Select(t => t.Rail!.Pattern.Group).ToArray();
        Assert.Equal(52, slopes.Length);
        Assert.Equal([LegacyRailPatternGroup.Slope, LegacyRailPatternGroup.UndergroundSlope], slopes.Distinct().Order());
        Assert.Contains(m.Traffic, t => t.Rail?.Kind == LegacyRailKind.Tunnel && t.Rail.TunnelHeights!.SequenceEqual(new byte[] { 0, 2, 4, 0 }));
        Assert.Contains(m.Traffic, t => t.Rail?.Outlook == LegacyPlatformOutlook.Stair);
        Assert.Contains(m.Traffic, t => t.Rail?.Outlook == LegacyPlatformOutlook.Passageway);
        Assert.Equal(52, m.DerivedVoxels.Count(d => d.Kind is LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport));
        Assert.Equal(1, m.Dropped.NightSpriteMode);
    }

    [Fact]
    public void Exav062TerrainMapsWithStableTreePrices()
    {
        if (OptionalAdapt(Exav062) is not { } world) return;
        var m = LegacyWorldMapper.Map(world);
        Assert.Equal((61501, 3, 15), (m.Mountains.Count, m.Trains.Count, m.Trains.Sum(t => t.Cars.Count)));
        Assert.Equal(400 * 600, m.GroundLevels.Count);
        Assert.All(m.Trains, t => Assert.Null(t.BoughtAt));
    }

    // ------------------------------------------------------------------ omissions and rejections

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

    [Fact]
    public void UnknownPlacedTypesAreOmittedNotFatal()
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepositoryRoot(), Stable));
        var voxels = LegacyWorldMapper.Map(LegacyImport.Read(Patch(bytes, "freetrain.world.terrain.MountainVoxel", "freetrain.world.terrain.MountainVoxeZ")));
        Assert.Empty(voxels.Mountains);
        Assert.Equal(88, voxels.Omissions.Count);
        Assert.All(voxels.Omissions, o => Assert.Equal((LegacyOmissionReason.UnknownPlacedType, "World.voxels"), (o.Reason, o.Where)));
        Assert.Equal(88, voxels.Voxels.Count(v => v.Kind == LegacyVoxelKind.Unknown));

        var rails = LegacyWorldMapper.Map(LegacyImport.Read(Patch(bytes, "freetrain.world.rail.SingleRailRoad", "freetrain.world.rail.SingleRailRoaX")));
        Assert.Equal(61, rails.Omissions.Count(o => o.Where == "TrafficVoxel._railRoad"));
        Assert.Equal(71, rails.Traffic.Count);
        Assert.Equal(61, rails.Traffic.Count(t => t.Rail is null));
    }

    /// <summary>The adapted world with one node replaced.</summary>
    private static LegacyWorld Replace(LegacyWorld world, int id, Func<LegacyNode, LegacyNode> replace)
    {
        var objects = world.World.Objects.ToDictionary();
        objects[id] = replace(objects[id]);
        var graph = new LegacyGraph(world.World.Offset, world.World.EndOffset, world.World.RootId, objects, world.World.Libraries.ToDictionary(),
            new Dictionary<int, LegacyClassLayout>(), world.World.ReferencedObjectIds);
        return new LegacyWorld(world.Profile, world.Source, world.FileExtension, world.Bgm, graph, world.Adaptations, world.Normalization);
    }

    private static LegacyClass With(LegacyNode node, string? type = null, Func<LegacyMember, LegacyMember>? member = null)
    {
        var c = (LegacyClass)node;
        return new LegacyClass(type ?? c.TypeName, c.LibraryId, c.Members.Select(member ?? (m => m)).ToArray(), c.Offset, c.Line, c.Column);
    }

    [Fact]
    public void ASourceDerivedTypeWithOtherMembersIsOmitted()
    {
        var world = Adapt(Stable);
        var mountain = LegacyWorldMapper.Map(world).Mountains[0].SourceId;
        // A forest voxel must hold "contrib"; a mountain voxel's members do not fit.
        var model = LegacyWorldMapper.Map(Replace(world, mountain, n => With(n, type: "freetrain.world.land.forest.ForestVoxel")));
        var omission = Assert.Single(model.Omissions);
        Assert.Equal((mountain, LegacyOmissionReason.UnexpectedLayout), (omission.SourceId, omission.Reason));
        Assert.Contains("contrib", omission.Where);
        Assert.Equal(87, model.Mountains.Count);
        Assert.Empty(model.Land);
    }

    [Fact]
    public void StructuralDefectsAreRejectedWithTheirOffset()
    {
        var world = Adapt(Stable);
        var graph = world.World;
        int Find(string type) => graph.Objects.First(p => p.Key > 0 && p.Value is LegacyClass c && c.TypeName == type).Key;

        // IMPORT-F08: an unknown rail pattern ID (ExAV would leave a null pattern).
        var pattern = Find("freetrain.world.rail.RailPattern+ReferenceImpl");
        var e = Assert.Throws<LegacySaveFormatException>(() => LegacyWorldMapper.Map(Replace(world, pattern,
            n => With(n, member: m => m.Name == "id" ? new(m.Name, LegacyValue.Primitive(LegacyPrimitiveType.Int32, 60)) : m))));
        Assert.Equal((LegacyWorldMapper.UnknownRailPattern, graph.Objects[pattern].Offset), (e.Code, e.Offset));
        Assert.Contains("rail pattern 60", e.Message);

        // A direction index outside 0–7.
        var direction = Find("freetrain.world.Direction+ReferenceImpl");
        e = Assert.Throws<LegacySaveFormatException>(() => LegacyWorldMapper.Map(Replace(world, direction,
            n => With(n, member: m => new(m.Name, LegacyValue.Primitive(LegacyPrimitiveType.Int32, 8))))));
        Assert.Equal(LegacyWorldMapper.InvalidDirection, e.Code);

        // A voxel stored at another index position than its own location.
        var voxel = LegacyWorldMapper.Map(world).Mountains[0];
        var loc = ((LegacyClass)graph.Objects[voxel.SourceId]).Values("AbstractVoxelImpl+loc").Single().ReferenceId;
        e = Assert.Throws<LegacySaveFormatException>(() => LegacyWorldMapper.Map(Replace(world, loc,
            n => With(n, member: m => m.Name == "x" ? new(m.Name, LegacyValue.Primitive(LegacyPrimitiveType.Int32, (ulong)(voxel.Location.X + 1))) : m))));
        Assert.Equal((LegacyWorldMapper.VoxelLocationMismatch, graph.Objects[voxel.SourceId].Offset), (e.Code, e.Offset));

        // A known (sample-measured) type with a member of the wrong kind is not omitted.
        var station = Find("freetrain.world.rail.Station");
        e = Assert.Throws<LegacySaveFormatException>(() => LegacyWorldMapper.Map(Replace(world, station,
            n => With(n, member: m => m.Name == "baseLocation" ? new(m.Name, LegacyValue.Null) : m))));
        Assert.Equal(LegacyWorldMapper.InvalidMember, e.Code);
    }

    [Fact]
    public void RailPatternTableFollowsThePinnedSource()
    {
        var patterns = LegacyWorldMapper.RailPatterns;
        Assert.Equal(Enumerable.Range(0, 60), patterns.Keys.Order());
        Assert.Equal([1, 4], patterns[0].Directions);
        Assert.Equal([0, 5], patterns[11].Directions);
        // createJunction(0, 1, 5, -1): a third rail at (5 - 1) = 4.
        Assert.Equal([1, 4, 5], patterns[12].Directions);
        // createJunction(15, 0, 4, +1): a third rail at (4 + 1) = 5.
        Assert.Equal([0, 4, 5], patterns[27].Directions);
        Assert.Equal((LegacyRailPatternGroup.Slope, 2, 1, 1), (patterns[33].Group, patterns[33].ClimbDirection!.Value, patterns[33].Level!.Value, patterns[33].ZDiff!.Value));
        Assert.Equal(LegacyRailPatternGroup.UndergroundSlope, patterns[59].Group);
    }
}
