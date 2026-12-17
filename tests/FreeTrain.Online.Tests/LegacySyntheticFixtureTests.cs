using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
using Xunit;

namespace FreeTrain.Online.Tests;

// P10-07a: synthetic stable ExAV saves exported from a port world (OWNER-IMPORT-D7 tier 2). Each fixture
// is written by scripts/export-legacy-fixtures.py from its spec (tests/fixtures/legacy-synthetic/<id>.spec.json);
// this imports it through P10-03 to P10-07 and requires every spec object with its expected outcome, a
// valid plan and the golden EN/JA report. See doc/web-parity-legacy-import-fixtures.md.
// FREETRAIN_LEGACY_REPORT_OUTPUT=<dir> writes each fixture's EN/JA text there, to review and refresh the golden files.
public sealed class LegacySyntheticFixtureTests
{
    private const string Dir = "tests/fixtures/legacy-synthetic";
    private const string Port = "exav-2.1.1.12-synthetic-port";
    private const string Missing = "exav-2.1.1.12-synthetic-missing";
    private const string Base = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    public static readonly TheoryData<string> Fixtures = new() { Port, Missing };

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static byte[] Bytes(string path) => File.ReadAllBytes(Path.Combine(RepositoryRoot(), path));
    private static JsonElement Json(string path) => JsonDocument.Parse(Bytes(path)).RootElement;
    private static JsonElement Spec(string id) => Json($"{Dir}/{id}.spec.json");

