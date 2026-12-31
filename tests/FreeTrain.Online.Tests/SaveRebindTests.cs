using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Server;
using Xunit;

namespace FreeTrain.Online.Tests;

// P10-08 D4 (rebind + verify): a current-format save written against another catalog revision.
public sealed class SaveRebindTests
{
    private const string OldVersion = "1";
    private static readonly Lazy<byte[]> Save = new(() =>
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FreeTrain.Online.slnx"))) root = root.Parent;
        var bytes = File.ReadAllBytes(Path.Combine(root!.FullName, "tests/fixtures/legacy-synthetic/exav-2.1.1.12-synthetic-port.ftgd"));
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        var catalog = LegacyContributionCatalog.Create(LegacyContributionCatalog.FromCatalog(
            PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()));
        var analysis = LegacyImportAnalysis.Run(bytes, "port.ftgd", catalog, LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));
        return LegacyPortWorldBuilder.Build(analysis.Plan, catalog, RailwayProfiles.Bundled, analysis.Report.Source.Sha256, admit: false).Save;
    });
    private static string InstalledVersion => RailwayProfiles.Bundled.Terrain.Packs.Single().Version;
    private static bool Known(string pack, string id) => PreparedContentCatalog.Bundled.FindDefinition(pack, id) != null ||
        PreparedContentCatalog.Bundled.FindRenderRecipe(pack, id) != null;
    private static SaveRebindAnalysis Analyse(byte[] bytes) => SaveRebind.Analyse(bytes, "old.json", RailwayProfiles.Bundled.Terrain.Packs, Known);
    private static byte[] Replace(byte[] bytes, string from, string to) => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(from, to));
    private static byte[] DowngradeVersion(byte[] bytes) => Replace(bytes, $"\"version\":\"{InstalledVersion}\"", $"\"version\":\"{OldVersion}\"");

    [Fact]
    public void A_revised_catalog_rebinds_to_exactly_the_current_document()
    {
        var current = Save.Value;
        var text = Encoding.UTF8.GetString(current);
        var pinned = text.Split($"\"version\":\"{InstalledVersion}\"").Length - 1;
        Assert.True(pinned > 1, "the fixture holds pack-pinned train bindings besides requiredPacks");
        var old = DowngradeVersion(current);

        var analysis = Analyse(old);
        var pack = Assert.Single(analysis.Packs);
        Assert.Equal(SaveRebindStatus.Revised, pack.Status);
        Assert.Equal(OldVersion, pack.Version);
        Assert.Empty(analysis.Missing);
        Assert.Empty(analysis.Removed);
        Assert.True(analysis.Importable);
        Assert.Equal(current, analysis.Rebound);
        Assert.Contains(analysis.Kept, c => c.Key == "trains");
        Assert.Contains(analysis.Kept, c => c.Key == "structures");
        Assert.Contains(analysis.Kept, c => c.Key == "TrainController");
        Assert.NotNull(LegacyPortWorldBuilder.Admit(analysis.Rebound!, RailwayProfiles.Bundled));
        Assert.Contains("revised on this server", analysis.ToText());
        Assert.Contains("改訂版", analysis.ToText("ja"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_checkpoint_from_a_revised_catalog_loads_at_startup(bool customHost)
    {
        await WithCheckpoint(DowngradeVersion(Save.Value), async (storage, start) =>
        {
            var session = start(customHost);
            Assert.Null(session.StartupSaveError);
            var current = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
            var restored = await current;
            Assert.Contains($"\"version\":\"{InstalledVersion}\"", Encoding.UTF8.GetString(restored));
            Assert.DoesNotContain($"\"version\":\"{OldVersion}\"", Encoding.UTF8.GetString(restored));
            // The same game as the unchanged save, which then restarts without conversion.
            await storage.Write("checkpoint", Save.Value);
            var session2 = start(customHost); var expected = session2.CaptureSave(); session2.Tick(DateTimeOffset.UtcNow);
            Assert.Equal(await expected, restored);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_checkpoint_the_revised_catalog_cannot_hold_stops_startup_and_is_kept(bool customHost)
    {
        const string unknown = "{00000000-0000-0000-0000-00000000D4D4}";
        using var document = JsonDocument.Parse(Save.Value);
        var structure = document.RootElement.GetProperty("mixed").GetProperty("city").GetProperty("structures")[0]
            .GetProperty("definition").GetProperty("contributionId").GetString()!;
        var old = DowngradeVersion(Save.Value);
        var lacking = Replace(old, $"\"contributionId\":\"{structure}\"", $"\"contributionId\":\"{unknown}\"");
        // Every ID is known, but the load refuses the converted game.
        var refused = Replace(old, "\"coordinateSystem\":\"hv\"", "\"coordinateSystem\":\"xy\"");
        foreach (var (bytes, reason) in new[] { (lacking, unknown), (refused, "could not be converted to them: invalidSave") })
            await WithCheckpoint(bytes, (storage, start) =>
            {
                var error = Assert.Throws<InvalidOperationException>(() => start(customHost));
                Assert.Contains($"{OldVersion} (loaded: {InstalledVersion})", error.Message);
                Assert.Contains(reason, error.Message);
                Assert.Equal(bytes, storage.Read("checkpoint"));
                return Task.CompletedTask;
            });
    }

    private static async Task WithCheckpoint(byte[] bytes, Func<SaveStorage, Func<bool, NetworkSession>, Task> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "freetrain-revised-checkpoint-" + Guid.NewGuid());
        try
        {
            using var storage = new SaveStorage(directory);
            await storage.Write("checkpoint", bytes);
            await check(storage, customHost => new(new(), storage, startupWorld: TestWorlds.SmallStartup(),
                hostFactory: customHost ? (epoch, _) => SessionComposition.CreateGeneratedHost(TestWorlds.SmallStartup(), epoch) : null));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void An_unknown_contribution_is_listed_and_blocks_the_load()
    {
        var current = Encoding.UTF8.GetString(Save.Value);
        using var document = JsonDocument.Parse(current);
        var structure = document.RootElement.GetProperty("mixed").GetProperty("city").GetProperty("structures")[0]
            .GetProperty("definition").GetProperty("contributionId").GetString()!;
        const string unknown = "{00000000-0000-0000-0000-00000000D4D4}";
        var old = Replace(DowngradeVersion(Save.Value), $"\"contributionId\":\"{structure}\"", $"\"contributionId\":\"{unknown}\"");

        var analysis = Analyse(old);
        var missing = Assert.Single(analysis.Missing, m => m.ContributionId == unknown && m.Path == "mixed.city.structures.definition");
        Assert.True(missing.Instances >= 1);
        Assert.Contains(analysis.Removed, c => c.Key == "structures");
        Assert.Null(analysis.Rebound);
        Assert.False(analysis.Importable);
        Assert.Contains(unknown, analysis.ToText());
        Assert.Contains("cannot be loaded", analysis.ToText());
    }

    [Fact]
    public void An_absent_pack_without_references_is_dropped_and_one_with_references_is_missing()
    {
        var extra = $"{{\"id\":\"other-pack\",\"version\":\"{OldVersion}\"}}";
        var unused = Replace(Save.Value, "\"requiredPacks\":[", "\"requiredPacks\":[" + extra + ",");
        var analysis = Analyse(unused);
        Assert.Contains(analysis.Packs, p => p.Id == "other-pack" && p.Status == SaveRebindStatus.Absent);
        Assert.Equal(Save.Value, analysis.Rebound);

        var used = Encoding.UTF8.GetString(unused);
        var at = used.IndexOf("\"packId\":\"fto-bundled\",\"contributionId\":\"{", StringComparison.Ordinal);
        used = used[..at] + "\"packId\":\"other-pack\"" + used[(at + "\"packId\":\"fto-bundled\"".Length)..];
        var blocked = Analyse(Encoding.UTF8.GetBytes(used));
        Assert.Contains(blocked.Missing, m => m.PackId == "other-pack");
        Assert.False(blocked.Importable);
    }

    [Fact]
    public void Matching_packs_and_other_formats_are_not_a_rebind_case()
    {
        Assert.Equal("incompatibleSave", Assert.Throws<InvalidDataException>(() => Analyse(Save.Value)).Message);
        var older = Replace(DowngradeVersion(Save.Value), "\"saveVersion\":16", "\"saveVersion\":15");
        Assert.Equal("incompatibleSave", Assert.Throws<InvalidDataException>(() => Analyse(older)).Message);
        var rules = Replace(DowngradeVersion(Save.Value), "\"ruleset\":\"mixed-railway-1\"", "\"ruleset\":\"mixed-railway-0\"");
        Assert.Equal("incompatibleSave", Assert.Throws<InvalidDataException>(() => Analyse(rules)).Message);
        Assert.Equal("invalidSave", Assert.Throws<InvalidDataException>(() => Analyse("{\"saveVersion\":"u8.ToArray())).Message);
    }
}
