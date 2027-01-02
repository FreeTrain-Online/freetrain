using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public sealed class LegacyPortWorldTests
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string StableSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt";
    private const string Exav062 = "tmp/チョココロネB400x600x16.ftgd";
    internal const string Exav04 = "tmp/000-001-sample-save/データ０１.ftgd";

    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static LegacyContributionCatalog Catalog()
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(
            PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()));
    }

    [Theory]
    [InlineData(Stable)]
    [InlineData(StableSoap)]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd")]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt")]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd")]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt")]
    [InlineData("tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-port.ftgd")]
    [InlineData("tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-missing.ftgd")]
    public void ConvertedWorldPassesAdmissionAndIsDeterministic(string path)
    {
        var catalog = Catalog();
        var bytes = File.ReadAllBytes(Path.Combine(Root(), path));
        var analysis = LegacyImportAnalysis.Run(bytes, Path.GetFileName(path), catalog,
            LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));
        Assert.True(analysis.Plan.Valid);
        var first = LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256);
        var second = LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256);
        Assert.Equal(first.Save, second.Save);
        using var document = JsonDocument.Parse(first.Save);
        Assert.Equal(SaveCodec.Version, document.RootElement.GetProperty("saveVersion").GetInt32());
        var reopened = LegacyPortWorldBuilder.Admit(first.Save, RailwayProfiles.Bundled);
        Assert.Equal(first.Save, SaveCodec.Write(reopened));
    }

    [LegacySampleFact(Exav04)]
    public void Exav04PassesAdmissionAndIsDeterministic() => ConvertedWorldPassesAdmissionAndIsDeterministic(Exav04);

    [LegacySampleFact(Exav062)]
    public void Exav062ImportsEveryObjectAndMatchesEveryGroundLevel()
    {
        var (analysis, imported) = ImportSample(Exav062);
        AssertWhole(analysis);

        var source = LegacyImport.Read(File.ReadAllBytes(Path.Combine(Root(), Exav062)), Path.GetFileName(Exav062));
        var groundId = source.WorldRoot.Values("groundLevels").Single().ReferenceId;
        var ground = Assert.IsType<LegacyArray>(source.World.Objects[groundId]);
        Assert.Equal([400, 600], ground.Lengths);
        var terrain = imported.State!.World.Terrain;
        Assert.Equal((400, 600, 16), (terrain.Space.HorizontalSize, terrain.Space.VerticalSize, terrain.Space.Levels));
        var expected = ground.PrimitiveData!;
        for (var v = 0; v < 600; v++)
            for (var h = 0; h < 400; h++)
                Assert.Equal(expected[h * 600 + v], terrain.Cell(h, v).Ground);

        Assert.Equal(imported.Save, SaveCodec.Write(imported.State));
    }

    [Fact]
    public void StableBinaryAndSoapImportWholeAndContinueEquallyForThreeDays()
    {
        var (binaryAnalysis, binary) = ImportSample(Stable);
        var (soapAnalysis, soap) = ImportSample(StableSoap);
        AssertWhole(binaryAnalysis);
        AssertWhole(soapAnalysis);
        var first = binary.State!;
        var second = soap.State!;
        AssertEquivalentSaves(binary.Save, soap.Save);
        Assert.Equal(binary.Save, SaveCodec.Write(first));
        Assert.Equal(soap.Save, SaveCodec.Write(second));

        const int minutesPerDay = 24 * 60;
        var start = first.Clock.Capture().AbsoluteMinute;
        for (var day = 0; day < 3; day++)
        {
            for (var minute = 0; minute < minutesPerDay; minute++)
            {
                first.AdvanceOneMinute();
                second.AdvanceOneMinute();
            }
            Assert.Equal(start + (day + 1) * minutesPerDay, first.Clock.Capture().AbsoluteMinute);
            var binarySave = SaveCodec.Write(first);
            var soapSave = SaveCodec.Write(second);
            AssertEquivalentSaves(binarySave, soapSave);
            second = LegacyPortWorldBuilder.Admit(soapSave, RailwayProfiles.Bundled);
            Assert.Equal(soapSave, SaveCodec.Write(second));
        }
    }

    private static void AssertWhole(LegacyImportAnalysis analysis)
    {
        Assert.False(analysis.Report.Partial);
        Assert.Empty(analysis.Model.Omissions);
        Assert.Empty(analysis.Report.Removed);
        Assert.Empty(analysis.Report.Adjustments);
        Assert.Empty(analysis.Report.Unreviewed);
        Assert.Equal(analysis.Report.Totals.Ids, analysis.Report.Totals.IdsImported);
    }

    private static void AssertEquivalentSaves(byte[] binary, byte[] soap)
    {
        var first = JsonNode.Parse(binary)!;
        var second = JsonNode.Parse(soap)!;
        Assert.Equal("test1", first["packedTerrain"]!["name"]!.GetValue<string>());
        Assert.Equal("test2", second["packedTerrain"]!["name"]!.GetValue<string>());
        foreach (var save in new[] { first, second })
        {
            var terrain = save["packedTerrain"]!.AsObject();
            terrain.Remove("name");
            // The import request and its hash record each source file's name and SHA-256.
            var provenance = terrain["provenance"]!.AsObject();
            provenance.Remove("requestHash");
            provenance.Remove("requestJson");
        }
        Assert.Equal(first.ToJsonString(), second.ToJsonString());
    }

    // ------------------------------------------------------------------ the owner's real stadium (P10-08)

    private const string RealStadium = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd";
    private const string RealStadiumSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt";

    private static (LegacyImportAnalysis Analysis, LegacyPortWorld Imported) ImportSample(string path)
    {
        var catalog = Catalog();
        var analysis = LegacyImportAnalysis.Run(File.ReadAllBytes(Path.Combine(Root(), path)), Path.GetFileName(path), catalog,
            LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));
        Assert.True(analysis.Plan.Valid, string.Join("; ", analysis.Plan.Violations));
        return (analysis, LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256));
    }

    [Fact]
    public void ReversedTrainKeepsItsOrderPositionsAndDirection()
    {
        // TR1 of the owner's stadium save: three cars on straight track, its two ends of different types.
        var catalog = Catalog();
        var definitions = LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled);
        var model = LegacyWorldMapper.Map(LegacyImport.Read(File.ReadAllBytes(Path.Combine(Root(), RealStadium)), Path.GetFileName(RealStadium)));
        var source = Assert.Single(model.Trains, t => t.StateName == "Moving");
        Assert.Equal([(73, 28, 4), (73, 27, 4), (73, 26, 4)],
            source.Cars.Select(c => (c.State.Location!.Value.X, c.State.Location.Value.Y, c.State.Direction!.Value.Index)));
        // As ExAV's Train.reverse leaves it: every car faces the other way in place, the array is swapped, the
        // flag toggles and TrainCar.index stays.
        var turned = source with
        {
            IsReversed = true,
            Cars = source.Cars.Reverse().Select(c => c with { State = c.State with { Direction = new LegacyDirection(0) } }).ToArray(),
        };
        typeof(LegacyWorldModel).GetProperty(nameof(LegacyWorldModel.Trains))!
            .SetValue(model, model.Trains.Select(t => t.SourceId == source.SourceId ? turned : t).ToArray());
        var plan = LegacyImportCascade.Apply(model, LegacyContributionResolver.Resolve(model, catalog), definitions);
        Assert.True(plan.Valid, string.Join("; ", plan.Violations));
        var imported = LegacyPortWorldBuilder.Build(plan, catalog, RailwayProfiles.Bundled, new string('0', 64));

        var session = LegacyPortWorldBuilder.Admit(imported.Save, RailwayProfiles.Bundled);
        FleetTrain Train() => session.World.Fleet!.Trains.Single(t => t.Id == imported.Identities[source.SourceId]);
        var train = Train();
        Assert.True(train.IsReversed);
        Assert.Equal(turned.Cars.Select(c => imported.Identities[c.SourceId]), train.Cars.Select(c => c.Id));
        Assert.Equal(turned.Cars.Select(c => c.Contribution), train.Cars.Select(c => c.Definition.ContributionId));
        Assert.Equal([2, 1, 0], train.Cars.Select(c => c.OriginalIndex));
        Assert.Equal([new(new(73, 26, 2), new(0)), new(new(73, 27, 2), new(0)), new(new(73, 28, 2), new(0))],
            train.Cars.Select(c => Assert.IsType<FleetCarState.Inside>(c.State)));
        Assert.Equal(source.Cars[^1].SourceId, turned.Cars[0].SourceId);
        // It runs on that way: the old tail leads, and each car follows into the voxel ahead of it.
        for (var minute = 0; minute < 60 && Train().Cars[0].State == train.Cars[0].State; minute++) session.AdvanceOneMinute();
        var moved = Train();
        Assert.True(moved.IsReversed);
        Assert.Equal(train.Cars.Select(c => c.Id), moved.Cars.Select(c => c.Id));
        Assert.Equal(new Location(73, 25, 2), Assert.IsType<FleetCarState.Inside>(moved.Head.State).Location);
        Assert.Equal(train.Cars.Take(2).Select(c => ((FleetCarState.Inside)c.State).Location),
            moved.Cars.Skip(1).Select(c => ((FleetCarState.Inside)c.State).Location));
    }

    [Fact]
    public void RealStadiumSaveMigratesTheStadium()
    {
        // The owner's ExAV 2.1.1.12 save (test5.ftgd, 17 December) with a bundled SoccerStadium built and one game
        // played. Expected values are read from the raw save's object graph (StadiumStructure #1017, its
        // PopulationImpl, SpecialStationListenerImpl and five Game objects), not from the importer.
        var (analysis, imported) = ImportSample(RealStadium);
        Assert.DoesNotContain(analysis.Model.Omissions, o => o.TypeName.Contains("soccerstadium", StringComparison.Ordinal));
        // The stadium classes are measured stable layouts now (they were source-derived until this sample).
        var adapted = LegacyImport.Read(File.ReadAllBytes(Path.Combine(Root(), RealStadium)), Path.GetFileName(RealStadium));
        Assert.DoesNotContain(adapted.Adaptations, a => a.Kind is LegacyAdaptationKind.UnknownType or LegacyAdaptationKind.NoStableLayout);
        var structure = Assert.Single(analysis.Plan.World.Structures, s => s.Stadium is not null);
        Assert.Equal(new LegacyLocation(35, 29, 2), structure.BaseLocation);
        var source = structure.Stadium!;
        Assert.Equal(4, source.FutureGameIds.Count);
        Assert.Single(source.PastGameIds);
        Assert.NotNull(source.SpecialListenerId);

        var stadium = Assert.Single(imported.State!.World.Economy!.State.Stadiums);
        Assert.Equal(imported.Identities[structure.SourceId], stadium.OwnerId);
        Assert.Equal(("Muff", "Dark Murloc", 40000), (stadium.StadiumName, stadium.TeamName, stadium.Capacity));
        Assert.Equal((40, 39, 1, 0, 0), (stadium.Strength, stadium.Popularity, stadium.Matches, stadium.Wins, stadium.Draws));
        Assert.Equal((10, 10), (stadium.Base, stadium.Entering));
        // Games take port IDs in source object order; opponents are OpponentTeam.OPPONENTS indices
        // (ガンバレ太阪 6, ヴィッセル榊戸 7, 横濱Fマノリス 8, サソルッチェ狭島 9).
        Assert.Equal(new (long, int, long)[] { (1, 8, 150900), (2, 9, 160680), (3, 8, 171060), (4, 7, 180840), (5, 6, 140520) },
            stadium.Games.Select(g => (g.Id, g.Opponent, g.DateMinute)).ToArray());
        Assert.Equal([5L], stadium.Past.ToArray());
        Assert.Equal(6, stadium.NextGameId);

        // Upcoming games: each keeps its onGameDate one-shot, at the game date and with ExAV's insertion order.
        foreach (var (game, sourceId) in stadium.Games.Take(4).Zip(source.FutureGameIds))
        {
            Assert.Null(game.Result);
            var entry = Assert.Single(analysis.Plan.World.Clock.Entries, e => e.Handler.TargetId == sourceId && e.Handler.Method == "onGameDate");
            Assert.Equal((entry.Due.Minutes, (long)entry.InsertionId), (game.PlayCallback!.DueMinute, game.PlayCallback.Order));
            Assert.Equal(game.DateMinute, game.PlayCallback.DueMinute);
            Assert.Equal(EconomyHandlers.GamePlay(stadium.OwnerId, game.Id), game.PlayCallback.HandlerId);
            Assert.Null(game.TimeoutCallback);
        }
        // The played game: score "0-1", 28,020 spectators, the audience already returned (10). Game.onGameDate
        // registered onTimeout 28 days on (DAYS_RECORD_EFFECTIVE) and the 1 h / 3 h audience-return one-shots,
        // which had fired by the save (clock 141740).
        var played = stadium.Games[4];
        Assert.Equal(new StadiumResult(new(0, 1), 28020, 10), played.Result);
        Assert.Null(played.PlayCallback);
        Assert.Equal(played.DateMinute + StadiumState.RecordEffective, played.TimeoutCallback!.DueMinute);
        var timeout = Assert.Single(analysis.Plan.World.Clock.Entries,
            e => e.Handler.TargetId == source.PastGameIds[0] && e.Handler.Method == "onTimeout");
        Assert.Equal(timeout.InsertionId, played.TimeoutCallback.Order);
        Assert.Null(played.ReturnStartCallback);
        Assert.Null(played.ReturnEndCallback);
        // Season timers: the repeated decay (30 days) and the new-year one-shot keep their queued due minutes.
        Assert.Equal((StadiumState.DecayInterval, 181042L), (stadium.DecayCallback!.Interval, stadium.DecayCallback.DueMinute));
        Assert.Equal(533842, stadium.NewYearCallback!.DueMinute);
        Assert.DoesNotContain(imported.Notes, n => n.Detail.StartsWith("stadium", StringComparison.Ordinal));
        Assert.Empty(analysis.Report.Unreviewed);

        // Not ExAV: an imported city starts with the same rules as a new one, and the save keeps them.
        Assert.Equal(CityDevelopmentSettings.NewCity, imported.State.World.City!.State.Settings);
        Assert.Equal(CityDevelopmentSettings.NewCity, LegacyPortWorldBuilder.Admit(imported.Save!, RailwayProfiles.Bundled).World.City!.State.Settings);

        // The placed structure is the bundled stadium at the source location.
        var placed = Assert.Single(imported.State.World.City!.State.Structures, s => s.Id == stadium.OwnerId);
        Assert.Equal(new Location(35, 29, 2), placed.Location);
        Assert.Equal(CityStructureKind.Stadium, RailwayProfiles.Bundled.City!.Structures.Single(d => d.Reference == placed.Definition).Kind);
    }

    [Fact]
    public void RealStadiumSaveImportsEquallyFromBothEncodings()
    {
        // test5.ftgd and test6.ftgt are one world: the stadiums and the rest of the economy convert equally.
        var binary = ImportSample(RealStadium).Imported.State!.World.Economy!;
        var soap = ImportSample(RealStadiumSoap).Imported.State!.World.Economy!;
        Assert.Single(binary.State.Stadiums);
        Assert.Equal(JsonSerializer.Serialize(binary.State.Stadiums), JsonSerializer.Serialize(soap.State.Stadiums));
        Assert.Equal(JsonSerializer.Serialize(binary.State), JsonSerializer.Serialize(soap.State));
    }

    [Fact]
    public void RealStadiumContinuesThroughItsNextGame()
    {
        // Continue the imported world live past game 1 (minute 150900) and its 3 h audience return.
        var (_, imported) = ImportSample(RealStadium);
        var session = imported.State!;
        var start = session.Clock.Capture().AbsoluteMinute;
        Assert.Equal(141740, start);
        while (session.Clock.Capture().AbsoluteMinute <= 150900 + StadiumState.ReturnEndDelay) session.AdvanceOneMinute();
        var stadium = Assert.Single(session.World.Economy!.State.Stadiums);
        var game = stadium.Games.Single(g => g.Id == 1);
        Assert.NotNull(game.Result);
        Assert.Equal(2, stadium.Matches);
        Assert.Contains(1L, stadium.Past);
        Assert.Null(game.PlayCallback);
        Assert.Equal(150900 + StadiumState.RecordEffective, game.TimeoutCallback!.DueMinute);
        // Both audience-return one-shots have fired: the returning audience is back to the base 10.
        Assert.Null(game.ReturnStartCallback);
        Assert.Null(game.ReturnEndCallback);
        Assert.Equal(StadiumState.BaseAudience, game.Result!.ReturningAudience);
        Assert.InRange(game.Result.Audience, 0, stadium.Capacity);
        // The earlier game's record is still held until its own timeout (minute 180840).
        Assert.NotNull(stadium.Games.Single(g => g.Id == 5).TimeoutCallback);
        // Save → reopen gives equal bytes.
        var bytes = SaveCodec.Write(session);
        Assert.Equal(bytes, SaveCodec.Write(LegacyPortWorldBuilder.Admit(bytes, RailwayProfiles.Bundled)));
    }

    [Fact]
    public void YenPricesArePreservedAndMissingRepricingTimersAreRegisteredOnce()
    {
        const string path = "tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-port.ftgd";
        var (analysis, imported) = ImportSample(path);
        var session = imported.State!;
        var pending = session.Clock.Capture().Pending;
        var random = new RandomStreams();
        var companies = analysis.Plan.World.Subsidiaries.OrderBy(s => imported.Identities[s.OwnerId!.Value]).ToArray();
        Assert.Equal(3, companies.Length);
        foreach (var company in companies)
        {
            var id = imported.Identities[company.OwnerId!.Value];
            var subsidiary = session.World.City!.Structure(id).Subsidiary!;
            Assert.Equal(company.Price, subsidiary.MarketPrice);
            var timer = Assert.Single(pending, a => a.HandlerId == CityHandlers.Subsidiary(id));
            Assert.Equal(timer, subsidiary.Callback);
            Assert.Equal(session.Clock.Time.AbsoluteMinute + CityValuation.RepricingDelay(random), timer.DueMinute);
        }
        Assert.Equal(random["time-length"].NextDouble(), session.Random["time-length"].NextDouble());
    }

    [Fact]
    public void StadiumGamesAndPendingCallbacksSurviveConversion()
    {
        const string path = "tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-port.ftgd";
        var catalog = Catalog();
        var analysis = LegacyImportAnalysis.Run(File.ReadAllBytes(Path.Combine(Root(), path)), Path.GetFileName(path), catalog,
            LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));
        var source = Assert.Single(analysis.Plan.World.Structures, s => s.Stadium is not null).Stadium!;
        Assert.Equal(3, source.Games.Count);
        Assert.Equal((3000, 2000), (source.Base, source.Entering));
        var imported = LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256);
        var stadium = Assert.Single(imported.State!.World.Economy!.State.Stadiums);
        Assert.Equal((3000, 2000), (stadium.Base, stadium.Entering));
        Assert.Equal(3, stadium.Games.Length);
        var future = Assert.Single(stadium.Games, g => g.Result is null);
        Assert.NotNull(future.PlayCallback);
        Assert.Equal(future.DateMinute, future.PlayCallback!.DueMinute);
        var sourcePlay = Assert.Single(analysis.Plan.World.Clock.Entries,
            e => e.Handler.TargetId == source.FutureGameIds.Single() && e.Handler.Method == "onGameDate");
        Assert.Equal(sourcePlay.InsertionId, future.PlayCallback.Order);
        var played = Assert.Single(stadium.Games, g => g.Result?.Score.Home == 2);
        Assert.Equal(5, played.Opponent);
        Assert.Equal((2, 1, 9000, 3000), (played.Result!.Score.Home, played.Result.Score.Away, played.Result.Audience, played.Result.ReturningAudience));
        Assert.Contains(played.Id, stadium.Past);
        Assert.NotNull(played.TimeoutCallback);
        Assert.Null(played.ReturnStartCallback);
        Assert.NotNull(played.ReturnEndCallback);
        Assert.Equal(played.DateMinute + 3 * 60, played.ReturnEndCallback!.DueMinute);
        var sourceReturn = Assert.Single(analysis.Plan.World.Clock.Entries,
            e => e.Handler.TargetId == source.PastGameIds[0] && e.Handler.Method == "onEndAudienceReturn");
        Assert.Equal(sourceReturn.InsertionId, played.ReturnEndCallback.Order);
        var recent = Assert.Single(stadium.Games, g => g.Result?.Score.Home == 1);
        Assert.Equal(6, recent.Opponent);
        Assert.Equal((1, 1, 6000, 10), (recent.Result!.Score.Home, recent.Result.Score.Away, recent.Result.Audience, recent.Result.ReturningAudience));
        Assert.Contains(recent.Id, stadium.Past);
        Assert.NotNull(recent.TimeoutCallback);
        Assert.NotNull(recent.ReturnStartCallback);
        Assert.NotNull(recent.ReturnEndCallback);
        Assert.Equal(recent.DateMinute + 60, recent.ReturnStartCallback!.DueMinute);
        Assert.NotNull(stadium.DecayCallback);
        Assert.NotNull(stadium.NewYearCallback);
        Assert.DoesNotContain(imported.Notes, n => n.Detail.StartsWith("stadium games:", StringComparison.Ordinal));
        Assert.Equal(imported.Save, LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256).Save);
    }
}

// xUnit v2 needs the skip reason at discovery time for optional local files.
public sealed class LegacySampleFactAttribute : FactAttribute
{
    public LegacySampleFactAttribute(string path)
    {
        if (!File.Exists(Path.Combine(LegacyPortWorldTests.Root(), path)))
            Skip = $"Requires the local ExAV sample {path}";
    }
}
