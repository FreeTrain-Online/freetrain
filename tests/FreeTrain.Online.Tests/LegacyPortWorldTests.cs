using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence.Legacy;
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
    [InlineData("tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd")]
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
        Assert.NotNull(LegacyPortWorldBuilder.Admit(first.Save, RailwayProfiles.Bundled));
    }

    [Fact]
    public void AvailableOwnerSamplesPassAdmissionAndAreDeterministic()
    {
        foreach (var path in new[] { "tmp/チョココロネB400x600x16.ftgd", "tmp/000-001-sample-save/データ０１.ftgd" })
            if (File.Exists(Path.Combine(Root(), path))) ConvertedWorldPassesAdmissionAndIsDeterministic(path);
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
