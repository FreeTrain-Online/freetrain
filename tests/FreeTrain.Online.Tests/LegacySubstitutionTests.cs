using System.Reflection;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// Opt-in substitution of missing objects and trains. See doc/developer/save-content-compatibility.md (Substitutes).
public sealed class LegacySubstitutionTests
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string Buildings = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd";
    private const string Ex = "tests/fixtures/legacy-samples/freetrainex-20050903.ftgt";
    private const string Missing = "tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-missing.ftgd";
    private const string Unknown = "{NOT-IN-ANY-KNOWN-SET}";
    private static readonly LegacySubstitutionOptions Both = new(Trains: true, Objects: true);

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static readonly Lazy<LegacyContributionCatalog> catalog = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(PreparedContentCatalog.BundledPack.CatalogPath));
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, document.RootElement).ToArray());
    });
    private static readonly Lazy<LegacyPortDefinitions> definitions = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));

    private static LegacySubstitutes Substitutes(LegacySubstitutionOptions? options = null) => new(options ?? Both, catalog.Value, RailwayProfiles.Bundled);
    private static LegacyImportAnalysis Analyse(string path, LegacySubstitutionOptions? options) =>
        LegacyImportAnalysis.Run(File.ReadAllBytes(Path.Combine(Root(), path)), Path.GetFileName(path), catalog.Value, definitions.Value,
            substitutes: options is null ? null : Substitutes(options));
    private static LegacyWorldModel Model(string path) =>
        LegacyWorldMapper.Map(LegacyImport.Read(File.ReadAllBytes(Path.Combine(Root(), path)), Path.GetFileName(path)));
    private static LegacyImportPlan Plan(LegacyWorldModel model, LegacySubstitutes? substitutes) =>
        LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog.Value), definitions.Value, substitutes);
    /// <summary>Builds the world and loads it as the server does.</summary>
    private static MixedSessionState Admit(LegacyImportPlan plan)
    {
        Assert.True(plan.Valid, string.Join("; ", plan.Violations));
        return LegacyPortWorldBuilder.Admit(LegacyPortWorldBuilder.Build(plan, catalog.Value, RailwayProfiles.Bundled, new string('0', 64)).Save, RailwayProfiles.Bundled);
    }

    private static void Set(LegacyWorldModel model, string name, object? value) => typeof(LegacyWorldModel).GetProperty(name)!.SetValue(model, value);
    /// <summary>The model as a plugin with another ID would have saved it.</summary>
    private static void Rename(LegacyWorldModel model, string id, params (int Holder, string Slot)[] slots) =>
        Set(model, "Contributions", model.Contributions.Select(r => slots.Contains((r.HolderId, r.Slot)) ? r with { Id = id } : r).ToArray());

    // The IDs of known plugins, by the name the hints give them.
    private static string Id(string group, string name)
    {
        using var stream = typeof(LegacySubstitutionHints).Assembly.GetManifestResourceStream(LegacySubstitutionHints.ResourceName)!;
        using var document = JsonDocument.Parse(stream);
        var at = group == "trains" ? 3 : 7;
        return document.RootElement.GetProperty(group).EnumerateObject().First(p => p.Value[at].GetString() == name).Name;
    }
    private static LegacyObjectHint Hint(string id) => LegacySubstitutionHints.Shipped.Object(id)!;

    // ------------------------------------------------------------------ options

    [Theory]
    [InlineData(Buildings)]
    [InlineData(Ex)]
    [InlineData(Missing)]
    public void NothingIsSubstitutedUnlessAsked(string path)
    {
        var plain = Analyse(path, null);
        var none = Analyse(path, LegacySubstitutionOptions.None);
        Assert.Equal(plain.Plan.CanonicalBytes(), none.Plan.CanonicalBytes());
        Assert.Equal(plain.Report.CanonicalBytes(), none.Report.CanonicalBytes());
        Assert.Null(plain.Report.Substituted);
        Assert.DoesNotContain("Substituted objects and trains", plain.Report.ToText());
    }

    [Fact]
    public void EachOptionCoversItsOwnKind()
    {
        LegacyObjectKind[] Kinds(LegacySubstitutionOptions options) =>
            Analyse(Missing, options).Plan.Substitutions.Select(s => s.Kind).OfType<LegacyObjectKind>().Distinct().Order().ToArray();
        Assert.Equal([LegacyObjectKind.Train], Kinds(new(Trains: true)));
        Assert.Equal([LegacyObjectKind.Signal, LegacyObjectKind.Road, LegacyObjectKind.Fence], Kinds(new(Objects: true)));
        Assert.Equal([LegacyObjectKind.Signal, LegacyObjectKind.Road, LegacyObjectKind.Fence, LegacyObjectKind.Train], Kinds(Both));
    }

    [Theory]
    [InlineData(Buildings)]
    [InlineData(Ex)]
    [InlineData(Missing)]
    public void SubstitutedWorldLoadsAndIsDeterministic(string path)
    {
        var first = Analyse(path, Both);
        Assert.Equal(first.Plan.CanonicalBytes(), Analyse(path, Both).Plan.CanonicalBytes());
        Admit(first.Plan);
        // Whatever is left names installed content.
        Assert.All(first.Plan.World.Contributions, r => Assert.True(LegacyContributionResolver.Resolve(r.Id, bell: true, catalog.Value).Kept, r.Id));
    }

    // ------------------------------------------------------------------ trains

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TrainOfAnUnknownPluginIsKnownByItsHolderAndBecomesAnOrdinaryOne(bool reversed)
    {
        var model = Model(Stable);
        var train = model.Trains.Single(t => t.StateName == "Moving");
        if (reversed) Set(model, "Trains", model.Trains.Select(t => t == train ? t with { IsReversed = true } : t).ToArray());
        Rename(model, Unknown, [(train.SourceId, "type"), .. train.Cars.Select(c => (c.SourceId, "type"))]);
        // The save's holder is a Train, so no plugin set needs to know the ID.
        Assert.Null(LegacySubstitutionHints.Shipped.Name(Unknown));
        Assert.Equal("trains", model.Contributions.Single(r => r.HolderId == train.SourceId).Family);

        Assert.DoesNotContain(Plan(model, null).World.Trains, t => t.SourceId == train.SourceId);
        Assert.DoesNotContain(Plan(model, Substitutes(new(Objects: true))).World.Trains, t => t.SourceId == train.SourceId);
        var plan = Plan(model, Substitutes(new(Trains: true)));
        var kept = plan.World.Trains.Single(t => t.SourceId == train.SourceId);
        var type = RailwayProfiles.Bundled.FleetProfile!.Trains.Single(t => t.Binding.ContributionId == kept.Contribution);
        Assert.Equal(3, type.MinutesPerVoxel);
        var cars = type.Create(train.Cars.Count).Cars.Select(c => c.Reference.ContributionId);
        Assert.Equal(reversed ? cars.Reverse() : cars, kept.Cars.Select(c => c.Contribution));
        // Its place, name and passengers stay.
        Assert.Equal((train.Name, train.StateName, train.Passenger), (kept.Name, kept.StateName, kept.Passenger));
        Assert.Equal(train.Cars.Select(c => c.State), kept.Cars.Select(c => c.State));
        var session = Admit(plan);
        for (var minute = 0; minute < 30; minute++) session.AdvanceOneMinute();
    }

    [Fact]
    public void TrainKeepsItsSpeedClass()
    {
        var substitutes = Substitutes();
        Assert.Equal(2, substitutes.Train(Id("trains", "JR西日本 681系 サンダーバード、はくたか"), 6)!.MinutesPerVoxel);
        Assert.Equal(4, substitutes.Train(Id("trains", "岡山電気軌道 9200形 MOMO"), 2)!.MinutesPerVoxel);
        Assert.Null(substitutes.Train(Unknown, StockAdmission.MaximumFormationCars + 1));
        // The colour test train is no train to run.
        foreach (var length in Enumerable.Range(1, 16))
            Assert.DoesNotContain(substitutes.Train(Unknown, length)?.Create(length).Cars ?? [], c => c.Handler == StockCarHandler.ColorTest);
    }

    [Fact]
    public void SubstitutedTrainsStayWithinTheFleetLimit()
    {
        var model = Model(Stable);
        var known = model.Trains[0];
        var clones = Enumerable.Range(1, StockAdmission.MaximumFleetTrains + 5).Select(i => known with
        {
            SourceId = 1_000_000 + 100 * i, Contribution = Unknown, StateName = "Unplaced",
            Cars = known.Cars.Take(1).Select(c => c with { SourceId = 1_000_001 + 100 * i, Contribution = Unknown }).ToArray(),
        }).ToArray();
        Set(model, "Contributions", clones.SelectMany(t => new[]
            {
                new LegacyContributionReference(t.SourceId, "freetrain.world.rail.Train", "type", "trains", Unknown),
                new LegacyContributionReference(t.Cars[0].SourceId, "freetrain.world.rail.TrainCar", "type", "trains", Unknown),
            }).Concat(model.Contributions).ToArray());
        Set(model, "Trains", clones.Concat(model.Trains).ToArray());
        var plan = Plan(model, Substitutes());
        Assert.Equal(StockAdmission.MaximumFleetTrains, plan.World.Trains.Count);
        // The save's own trains come first, wherever they stand in the list.
        Assert.All(Model(Stable).Trains, t => Assert.Contains(plan.World.Trains, k => k.SourceId == t.SourceId));
        Assert.Equal(5 + Model(Stable).Trains.Count, plan.Removals.Count(r => r.Kind == LegacyObjectKind.Train));
    }

    // ------------------------------------------------------------------ objects

    [Theory]
    [InlineData("一戸建て住宅 タイプＡ", "01")]
    [InlineData("スーパーマーケット（中型店）", "10")]
    public void BuildingKeepsItsPurpose(string name, string category)
    {
        var id = Id("objects", name);
        var found = Substitutes().Building(id, 1, 1, 1, populated: true)!;
        Assert.Contains(Hint(found.Id).Categories, c => c.StartsWith(category, StringComparison.Ordinal));
        Assert.Equal((1, 1, 1), (found.SizeX, found.SizeY, found.Height));
        // The same answer from another matcher, so in another process too.
        Assert.Equal(found, Substitutes().Building(id, 1, 1, 1, populated: true));
    }

    [Fact]
    public void BuildingOfAnUnknownPluginNeedsPeopleAndFitsItsPlace()
    {
        var substitutes = Substitutes();
        Assert.Null(substitutes.Building(Unknown, 2, 2, 2, populated: false));
        foreach (var (x, y, z) in new[] { (1, 1, 1), (2, 2, 2), (3, 2, 4), (4, 4, 6) })
        {
            if (substitutes.Building(Unknown, x, y, z, populated: true) is not { } found) continue;
            Assert.True(found.SizeX <= x && found.SizeY <= y && found.Height <= z && found.HasPopulation);
            Assert.True(found.SizeX * found.SizeY >= LegacySubstitutes.MinimumCoverage * x * y);
        }
        Assert.NotNull(substitutes.Building(Unknown, 2, 2, 2, populated: true));
        Assert.True(substitutes.Building(Unknown, 2, 2, 2, populated: true, exact: true) is null or { SizeX: 2, SizeY: 2, Height: 2 });
    }

    [Fact]
    public void ThingsThatOnlyShareAClassAreNotAlike()
    {
        var substitutes = Substitutes();
        // Tunnel portals are of the pole class, and ballast is of the road class.
        Assert.NotNull(substitutes.Pole(Id("objects", "非電化電信柱")));
        Assert.Null(substitutes.Pole(Id("objects", "TN坑口(単線A)")));
        Assert.Null(substitutes.Road(Id("objects", "バラスト(茶)"), default));
        Assert.Null(substitutes.Road(Unknown, default));
        Assert.Null(substitutes.Ground(Id("objects", "水"), "land-0d"));
        Assert.Null(substitutes.Ground(Unknown, "land-0d"));
        Assert.Null(substitutes.RailSide(Id("objects", "詰所"), 1, 2, 1));
        CityRoadDefinition Road(string id, LegacyRoadStyle style) =>
            RailwayProfiles.Bundled.City!.Roads.Single(r => r.Reference.ContributionId == substitutes.Road(id, style)!.Id);
        Assert.Equal(2, Road(Id("objects", "２車線道路(一般)"), default).Lanes);
        // Its saved style says enough about a road of an unknown plugin.
        Assert.Equal(1, Road(Unknown, new(2, 1, 1, 0)).Lanes);
        Assert.Equal(2, Road(Unknown, new(2, 1, 2, 0)).Lanes);
    }

    [Fact]
    public void SmallerSubstituteLeavesTheRestOfTheGroundEmpty()
    {
        var model = Model(Buildings);
        var occupied = model.Voxels.ToDictionary(v => v.SourceId);
        // A populated building whose definition is gone, with every voxel it had.
        var building = model.Structures.First(s => s.Kind == LegacyStructureKind.Commercial && !s.Detached && s.ListenerId is not null && s.VoxelIds.Count > 1);
        Rename(model, Unknown, (building.SourceId, "type"), (building.SourceId, "Structure.type"));
        var plan = Plan(model, Substitutes());
        var kept = plan.World.Structures.Single(s => s.SourceId == building.SourceId);
        Assert.Subset(building.VoxelIds.ToHashSet(), kept.VoxelIds.ToHashSet());
        Assert.Equal(kept.VoxelIds.Order(), plan.World.Voxels.Where(v => v.OwnerId == building.SourceId).Select(v => v.SourceId).Order());
        Assert.Contains(kept.VoxelIds, id => occupied[id].Location == building.BaseLocation);
        Assert.Equal(kept.Contribution, plan.World.Listeners.Single(l => l.HolderId == building.SourceId).Population);
        Admit(plan);
    }

    [Fact]
    public void StationAndItsPlatformsStay()
    {
        var model = Model(Stable);
        var station = model.Stations[0];
        Rename(model, Unknown, (station.SourceId, "type"), (station.SourceId, "Structure.type"));
        Assert.Contains(Plan(model, null).Adjustments, a => a.Kind == LegacyAdjustmentKind.HostCleared);
        var plan = Plan(model, Substitutes());
        Assert.Equal(station.Name, plan.World.Stations.Single(s => s.SourceId == station.SourceId).Name);
        Assert.DoesNotContain(plan.Adjustments, a => a.Kind == LegacyAdjustmentKind.HostCleared);
        Admit(plan);
    }

    // ------------------------------------------------------------------ report

    [Fact]
    public void ReportNamesEverySubstitution()
    {
        var report = Analyse(Missing, Both).Report;
        Assert.Equal([new("Signal", 1), new("Road", 2), new("Fence", 1), new("Train", 1)], report.Substituted!);
        Assert.Equal(report.Substituted!.Sum(c => c.Count), report.Substitutions!.Sum(s => s.Instances));
        // Substituted IDs are not omitted ones too.
        var entries = report.Plugins.SelectMany(p => p.Entries).ToArray();
        var replaced = report.Substitutions!.Select(s => s.Id).ToHashSet();
        Assert.DoesNotContain(entries.Where(e => e.Outcome != LegacyReportOutcome.Substituted).SelectMany(e => e.Ids), i => replaced.Contains(i.Id));

        var en = report.ToText();
        Assert.Contains("Substituted (similar installed content): signals 1", en.Replace(": 1", " 1", StringComparison.Ordinal));
        var section = en[en.IndexOf("Substituted objects and trains", StringComparison.Ordinal)..];
        var train = report.Substitutions!.Single(s => s.Kind == LegacyObjectKind.Train);
        Assert.Contains($"  trains:\n    {train.Name!.English} → {train.TargetName.English}\n", section);
        Assert.Contains("Replaced by: " + train.TargetName.English, section);
        Assert.Contains($"  列車:\n    {train.Name!.Japanese} → {train.TargetName.Japanese}\n", report.ToText("ja"));
    }
}
