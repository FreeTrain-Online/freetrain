using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-06: the omission cascade and world validation. See doc/parity/parity-legacy-import-cascade.md.
public sealed class LegacyImportCascadeTests(ITestOutputHelper output)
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
    private const string DefaultBell = LegacyContributionResolver.DefaultBellId;
    private const string BundledFence = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-0";
    private const string BundledFarmland = "{168C94A9-1D5B-4160-BBD8-21C830DCB752}-2,0";

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static JsonElement Record() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepositoryRoot(), "doc/parity/legacy-import-cascade.json"))).RootElement;

    private static IEnumerable<LegacyCatalogEntry> BundledEntries()
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()).ToArray();
    }

    private static readonly Lazy<LegacyContributionCatalog> baseOnly = new(() => LegacyContributionCatalog.Create(BundledEntries()));
    private static readonly Lazy<LegacyPortDefinitions> bundled = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));

    private static LegacyWorldModel Model(string path) =>
        LegacyWorldMapper.Map(LegacyImport.Read(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path)), Path.GetFileName(path)));

    private static LegacyImportPlan Plan(LegacyWorldModel model, LegacyContributionCatalog? catalog = null) =>
        LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog ?? baseOnly.Value), bundled.Value);

    private IEnumerable<(string Path, LegacyWorldModel Model)> Samples()
    {
        foreach (var path in new[] { Stable, Buildings, Stadium, Exav04, Exav062 })
        {
            var full = Path.Combine(RepositoryRoot(), path);
            if (File.Exists(full)) yield return (path, Model(path));
            else output.WriteLine($"skipped: sample absent: {full}");
        }
    }

    /// <summary>A copy of the model with some properties replaced (crafted cases on a real sample).</summary>
    private static LegacyWorldModel With(LegacyWorldModel model, params (string Name, object? Value)[] changes)
    {
        var copy = (LegacyWorldModel)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(model, null)!;
        foreach (var (name, value) in changes) typeof(LegacyWorldModel).GetProperty(name)!.SetValue(copy, value);
        return copy;
    }

    private static IReadOnlyList<LegacyContributionReference> Rewrite(LegacyWorldModel m, int holder, string slot, string id) =>
        m.Contributions.Select(r => r.HolderId == holder && r.Slot == slot ? r with { Id = id } : r).ToArray();

    /// <summary>The per-sample measurement the record holds.</summary>
    private static JsonObject Summary(string path, LegacyImportPlan plan)
    {
        var w = plan.World;
        static JsonObject Counts(IEnumerable<string> keys) => new(keys.GroupBy(k => k).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => KeyValuePair.Create(g.Key, (JsonNode?)JsonValue.Create(g.Count()))));
        return new JsonObject
        {
            ["sample"] = path,
            ["sampleSha256"] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path)))),
            ["valid"] = plan.Valid,
            ["removed"] = Counts(plan.Removals.Select(r => $"{r.Kind}/{r.Reason}/{r.Rule}")),
            ["adjusted"] = Counts(plan.Adjustments.Select(a => a.Kind.ToString())),
            ["substituted"] = plan.Substitutions.Count,
            ["incompatible"] = plan.Incompatible.Count,
            ["unreviewed"] = plan.Unreviewed.Count,
            ["kept"] = new JsonObject
            {
                ["voxels"] = w.Voxels.Count,
                ["traffic"] = w.Traffic.Count,
                ["signals"] = w.Traffic.Count(t => t.Rail?.Kind == LegacyRailKind.Signal),
                ["roads"] = w.Traffic.Count(t => t.Road is not null),
                ["accessories"] = w.Traffic.Count(t => t.Accessory is not null),
                ["land"] = w.Land.Count,
                ["landProperty"] = w.LandProperty.Count,
                ["fenceHosts"] = w.FenceHosts.Count,
                ["stations"] = w.Stations.Count,
                ["platforms"] = w.Platforms.Count,
                ["listeners"] = w.Listeners.Count,
                ["structures"] = w.Structures.Count,
                ["sites"] = w.ConstructionSites.Count,
                ["subsidiaries"] = w.Subsidiaries.Count,
                ["trains"] = w.Trains.Count,
                ["cars"] = w.Trains.Sum(t => t.Cars.Count),
                ["clockEntries"] = w.Clock.Entries.Count,
                ["repeatedTimers"] = w.Clock.RepeatedTimers.Count,
                ["references"] = w.Contributions.Count,
            },
        };
    }

    // ------------------------------------------------------------------ record

    [Fact]
    public void RecordMatchesTheCascade()
    {
        var record = Record();
        Assert.Equal("P10-06", record.GetProperty("slice").GetString());
        // The rules beyond the contract, as the cascade names them.
        var rules = record.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString()!).ToHashSet();
        foreach (var rule in new[]
                 {
                     LegacyImportCascade.DetachedObjects, LegacyImportCascade.OwnerVoxels, LegacyImportCascade.ClockTargets,
                     LegacyImportCascade.StationDependants, LegacyImportCascade.Population, LegacyImportCascade.ControllerFallback,
                 })
            Assert.Contains(rule, rules);
        // Every reason and adjustment the code has is recorded.
        Assert.Equal(Enum.GetNames<LegacyRemovalReason>().Order(), record.GetProperty("reasons").EnumerateArray().Select(r => r.GetProperty("id").GetString()!).Order());
        Assert.Equal(Enum.GetNames<LegacyAdjustmentKind>().Order(), record.GetProperty("adjustments").EnumerateArray().Select(r => r.GetProperty("id").GetString()!).Order());
        // Every family the contract leaves to P10-06 has a revalidation row.
        var contract = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepositoryRoot(), "doc/parity/legacy-import-contract.json"))).RootElement;
        var omitted = contract.GetProperty("families").EnumerateArray()
            .Where(f => f.GetProperty("outcome").GetString() is "omit" or "substitute-default-bell").Select(f => f.GetProperty("id").GetString()!);
        var revalidated = record.GetProperty("revalidation").EnumerateArray().Select(r => r.GetProperty("family").GetString()!).ToHashSet();
        Assert.DoesNotContain(omitted, f => !revalidated.Contains(f));
    }

    [Fact]
    public void BaseOnlySamplesMatchTheRecord()
    {
        // Every sample is measured before any is compared, so a refresh can copy all rows from the output.
        var samples = Record().GetProperty("samples").EnumerateArray().ToArray();
        var mismatches = new List<string>();
        foreach (var (path, model) in Samples())
        {
            var actual = Summary(path, Plan(model));
            output.WriteLine(actual.ToJsonString());
            var expected = samples.SingleOrDefault(s => s.GetProperty("sampleSha256").GetString() == actual["sampleSha256"]!.GetValue<string>());
            if (expected.ValueKind != JsonValueKind.Object || !JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), actual))
                mismatches.Add(path);
        }
        Assert.Empty(mismatches);
    }

    // ------------------------------------------------------------------ samples in detail

    [Fact]
    public void StableAndTerrainSamplesImportWholly()
    {
        // The owner's basic world and the 0.6.2 terrain: no omission, no adjustment, a valid world.
        foreach (var (path, model) in Samples().Where(s => s.Path is Stable or Exav062))
        {
            var plan = Plan(model);
            Assert.True(plan.Valid, string.Join("\n", plan.Violations));
            Assert.Empty(plan.Removals);
            Assert.Empty(plan.Adjustments);
            Assert.Equal(model.Contributions, plan.World.Contributions);
            Assert.Equal(model.Voxels, plan.World.Voxels);
            Assert.Equal(model.Clock.Entries, plan.World.Clock.Entries);
            output.WriteLine($"{path}: {plan.World.Trains.Count} trains kept");
        }
    }

    [Fact]
    public void BuildingsSampleOmitsItsBuildingsAndSites()
    {
        var plan = Plan(Model(Buildings));
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));
        var w = plan.World;
        Assert.Empty(w.Structures);
        Assert.Empty(w.ConstructionSites);
        Assert.Empty(w.Subsidiaries);
        Assert.Empty(w.Listeners);
        Assert.All(w.SubsidiaryMarkets, m => Assert.Empty(m.OnSaleIds));
        var byKind = plan.Removals.GroupBy(r => (r.Kind, r.Reason)).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(5, byKind[(LegacyObjectKind.Structure, LegacyRemovalReason.Unresolved)]);
        Assert.Equal(2, byKind[(LegacyObjectKind.ConstructionSite, LegacyRemovalReason.Unresolved)]);
        // 40 structure voxels (1 + 1 + 1 + 25 + 12) and 146 site voxels (7×7×2 + 2×4×6).
        Assert.Equal(186, byKind[(LegacyObjectKind.Voxel, LegacyRemovalReason.Cascade)]);
        // 46 site voxel one-shots and 5 subsidiary one-shots; repeated timers all stay.
        Assert.Equal(51, byKind[(LegacyObjectKind.ClockEntry, LegacyRemovalReason.Cascade)]);
        Assert.Equal(5, byKind[(LegacyObjectKind.Subsidiary, LegacyRemovalReason.Cascade)]);
        Assert.Equal(4, byKind[(LegacyObjectKind.Listener, LegacyRemovalReason.Cascade)]);
        // The generated IDs are named on the primary removals for the report.
        Assert.Contains(plan.Removals, r => r.Kind == LegacyObjectKind.ConstructionSite && r.Contribution == "{hinisu-build-baseballstadium-1-126BC73B58B}-0:0");
        Assert.All(plan.Removals.Where(r => r.Reason != LegacyRemovalReason.Cascade), r => Assert.NotNull(r.Contribution));
        // The rest is the basic world: equal counts to test1.
        var basic = Plan(Model(Stable)).World;
        Assert.Equal((basic.Stations.Count, basic.Platforms.Count, basic.Trains.Count, basic.Traffic.Count),
            (w.Stations.Count, w.Platforms.Count, w.Trains.Count, w.Traffic.Count));
    }

    [Fact]
    public void Exav04CityFollowsTheOmissionTable()
    {
        var full = Path.Combine(RepositoryRoot(), Exav04);
        if (!File.Exists(full)) { output.WriteLine($"skipped: sample absent: {full}"); return; }
        var model = Model(Exav04);
        // Before the cascade the city holds detached objects (MODEL-F05, MODEL-F08) and 0.4 reaches.
        var before = LegacyWorldValidator.Validate(model).Select(v => v.Code).ToHashSet();
        Assert.Superset(new HashSet<string> { "detachedObject", "siteWithoutCompletion", "listenerReach", "clockTarget" }, before);

        var plan = Plan(model);
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));
        var w = plan.World;
        int Removed(LegacyObjectKind kind, LegacyRemovalReason? reason = null) => plan.Removals.Count(r => r.Kind == kind && (reason is null || r.Reason == reason));

        // P10-01 table: 3 stations kept (22 omitted: 20 unresolved, 2 detached).
        Assert.Equal(3, w.Stations.Count);
        Assert.Equal((20, 2), (Removed(LegacyObjectKind.Station, LegacyRemovalReason.Unresolved), Removed(LegacyObjectKind.Station, LegacyRemovalReason.Detached)));
        // Platforms always stay (12 detached go); 31 lose their host.
        Assert.Equal((37, 12), (w.Platforms.Count, Removed(LegacyObjectKind.Platform, LegacyRemovalReason.Detached)));
        Assert.Equal(31, plan.Adjustments.Count(a => a.Kind == LegacyAdjustmentKind.HostCleared));
        Assert.Empty(plan.Substitutions);
        // 8 signals become plain track, the 3 bundled ones stay; every rail stays.
        Assert.Equal(8, Removed(LegacyObjectKind.Signal));
        Assert.Equal(8, plan.Adjustments.Count(a => a.Kind == LegacyAdjustmentKind.PlainTrack));
        Assert.Equal(3, w.Traffic.Count(t => t.Rail?.Kind == LegacyRailKind.Signal));
        Assert.Equal(model.Traffic.Count(t => t.Rail is not null), w.Traffic.Count(t => t.Rail is not null));
        // 44 poles and 88 roads go; the 59 road-only voxels and the 340 omitted land voxels stay owned bare ground.
        Assert.Equal((44, 88), (Removed(LegacyObjectKind.Accessory), Removed(LegacyObjectKind.Road)));
        Assert.Equal(0, w.Traffic.Count(t => t.Road is not null || t.Accessory is not null));
        Assert.Equal(340, Removed(LegacyObjectKind.Land, LegacyRemovalReason.Unresolved));
        Assert.Equal(59 + 340, w.LandProperty.Count);
        Assert.Empty(w.FenceHosts);
        // 92 farmland and 36 creeks kept; their 92 land listeners take the (1, 1) reach (MODEL-F01).
        Assert.Equal((92, 36), (w.Land.Count(l => l.Kind == LegacyLandKind.Static), w.Land.Count(l => l.Kind == LegacyLandKind.Creek)));
        Assert.Equal(92, w.Listeners.Count);
        Assert.All(w.Listeners, l => Assert.Equal((LegacyListenerReach.LandDefault, 1, 1), (l.Reach, l.XYSize, l.ZSize)));
        // Rail-side structures: 4 kept (2 are aliased Ayase piers, RESOLVE-F05), 213 omitted; commercial: 13 unresolved, 10 detached, with 23 subsidiaries.
        Assert.Equal(4, w.Structures.Count(s => s.Kind == LegacyStructureKind.RailStationary));
        Assert.Equal(213 + 13, Removed(LegacyObjectKind.Structure, LegacyRemovalReason.Unresolved));
        Assert.Equal(10, Removed(LegacyObjectKind.Structure, LegacyRemovalReason.Detached));
        Assert.Equal(23, Removed(LegacyObjectKind.Subsidiary));
        Assert.Equal(2, w.Structures.Count(s => s.Contribution == "{556E9EC4-5751-43DA-8F08-A1484E233811}"));
        // Every train goes; groups keep no items; the detached site and its queued voxel one-shot go.
        Assert.Empty(w.Trains);
        Assert.All(w.TrainGroups, g => Assert.DoesNotContain(g.ItemIds, model.Trains.Select(t => t.SourceId).Contains));
        Assert.Equal(1, Removed(LegacyObjectKind.ConstructionSite, LegacyRemovalReason.Detached));
        Assert.Contains(plan.Removals, r => r is { Kind: LegacyObjectKind.ClockEntry, Reason: LegacyRemovalReason.Detached });
        // Only kept objects' timers remain: 3 stations × 2, 37 platforms, and the root economy timers.
        Assert.Equal(3 * 2 + 37, w.Clock.RepeatedTimers.Count(t => t.Handler.DeclaringType is "freetrain.world.rail.Station" or "freetrain.world.rail.Platform"));
        Assert.Empty(plan.Incompatible);
    }

    // ------------------------------------------------------------------ crafted cases (on the stable sample)

    [Fact]
    public void BellsAreSubstitutedOrCleared()
    {
        var m = Model(Stable);
        var p0 = m.Platforms[0];
        var p1 = m.Platforms[1];
        // An unknown bell resolves to the default bell (D1); an installed but unbound one takes it here.
        var crafted = With(m, ("Contributions", Rewrite(With(m, ("Contributions", Rewrite(m, p0.SourceId, "bellSound", "{BELL-UNKNOWN}"))),
            p1.SourceId, "bellSound", "{BELL-INSTALLED}")));
        var catalog = LegacyContributionCatalog.Create(BundledEntries().Append(new("{BELL-INSTALLED}", "trainDepartureBell", "pack")));
        var plan = Plan(crafted, catalog);
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));
        Assert.Equal([
            new LegacySubstitution(p0.SourceId, "departure-bells", "{BELL-UNKNOWN}", DefaultBell, LegacyRemovalReason.Unresolved),
            new LegacySubstitution(p1.SourceId, "departure-bells", "{BELL-INSTALLED}", DefaultBell, LegacyRemovalReason.Incompatible),
        ], plan.Substitutions);
        Assert.Equal(new LegacyIncompatibility(p1.SourceId, "departure-bells", "{BELL-INSTALLED}", "no port departure bell"), Assert.Single(plan.Incompatible));
        Assert.All(plan.World.Platforms, p => Assert.Equal(DefaultBell, p.BellContribution));
        Assert.All(plan.World.Contributions.Where(r => r.Slot == "bellSound"), r => Assert.Equal(DefaultBell, r.Id));
        Assert.Empty(plan.Removals);

        // Without a default bell in the catalog, a platform keeps no bell.
        var noDefault = LegacyContributionCatalog.Create(BundledEntries().Where(e => e.Id != DefaultBell));
        var bare = Plan(m, noDefault);
        Assert.True(bare.Valid, string.Join("\n", bare.Violations));
        Assert.All(bare.World.Platforms, p => Assert.Null(p.BellContribution));
        Assert.Equal(2, bare.Removals.Count(r => r is { Kind: LegacyObjectKind.Bell, Reason: LegacyRemovalReason.Unresolved }));
        Assert.DoesNotContain(bare.World.Contributions, r => r.Slot == "bellSound");
    }

    [Fact]
    public void StationWithAnotherFootprintIsIncompatible()
    {
        var m = Model(Stable);
        var station = m.Stations[0];
        // A second station voxel on the top layer: the 1×1×1 definition no longer fits.
        var top = new LegacyLocation(station.BaseLocation.X, station.BaseLocation.Y, m.Size.Z - 1);
        Assert.DoesNotContain(m.Voxels, v => v.Location == top);
        var extra = new LegacyVoxelEntry(900_001, top, LegacyVoxelKind.Structure, "freetrain.world.structs.PThreeDimStructure+VoxelImpl", station.SourceId);
        var plan = Plan(With(m, ("Voxels", m.Voxels.Append(extra).ToArray())));
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));
        var incompatible = Assert.Single(plan.Incompatible, i => i.Family == "stations");
        Assert.Equal(station.SourceId, incompatible.HolderId);
        Assert.Contains("differs from the definition's 1×1×1", incompatible.Detail);
        var removal = Assert.Single(plan.Removals, r => r.Kind == LegacyObjectKind.Station);
        Assert.Equal((LegacyRemovalReason.Incompatible, "stations", station.Contribution), (removal.Reason, removal.Rule, removal.Contribution));
        // The platform stays without its station; the station's voxels and timers go.
        Assert.Contains(plan.Adjustments, a => a.Kind == LegacyAdjustmentKind.HostCleared);
        Assert.DoesNotContain(plan.World.Voxels, v => v.OwnerId == station.SourceId);
        Assert.Equal(2, plan.Removals.Count(r => r is { Kind: LegacyObjectKind.RepeatedTimer, Rule: LegacyImportCascade.ClockTargets }));
        Assert.Single(plan.World.Stations);
        Assert.Equal(m.Platforms.Count, plan.World.Platforms.Count);
    }

    [Fact]
    public void TrainsGoWholeOrFallBackToDefaultControllers()
    {
        var m = Model(Stable);
        var unknownCar = m.Trains.First(t => t.Cars.Count > 1);
        var reordered = m.Trains.First(t => t.SourceId != unknownCar.SourceId && t.Cars.Count > 0);
        var other = m.Trains.First(t => t.SourceId != unknownCar.SourceId && t.SourceId != reordered.SourceId);
        // One car of an unknown type; one car of another (installed) train type; one train with an unknown controller.
        var refs = Rewrite(m, unknownCar.Cars[1].SourceId, "type", "{CAR-UNKNOWN}");
        refs = Rewrite(With(m, ("Contributions", refs)), reordered.Cars[0].SourceId, "type", "{F4D54B1E-534E-47b0-9EA7-76CE075423E4}-t");
        var trains = m.Trains.Select(t => t.SourceId == other.SourceId ? t with { Controller = new(LegacyControllerKind.Unknown, 999_999) } : t).ToArray();
        var plan = Plan(With(m, ("Contributions", refs), ("Trains", trains)));
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));

        var removed = plan.Removals.Where(r => r.Kind == LegacyObjectKind.Train).ToDictionary(r => r.SourceId);
        Assert.Equal((LegacyRemovalReason.Unresolved, "{CAR-UNKNOWN}"), (removed[unknownCar.SourceId].Reason, removed[unknownCar.SourceId].Contribution));
        Assert.Equal(LegacyRemovalReason.Incompatible, removed[reordered.SourceId].Reason);
        Assert.Contains("differ from the port's", removed[reordered.SourceId].Detail);
        // fleet-dependants: the whole train leaves its group, its cars' references and its clock entries.
        Assert.All(plan.World.TrainGroups, g => Assert.DoesNotContain(unknownCar.SourceId, g.ItemIds));
        Assert.DoesNotContain(plan.World.Contributions, r => unknownCar.Cars.Any(c => c.SourceId == r.HolderId) || r.HolderId == unknownCar.SourceId);
        Assert.DoesNotContain(plan.World.Clock.Entries, e => e.Handler.TargetId == unknownCar.SourceId || e.Handler.TargetId == reordered.SourceId);
        // CASCADE-F02: the unknown controller falls back to ExAV's Train default.
        Assert.Equal(new LegacyControllerRef(LegacyControllerKind.Simple, null), plan.World.Trains.Single(t => t.SourceId == other.SourceId).Controller);
        Assert.Contains(plan.Adjustments, a => a.SourceId == other.SourceId && a.Kind == LegacyAdjustmentKind.DefaultController);
    }

    [Fact]
    public void DeletedTatControllerNotInWorldFallsBackToDefaultController()
    {
        var m = Model(Stable);
        var train = m.Trains[0];
        var group = m.TrainGroups[0];
        // CASCADE-F02 (TrainControllerDialog.cs:256): deleting a TAT controller in FreeTrain/ExAV removes it
        // from World.trainControllers while leaving trains and groups pointing at the detached controller ID.
        var detached = new LegacyControllerRef(LegacyControllerKind.Tat, 888_888);
        var trains = m.Trains.Select(t => t.SourceId == train.SourceId ? t with { Controller = detached } : t).ToArray();
        var groups = m.TrainGroups.Select(g => g.SourceId == group.SourceId ? g with { Controller = detached } : g).ToArray();
        var plan = Plan(With(m, ("Trains", trains), ("TrainGroups", groups)));
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));

        Assert.Equal(new LegacyControllerRef(LegacyControllerKind.Simple, null), plan.World.Trains.Single(t => t.SourceId == train.SourceId).Controller);
        Assert.Equal(new LegacyControllerRef(LegacyControllerKind.Delegation, null), plan.World.TrainGroups.Single(g => g.SourceId == group.SourceId).Controller);
        Assert.Contains(plan.Adjustments, a => a.SourceId == train.SourceId && a.Kind == LegacyAdjustmentKind.DefaultController);
        Assert.Contains(plan.Adjustments, a => a.SourceId == group.SourceId && a.Kind == LegacyAdjustmentKind.DefaultController);
    }

    /// <summary>ExAV's Train.reverse swaps the car array and toggles isReversed together, so only a car list
    /// mirrored with its flag is the port's formation (CASCADE-F09).</summary>
    [Theory]
    [InlineData(false, false, false, true)]   // as bought
    [InlineData(true, true, false, true)]     // turned round
    [InlineData(true, false, false, false)]   // back to front, but not reversed
    [InlineData(false, true, false, false)]   // reversed, but still in the bought order
    [InlineData(true, true, true, false)]     // turned round, with a car of another type
    public void ReversedTrainsAreTheirFormationBackToFront(bool mirrored, bool reversed, bool otherCar, bool kept)
    {
        var m = Model(Stable);
        var train = m.Trains.Single(t => t.StateName == "Moving");
        var ids = train.Cars.Select(c => c.Contribution).ToArray();
        Assert.NotEqual(ids, ids.Reverse()); // the ends differ, so the order is visible
        var turned = train with { IsReversed = reversed, Cars = mirrored ? train.Cars.Reverse().ToArray() : train.Cars };
        // The middle car is its own mirror image: only its type is wrong.
        var refs = otherCar ? Rewrite(m, train.Cars[1].SourceId, "type", ids[0]!) : m.Contributions;
        var plan = Plan(With(m, ("Contributions", refs), ("Trains", m.Trains.Select(t => t.SourceId == train.SourceId ? turned : t).ToArray())));
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));

        if (kept)
        {
            Assert.DoesNotContain(plan.Removals, r => r.Kind == LegacyObjectKind.Train);
            var world = plan.World.Trains.Single(t => t.SourceId == train.SourceId);
            Assert.Equal(reversed, world.IsReversed);
            Assert.Equal(turned.Cars, world.Cars); // current head-to-tail order, positions and headings as written
            return;
        }
        var removal = Assert.Single(plan.Removals, r => r.Kind == LegacyObjectKind.Train);
        Assert.Equal((train.SourceId, LegacyRemovalReason.Incompatible), (removal.SourceId, removal.Reason));
        Assert.Contains(reversed ? "differ from the port's reversed 3-car formation" : "differ from the port's 3-car formation", removal.Detail);
        Assert.DoesNotContain(plan.World.Trains, t => t.SourceId == train.SourceId);
    }

    [Fact]
    public void SignalsRoadsLandAndFencesFollowTheirRules()
    {
        var m = Model(Stable);
        var lanes = m.Platforms.SelectMany(p => p.LaneRailIds).ToHashSet();
        var singles = m.Traffic.Where(t => t.Rail is { Kind: LegacyRailKind.Single } r && !lanes.Contains(r.SourceId)).Take(2).ToArray();
        var (signalVoxel, roadVoxel) = (singles[0], singles[1]);
        const string signalType = "freetrain.world.rail.signal.SignalRailRoad";
        const string roadType = "freetrain.contributions.road.AbstractRoadContributionImpl+RoadImpl";
        var signal = signalVoxel.Rail! with { Kind = LegacyRailKind.Signal, TypeName = signalType, SignalContribution = "{SIGNAL-UNKNOWN}", SignalDirection = new(0) };
        var road = new LegacyRoad(900_010, roadType, "{ROAD-UNKNOWN}", default, default, 5);
        var traffic = m.Traffic.Select(t => t.SourceId == signalVoxel.SourceId ? t with { Rail = signal }
            : t.SourceId == roadVoxel.SourceId ? t with { Rail = null, Road = road } : t).ToArray();

        // Three mountain voxels become land: owned and unknown (→ owned bare ground with its fence), unowned and
        // unknown (→ fence host), and bundled farmland with one unknown fence (→ the slot clears).
        var mountains = m.Mountains.Take(3).ToArray();
        var fence = new LegacyFences([BundledFence, null, null, null], true);
        LegacyLandVoxel Land(LegacyMountainVoxel v, string id, bool owned, LegacyFences f) =>
            new(v.SourceId, v.Location, LegacyLandKind.Static, "freetrain.world.land.StaticLandVoxel", id, owned, f, null);
        var land = new[]
        {
            Land(mountains[0], "{LAND-UNKNOWN}", true, fence),
            Land(mountains[1], "{LAND-UNKNOWN}", false, fence),
            Land(mountains[2], BundledFarmland, true, new([BundledFence, "{FENCE-UNKNOWN}", null, null], true)),
        };
        var landIds = land.Select(l => l.SourceId).ToHashSet();
        var voxels = m.Voxels.Select(v => landIds.Contains(v.SourceId) ? v with { Kind = LegacyVoxelKind.Land, TypeName = "freetrain.world.land.StaticLandVoxel" } : v).ToArray();
        var refs = m.Contributions.Concat([
            new(signal.SourceId, signalType, "type", "signals", "{SIGNAL-UNKNOWN}"),
            new(road.SourceId, roadType, "contribution", "roads", "{ROAD-UNKNOWN}"),
        ]).Concat(land.SelectMany(l => l.Fences.Slots.Select((s, i) => (s, i)).Where(p => p.s is not null)
            .Select(p => new LegacyContributionReference(l.SourceId, l.TypeName, $"fence[{p.i}]", "fences", p.s!))
            .Append(new(l.SourceId, l.TypeName, "contrib", "static-land", l.Contribution!)))).ToArray();
        var crafted = With(m, ("Traffic", traffic), ("Voxels", voxels), ("Land", land), ("Mountains", m.Mountains.Skip(3).ToArray()), ("Contributions", refs));

        var plan = Plan(crafted);
        Assert.True(plan.Valid, string.Join("\n", plan.Violations));
        var w = plan.World;
        // D1: plain track stays where the signal was.
        var plain = w.Traffic.Single(t => t.SourceId == signalVoxel.SourceId).Rail!;
        Assert.Equal((LegacyRailKind.Single, "freetrain.world.rail.SingleRailRoad", (string?)null), (plain.Kind, plain.TypeName, plain.SignalContribution));
        Assert.Contains(plan.Adjustments, a => a.SourceId == signalVoxel.SourceId && a.Kind == LegacyAdjustmentKind.PlainTrack);
        // A road-only voxel becomes owned bare ground (TrafficVoxel.isOwned, CASCADE-F01).
        Assert.DoesNotContain(w.Traffic, t => t.SourceId == roadVoxel.SourceId);
        Assert.Contains(w.LandProperty, p => p.SourceId == roadVoxel.SourceId);
        Assert.Equal(LegacyVoxelKind.LandProperty, w.Voxels.Single(v => v.SourceId == roadVoxel.SourceId).Kind);
        // land-ownership: owned → bare ground with its fence; unowned → only its fence on a fence host.
        Assert.Equal(fence, w.LandProperty.Single(p => p.SourceId == mountains[0].SourceId).Fences);
        Assert.Equal(new LegacyFenceHost(mountains[1].SourceId, mountains[1].Location, fence), Assert.Single(w.FenceHosts));
        Assert.DoesNotContain(w.Voxels, v => v.SourceId == mountains[1].SourceId);
        // fence-slots: the unknown fence clears its slot only.
        var farmland = w.Land.Single();
        Assert.Equal([BundledFence, null, null, null], farmland.Fences.Slots);
        Assert.Contains(plan.Removals, r => r is { Kind: LegacyObjectKind.Fence, Rule: "fences", Contribution: "{FENCE-UNKNOWN}" } && r.SourceId == farmland.SourceId);
        // The world's references: the kept fences (also on bare ground and the fence host), never the omitted ones.
        Assert.Equal(3, w.Contributions.Count(r => r.Id == BundledFence));
        Assert.DoesNotContain(w.Contributions, r => r.Id.Contains("UNKNOWN", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ validator, determinism

    [Fact]
    public void ValidatorRejectsWhatTheCascadeNeverLeaves()
    {
        var m = Model(Stable);
        Assert.Empty(LegacyWorldValidator.Validate(m));
        string[] Codes(LegacyWorldModel w) => LegacyWorldValidator.Validate(w).Select(v => v.Code).Distinct().Order().ToArray();
        Assert.Contains("worldTooLarge", Codes(With(m, ("Size", new LegacyLocation(2049, 127, 12)))));
        Assert.Contains("worldTooLarge", Codes(With(m, ("Size", new LegacyLocation(127, 127, 65)))));
        var station = m.Stations[0];
        Assert.Equal(["danglingReference"], Codes(With(m, ("Listeners", new[]
        {
            new LegacyStationListener(900_020, null, station.BaseLocation, [station.SourceId, 900_021], null, 1, 1, LegacyListenerReach.AsWritten),
        }))));
        Assert.Equal(new[] { "danglingOwner", "detachedObject" }, Codes(With(m, ("Stations", m.Stations.Select(s => s with { Detached = s == station }).ToArray()),
            ("Voxels", m.Voxels.Where(v => v.OwnerId != station.SourceId).Append(new LegacyVoxelEntry(900_022, new(0, 0, 11), LegacyVoxelKind.Structure, "x", 900_023)).ToArray()))));
        var first = m.Clock.Entries[0];
        Assert.Contains("clockOrder", Codes(With(m, ("Clock", m.Clock with { Entries = m.Clock.Entries.Skip(1).Append(first).ToArray() }))));
        Assert.Contains("clockTarget", Codes(With(m, ("Clock", m.Clock with { RepeatedTimers = [] }))));
        Assert.Contains("hostChain", Codes(With(m, ("Platforms", m.Platforms.Select((p, i) => p with { HostId = m.Platforms[1 - i].SourceId }).ToArray()))));
        // Every code the validator can return is recorded.
        var recorded = Record().GetProperty("invariants").EnumerateArray().Select(i => i.GetProperty("code").GetString()!).ToHashSet();
        foreach (var code in new[] { "worldTooLarge", "danglingReference", "detachedObject", "danglingOwner", "clockOrder", "clockTarget", "hostChain" })
            Assert.Contains(code, recorded);
    }

    [Fact]
    public void PlansAreDeterministicAndEqualAcrossEncodings()
    {
        foreach (var (binary, soap) in new[] { (Stable, StableSoap), (Buildings, BuildingsSoap), (Stadium, StadiumSoap) })
        {
            var a = Plan(Model(binary));
            Assert.Equal(a.CanonicalBytes(), Plan(Model(binary)).CanonicalBytes());
            Assert.Equal(64, a.Digest().Length);
            // The SOAP twin numbers its objects differently; the plan's shape is the same.
            var b = Plan(Model(soap));
            Assert.Equal(Summary(binary, a)["removed"]!.ToJsonString(), Summary(binary, b)["removed"]!.ToJsonString());
            Assert.Equal(Summary(binary, a)["kept"]!.ToJsonString(), Summary(binary, b)["kept"]!.ToJsonString());
            Assert.Equal(a.Adjustments.Count, b.Adjustments.Count);
        }
    }
}
