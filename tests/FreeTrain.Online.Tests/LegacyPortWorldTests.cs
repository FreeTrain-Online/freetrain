using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public sealed class LegacyPortWorldTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static LegacyContributionCatalog Catalog()
    {
        using var stream = typeof(PreparedContentCatalog).Assembly.GetManifestResourceStream("BundledCatalog")!;
        return LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(
            PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()));
    }

    [Theory]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd")]
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt")]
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

    [Fact]
    public void AvailableOwnerSamplesPassAdmissionAndAreDeterministic()
    {
        foreach (var path in new[] { "tmp/チョココロネB400x600x16.ftgd", "tmp/000-001-sample-save/データ０１.ftgd" })
            if (File.Exists(Path.Combine(Root(), path))) ConvertedWorldPassesAdmissionAndIsDeterministic(path);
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