    private static readonly Lazy<LegacyContributionCatalog> baseOnly = new(() =>
    {
        using var stream = typeof(PreparedContentCatalog).Assembly.GetManifestResourceStream("BundledCatalog")!;
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId,
            JsonDocument.Parse(stream).RootElement.Clone()));
    });
    private static readonly Lazy<LegacyPortDefinitions> bundled = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));
    private static readonly Dictionary<string, LegacyImportAnalysis> analyses = new();

    private static LegacyImportAnalysis Analyse(string path)
    {
        lock (analyses)
        {
            if (!analyses.TryGetValue(path, out var a))
                analyses[path] = a = LegacyImportAnalysis.Run(Bytes(path), Path.GetFileName(path), baseOnly.Value, bundled.Value, null);
            return a;
        }
    }

    private static LegacyImportAnalysis Fixture(string id) => Analyse($"{Dir}/{id}.ftgd");

    private static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static LegacyLocation At(JsonElement o, string key = "at")
    {
        var a = o.GetProperty(key).EnumerateArray().Select(e => e.GetInt32()).ToArray();
        return new(a[0], a[1], a[2]);
    }

    private static string? Str(JsonElement o, string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string?[] Fences(JsonElement o) => o.TryGetProperty("fences", out var f)
        ? f.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? null : e.GetString()).ToArray() : [null, null, null, null];

    // ------------------------------------------------------------------ record

    [Fact]
    public void RecordPinsEveryFixtureAndSpec()
    {
        var record = Json("doc/parity/legacy-import-fixtures.json");
        Assert.Equal("P10-07a", record.GetProperty("slice").GetString());
        var fixtures = record.GetProperty("fixtures").EnumerateArray().ToArray();
        Assert.Equal([Port, Missing], fixtures.Select(f => f.GetProperty("id").GetString()));
        foreach (var f in fixtures)
        {
            Assert.Equal(f.GetProperty("sha256").GetString(), Sha(Bytes(f.GetProperty("fixture").GetString()!)));
            Assert.Equal(f.GetProperty("specSha256").GetString(), Sha(Bytes(f.GetProperty("spec").GetString()!)));
        }
        // The CLR-order re-serializer reproduced both committed stable samples byte for byte.
        var gate = record.GetProperty("reserializeGate").EnumerateArray().Select(g => g.GetProperty("label").GetString()).ToArray();
        Assert.Contains("exav-2.1.1.12", gate);
        Assert.Contains("exav-2.1.1.12-buildings", gate);
        Assert.Equal("controlled evidence; does not close STRETCH-STABLE-SAVES", record.GetProperty("status").GetString());
    }

    // ------------------------------------------------------------------ profile

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void FixtureIsReadAsAStableBinarySave(string id)
    {
        var world = LegacyImport.Read(Bytes($"{Dir}/{id}.ftgd"), id + ".ftgd");
        Assert.Equal(LegacyProfileId.Exav21112, world.Profile.Id);
        Assert.Equal("2.1.1.12", world.Profile.CoreVersion);
        Assert.Equal(LegacySaveEncoding.Binary, world.Profile.Encoding);
        Assert.Equal(Spec(id).GetProperty("worldName").GetString(), Fixture(id).Model.Name);
        // Only measured and reviewed layouts: 0.4-only and source-derived classes are reported as such,
        // and the one unknown type is the missing fixture's deliberate unported code type.
        // P10-03 keeps types its table does not hold as UnknownType: exactly the fixture's source-derived and
        // library-derived classes and the missing fixture's deliberate unported code type.
        var record = Json("doc/parity/legacy-import-fixtures.json").GetProperty("fixtures").EnumerateArray().Single(f => f.GetProperty("id").GetString() == id);
        var expected = record.GetProperty("classes").EnumerateObject()
            .Where(c => c.Value.GetString() is "source-derived" or "library-derived" or "synthetic-unknown-type").Select(c => c.Name).Order(StringComparer.Ordinal);
        var unknown = world.Adaptations.Where(a => a.Kind == LegacyAdaptationKind.UnknownType).Select(a => a.TypeName).Order(StringComparer.Ordinal);
        Assert.Equal(expected, unknown);
        // 0.4-only classes are accepted with the 0.4 layout and reported (UnmeasuredLayout, NoStableLayout); the SearchPlan
        // is matched to its source-derived stable variant (FIXTURE-F03).
        var zeroFour = record.GetProperty("classes").EnumerateObject().Where(c => c.Value.GetString() == "exav-0.4-sample").Select(c => c.Name).ToHashSet();
        Assert.All(world.Adaptations.Where(a => a.Kind == LegacyAdaptationKind.NoStableLayout), a => Assert.Contains(a.TypeName, zeroFour));
        Assert.DoesNotContain(world.Adaptations, a => a.Kind is LegacyAdaptationKind.MemberDefaulted or LegacyAdaptationKind.MemberDropped
            or LegacyAdaptationKind.MemberRepaired or LegacyAdaptationKind.MemberWidened);
    }

    // ------------------------------------------------------------------ the port world

    [Fact]
    public void PortWorldImportsWholeWithTheBaseWorld()
    {
        var a = Fixture(Port);
        Assert.True(a.Plan.Valid, string.Join("; ", a.Plan.Violations));
        Assert.Empty(a.Plan.Removals);
        Assert.Empty(a.Plan.Adjustments);
        Assert.Empty(a.Plan.Substitutions);
        Assert.Empty(a.Model.Omissions);
        Assert.False(a.Report.Partial);
        // Equal world (model level, until P10-08 converts plans): every object of the base save is still there,
        // and the spec's objects are the only additions.
        var baseModel = Analyse(Base).Plan.World;
        var w = a.Plan.World;
        var spec = Spec(Port).GetProperty("objects").EnumerateArray().ToArray();
        int Count(string kind) => spec.Count(o => o.GetProperty("kind").GetString() == kind);
        int Cells(string kind) => spec.Where(o => o.GetProperty("kind").GetString() == kind).Sum(o => o.GetProperty("cells").GetArrayLength());
        Assert.Equal(baseModel.Traffic.Count + Cells("road"), w.Traffic.Count);
        Assert.Equal(baseModel.Land.Count + Count("static-land") + Count("creek") + Count("forest") + Count("rice-field") + Count("vinyl-house"), w.Land.Count);
        Assert.Equal(baseModel.LandProperty.Count + Count("land-property"), w.LandProperty.Count);
        Assert.Equal(baseModel.Structures.Count + Count("commercial") + Count("var-height-building") + Count("half-voxel-structure")
            + Count("rail-side-structure") + Count("stadium"), w.Structures.Count);
        Assert.Equal(baseModel.ConstructionSites.Count + Count("construction-site"), w.ConstructionSites.Count);
        Assert.Equal(baseModel.TrainControllers.Count + Count("tat-controller"), w.TrainControllers.Count);
        // Object IDs are reassigned when the graph is written again; objects are compared by their content.
        Assert.Equal(baseModel.Trains.Select(t => (t.Name, t.Contribution, t.Cars.Count)), w.Trains.Select(t => (t.Name, t.Contribution, t.Cars.Count)));
        Assert.Equal(baseModel.Stations.Select(s => (s.Name, s.Contribution, s.BaseLocation)), w.Stations.Select(s => (s.Name, s.Contribution, s.BaseLocation)));
        Assert.Equal(baseModel.Mountains.Select(m => (m.Location, m.HeightData)), w.Mountains.Select(m => (m.Location, m.HeightData)));
        Assert.Equal(baseModel.GroundLevels, w.GroundLevels);
        Assert.Equal(baseModel.StockMarket!.Companies.Count, w.StockMarket!.Companies.Count);
        foreach (var o in spec) Assert.Equal("kept", o.GetProperty("expect").GetString());
    }

    // ------------------------------------------------------------------ every spec object

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void EverySpecObjectHasItsExpectedOutcome(string id)
    {
        var a = Fixture(id);
        Assert.True(a.Plan.Valid, string.Join("; ", a.Plan.Violations));
        foreach (var o in Spec(id).GetProperty("objects").EnumerateArray())
            Check(a, o);
    }

    private static void Check(LegacyImportAnalysis a, JsonElement o)
    {
        var w = a.Plan.World;
        var kind = o.GetProperty("kind").GetString()!;
        var expect = o.GetProperty("expect").GetString()!;
        var c = Str(o, "contribution");
        LegacyTrafficVoxel Traffic(LegacyLocation l) => Assert.Single(w.Traffic, t => t.Location == l);
        bool Removed(LegacyObjectKind k, string? id, LegacyRemovalReason reason = LegacyRemovalReason.Unresolved) =>
            a.Plan.Removals.Any(r => r.Kind == k && r.Contribution == id && r.Reason == reason);
        string what = $"{kind} {expect} {c}";
        switch (kind, expect)
        {
            case ("signal", "kept"):
            {
                var rail = Traffic(At(o)).Rail!;
                Assert.Equal((LegacyRailKind.Signal, c, o.GetProperty("direction").GetInt32()), (rail.Kind, rail.SignalContribution, rail.SignalDirection!.Value.Index));
                break;
            }
            case ("signal", "plain-track"):
            {
                var rail = Traffic(At(o)).Rail!;
                Assert.Equal((LegacyRailKind.Single, (string?)null), (rail.Kind, rail.SignalContribution));
                Assert.True(Removed(LegacyObjectKind.Signal, c), what);
                Assert.Contains(a.Plan.Adjustments, j => j.Kind == LegacyAdjustmentKind.PlainTrack && j.Location == At(o));
                break;
            }
            case ("electric-pole", "kept"):
            {
                var pole = Traffic(At(o)).Accessory!;
                Assert.Equal((LegacyAccessoryKind.ElectricPole, c, o.GetProperty("index").GetInt32()), (pole.Kind, pole.Contribution, pole.Index!.Value));
                break;
            }
            case ("electric-pole", "omitted"):
                Assert.Null(Traffic(At(o)).Accessory);
                Assert.True(Removed(LegacyObjectKind.Accessory, c), what);
                break;
            case ("road", _):
                CheckRoad(a, o, expect);
                break;
            case ("static-land" or "creek" or "forest" or "rice-field" or "vinyl-house", "kept" or "fence-cleared"):
            {
                var land = Assert.Single(w.Land, l => l.Location == At(o));
                Assert.Equal(kind switch
                {
                    "creek" => LegacyLandKind.Creek, "forest" => LegacyLandKind.Forest, "rice-field" => LegacyLandKind.RiceField,
                    "vinyl-house" => LegacyLandKind.VinylHouse, _ => LegacyLandKind.Static,
                }, land.Kind);
                Assert.Equal((c, o.GetProperty("owned").GetBoolean()), (land.Contribution, land.Owned));
                var fences = Fences(o);
                if (expect == "fence-cleared")
                {
                    var slot = Array.FindIndex(fences, f => f is not null);
                    Assert.Null(land.Fences.Slots[slot]);
                    Assert.True(Removed(LegacyObjectKind.Fence, fences[slot]), what);
                }
                else Assert.Equal(fences, land.Fences.Slots);
                if (kind == "creek") Assert.Equal(o.GetProperty("dir").GetInt32(), land.CreekDirection);
                if (kind == "forest") Assert.Equal(o.GetProperty("patterns").EnumerateArray().Select(e => (byte)e.GetInt32()), land.ForestPatterns!);
                if (kind == "vinyl-house") Assert.Equal(o.GetProperty("index").GetInt32(), land.VinylHouseIndex);
                break;
            }
            case ("static-land", "owned-bare-ground"):
                Assert.DoesNotContain(w.Land, l => l.Location == At(o));
                Assert.Single(w.LandProperty, p => p.Location == At(o));
                Assert.True(Removed(LegacyObjectKind.Land, c), what);
                break;
            case ("static-land", "fence-host"):
            {
                Assert.DoesNotContain(w.Land, l => l.Location == At(o));
                var host = Assert.Single(w.FenceHosts, h => h.Location == At(o));
                Assert.Equal(Fences(o), host.Fences.Slots);
                Assert.True(Removed(LegacyObjectKind.Land, c), what);
                break;
            }
            case ("land-property", "kept"):
                Assert.Equal(Fences(o), Assert.Single(w.LandProperty, p => p.Location == At(o)).Fences.Slots);
                break;
            case ("commercial" or "var-height-building" or "half-voxel-structure" or "rail-side-structure" or "stadium", "kept"):
                CheckStructure(a, o, kind);
                break;
            case ("commercial", "omitted"):
                Assert.DoesNotContain(w.Structures, s => s.BaseLocation == At(o));
                Assert.True(Removed(LegacyObjectKind.Structure, c), what);
                Assert.Contains(a.Plan.Removals, r => r.Kind == LegacyObjectKind.Subsidiary && r.Reason == LegacyRemovalReason.Cascade);
                break;
            case ("construction-site", "kept"):
            {
                var site = Assert.Single(w.ConstructionSites, s => s.BaseLocation == At(o));
                var size = o.GetProperty("size").EnumerateArray().Select(e => e.GetInt32()).ToArray();
                Assert.Equal((c, new LegacyLocation(size[0], size[1], size[2])), (site.Completion!.Contribution, site.Size));
                Assert.Equal("freetrain.contributions.common.FixedSizeStructurePlacementController+CompletionHandler", site.Completion.TargetType);
                Assert.Equal(site.VoxelIds.Count, site.UncompletedVoxels);
                // Each voxel registered its clock handler (a reviewed one-shot).
                Assert.Equal(site.VoxelIds.Order(), w.Clock.Entries.Where(e => e.Handler.DeclaringType == "freetrain.world.structs.ConstructionSite+VoxelImpl"
                    && site.VoxelIds.Contains(e.Handler.TargetId ?? -1)).Select(e => e.Handler.TargetId!.Value).Order());
                break;
            }
            case ("construction-site", "omitted"):
                Assert.DoesNotContain(w.ConstructionSites, s => s.BaseLocation == At(o));
                Assert.True(Removed(LegacyObjectKind.ConstructionSite, c), what);
                break;
            case ("land-plan", _):
            {
                var station = Assert.Single(w.Stations, s => s.Name == o.GetProperty("station").GetString());
                var plan = Assert.Single(w.Development.StationPlans, p => p.StationId == station.SourceId);
                Assert.Equal((o.GetProperty("vie").GetInt32(), o.GetProperty("finalPrice").GetInt32()), (plan.Vie, plan.FinalPrice));
                if (expect == "kept")
                    Assert.Equal(("freetrain.world.development.LandPlan", c, (LegacyLocation?)At(o)), (plan.Plan!.TypeName, plan.Plan.Contribution, plan.Plan.Location));
                else
                {
                    Assert.Null(plan.Plan);
                    Assert.Contains(a.Plan.Adjustments, j => j.Kind == LegacyAdjustmentKind.PlanCleared);
                }
                break;
            }
            case ("debt", _):
            {
                var amount = o.GetProperty("amount").GetInt64();
                var debt = w.Account.Debts.SingleOrDefault(d => d.Amount == amount);
                if (expect == "kept")
                {
                    Assert.Equal(o.GetProperty("genre").GetString(), debt!.Genre);
                    Assert.Equal(a.Model.Clock.Current.Minutes + o.GetProperty("dueIn").GetInt64(), debt.Due!.Value.Minutes);
                }
                else
                {
                    Assert.Null(debt);
                    Assert.True(Removed(LegacyObjectKind.Debt, o.GetProperty("genre").GetString()), what);
                }
                break;
            }
            case ("tat-controller", "kept"):
            {
                var tat = Assert.Single(w.TrainControllers, t => t.Kind == LegacyControllerKind.Tat && t.Name == o.GetProperty("name").GetString());
                var stations = o.GetProperty("stations").EnumerateArray().ToArray();
                Assert.Equal(stations.Length, tat.Stations.Count);
                foreach (var h in stations)
                {
                    var handler = Assert.Single(tat.Stations, s => s.Location == At(h));
                    switch (h.GetProperty("handler").GetString())
                    {
                        case "pass": Assert.Equal(LegacyTatHandlerKind.Pass, handler.Kind); break;
                        case "fixed-duration":
                            Assert.Equal((LegacyTatHandlerKind.FixedDuration, (long?)h.GetProperty("minutes").GetInt64(), (bool?)h.GetProperty("turnAround").GetBoolean()),
                                (handler.Kind, handler.DurationMinutes, handler.TurnAround));
                            break;
                        default:
                            Assert.Equal((LegacyTatHandlerKind.Advanced, (long?)h.GetProperty("minimumStop").GetInt64()), (handler.Kind, handler.MinimumStopMinutes));
                            Assert.Equal(h.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("value").GetInt32()), handler.Rules!.Select(r => r.Value));
                            break;
                    }
                }
                foreach (var name in o.GetProperty("trains").EnumerateArray())
                    Assert.Equal(new LegacyControllerRef(LegacyControllerKind.Tat, tat.SourceId), Assert.Single(w.Trains, t => t.Name == name.GetString()).Controller);
                break;
            }
            case ("manual-controller", "incompatible"):
                Assert.DoesNotContain(w.TrainControllers, t => t.Kind == LegacyControllerKind.Manual);
                Assert.True(Removed(LegacyObjectKind.TrainController, c, LegacyRemovalReason.Incompatible), what);
                foreach (var name in o.GetProperty("trains").EnumerateArray())
                    Assert.Equal(LegacyControllerKind.Simple, Assert.Single(w.Trains, t => t.Name == name.GetString()).Controller!.Kind);
                Assert.Contains(a.Plan.Adjustments, j => j.Kind == LegacyAdjustmentKind.DefaultController);
                break;
            case ("train", "omitted"):
                Assert.DoesNotContain(w.Trains, t => t.Name == o.GetProperty("name").GetString());
                Assert.True(Removed(LegacyObjectKind.Train, c), what);
                Assert.Single(a.Model.Trains, t => t.Name == o.GetProperty("name").GetString() && t.Cars.Count == o.GetProperty("cars").GetArrayLength());
                break;
            case ("bell", "substituted"):
            {
                var platform = Assert.Single(w.Platforms, p => p.Location == At(o));
                Assert.Equal(LegacyContributionResolver.DefaultBellId, platform.BellContribution);
                Assert.Contains(a.Plan.Substitutions, s => s.HolderId == platform.SourceId && s.Id == c);
                break;
            }
            case ("unknown-voxel", "omitted"):
                Assert.Contains(a.Model.Omissions, m => m.Reason == LegacyOmissionReason.UnknownPlacedType && m.Location == At(o)
                    && m.TypeName == o.GetProperty("type").GetString());
                Assert.DoesNotContain(w.Voxels, v => v.Location == At(o));
                break;
            default:
                Assert.Fail($"unchecked spec object {what}");
                break;
        }
    }

    private static void CheckRoad(LegacyImportAnalysis a, JsonElement o, string expect)
    {
        var w = a.Plan.World;
        var cells = o.GetProperty("cells").EnumerateArray().Select(c => At(JsonDocument.Parse($"{{\"at\":{c.GetRawText()}}}").RootElement)).ToArray();
        var style = o.GetProperty("style").EnumerateArray().Select(e => (byte)e.GetInt32()).ToArray();
        var contribution = Str(o, "contribution");
        for (var i = 0; i < cells.Length; i++)
        {
            if (expect == "omitted")
            {
                Assert.DoesNotContain(w.Traffic, t => t.Location == cells[i]);
                Assert.Single(w.LandProperty, p => p.Location == cells[i]);
                continue;
            }
            var t = Assert.Single(w.Traffic, t => t.Location == cells[i]);
            Assert.Equal((contribution, new LegacyRoadStyle(style[0], style[1], style[2], style[3])), (t.Road!.Contribution, t.Road.Style));
            // RoadPattern.hasRoad: bit index/2 towards each neighbour of the run (N, E, S, W offsets).
            byte dirs = 0;
            foreach (var j in new[] { i - 1, i + 1 }.Where(j => j >= 0 && j < cells.Length))
                dirs |= (byte)((cells[j].X - cells[i].X, cells[j].Y - cells[i].Y) switch { (0, -1) => 1, (1, 0) => 2, (0, 1) => 4, _ => 8 });
            Assert.Equal(dirs, t.Road.Directions);
        }
        if (expect == "omitted") Assert.Contains(a.Plan.Removals, r => r.Kind == LegacyObjectKind.Road && r.Contribution == contribution);
        if (o.TryGetProperty("parkedCar", out var car))
        {
            var cell = cells[car.GetProperty("cell").GetInt32()];
            if (expect == "kept")
            {
                var p = Traffic(w, cell).Accessory!;
                Assert.Equal((LegacyAccessoryKind.ParkedCar, car.GetProperty("contribution").GetString(), car.GetProperty("index").GetInt32(), car.GetProperty("color").GetInt32()),
                    (p.Kind, p.Contribution, p.Index!.Value, p.Color!.Value));
            }
            else Assert.Contains(a.Plan.Removals, r => r.Kind == LegacyObjectKind.Accessory && r.Reason == LegacyRemovalReason.Cascade && r.Location == cell);
        }
        if (o.TryGetProperty("accessory", out var accessory))
        {
            var cell = cells[accessory.GetProperty("cell").GetInt32()];
            Assert.Null(Traffic(w, cell).Accessory);
            Assert.Contains(a.Plan.Removals, r => r.Kind == LegacyObjectKind.Accessory && r.Contribution == accessory.GetProperty("contribution").GetString()
                && r.Reason == LegacyRemovalReason.Unresolved);
        }

        static LegacyTrafficVoxel Traffic(LegacyWorldModel w, LegacyLocation l) => Assert.Single(w.Traffic, t => t.Location == l);
    }

    private static void CheckStructure(LegacyImportAnalysis a, JsonElement o, string kind)
    {
        var w = a.Plan.World;
        var s = Assert.Single(w.Structures, s => s.BaseLocation == At(o));
        Assert.Equal(kind switch
        {
            "commercial" => LegacyStructureKind.Commercial, "var-height-building" => LegacyStructureKind.VarHeightBuilding,
            "half-voxel-structure" => LegacyStructureKind.HalfVoxel, "rail-side-structure" => LegacyStructureKind.RailStationary,
            _ => LegacyStructureKind.Stadium,
        }, s.Kind);
        int volume = kind switch
        {
            "half-voxel-structure" => 1,
            "var-height-building" => o.GetProperty("size")[0].GetInt32() * o.GetProperty("size")[1].GetInt32() * o.GetProperty("height").GetInt32(),
            _ => o.GetProperty("size").EnumerateArray().Aggregate(1, (p, e) => p * e.GetInt32()),
        };
        Assert.Equal(volume, s.VoxelIds.Count);
        if (kind == "half-voxel-structure")
        {
            Assert.Equal((Str(o.GetProperty("fore"), "contribution"), o.GetProperty("fore").GetProperty("side").GetInt32(), o.GetProperty("fore").GetProperty("front").GetInt32()),
                (s.Fore!.Contribution, s.Fore.PlaceSide, s.Fore.FrontFace.Index));
            Assert.Equal(Str(o.GetProperty("back"), "contribution"), s.Back!.Contribution);
        }
        else Assert.Equal(Str(o, "contribution"), s.Contribution);
        if (kind is "commercial" or "var-height-building" or "half-voxel-structure")
        {
            var subsidiary = Assert.Single(w.Subsidiaries, x => x.SourceId == s.SubsidiaryId);
            Assert.Equal((true, o.GetProperty("price").GetInt64(), (int?)s.SourceId), (subsidiary.IsOwned, subsidiary.Price, subsidiary.OwnerId));
            var listener = Assert.Single(w.Listeners, l => l.SourceId == s.ListenerId);
            Assert.Equal((s.SourceId, (string?)(s.Fore?.Contribution ?? s.Contribution)), (listener.HolderId!.Value, listener.Population));
            Assert.Empty(listener.StationIds);
        }
        if (kind == "var-height-building") Assert.Equal(o.GetProperty("height").GetInt32(), s.Height);
        if (kind == "stadium")
        {
            var st = s.Stadium!;
            Assert.Equal((o.GetProperty("name").GetString(), o.GetProperty("team").GetString(), o.GetProperty("capacity").GetInt32()), (st.StadiumName, st.TeamName, st.Capacity));
            Assert.Equal((1, 2), (st.FutureGameIds.Count, st.PastGameIds.Count));
            Assert.Equal(3, st.Games.Count);
            Assert.Equal((3000, 2000), (st.Base, st.Entering));
            Assert.Contains(st.Games, g => g.Score == "2-1" && g.Audience == 9000 && g.ReturningAudience == 3000);
            Assert.Contains(st.Games, g => g.Score == "1-1" && g.Audience == 6000 && g.ReturningAudience == 10);
            Assert.Contains(st.Games, g => g.OpponentName == "小宮アルジャジーラ" && g.OpponentStrength == 30);
            Assert.Contains(st.Games, g => g.OpponentName == "ガンバレ太阪" && g.OpponentPopularity == 50);
            var timer = Assert.Single(w.Clock.RepeatedTimers, t => t.SourceId == st.RepeatHandle!.RepeatedTimerId);
            Assert.Equal((30L * 1440, "onClock"), (timer.IntervalMinutes, timer.Handler.Method));
            // FIXTURE-F05: the stadium's SpecialStationListenerImpl is a kept listener held by the stadium.
            var special = Assert.Single(w.Listeners, l => l.SourceId == st.SpecialListenerId);
            Assert.Equal((true, (int?)s.SourceId, At(o)), (special.Special, special.HolderId, special.Location));
            Assert.DoesNotContain(a.Plan.Unreviewed, e => e.Handler.Method is "onGameDate" or "onNewYear" or "onTimeout" or "onEndAudienceReturn");
        }
    }

    // ------------------------------------------------------------------ report

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void ReportMatchesItsGoldenText(string id)
    {
        var report = Fixture(id).Report;
        var en = report.ToText();
        var ja = report.ToText(japanese: true);
        if (Environment.GetEnvironmentVariable("FREETRAIN_LEGACY_REPORT_OUTPUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, id + ".en.txt"), en, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, id + ".ja.txt"), ja, new UTF8Encoding(false));
        }
        Assert.Equal(File.ReadAllText(Path.Combine(RepositoryRoot(), Dir, "reports", id + ".en.txt")), en);
        Assert.Equal(File.ReadAllText(Path.Combine(RepositoryRoot(), Dir, "reports", id + ".ja.txt")), ja);
        // The same analysis gives the same plan bytes (P10-06 determinism, on synthetic input).
        var again = LegacyImportAnalysis.Run(Bytes($"{Dir}/{id}.ftgd"), id + ".ftgd", baseOnly.Value, bundled.Value, null);
        Assert.Equal(Fixture(id).Plan.Digest(), again.Plan.Digest());
        Assert.Equal(report.Digest(), again.Report.Digest());
    }
}
