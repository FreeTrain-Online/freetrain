using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;

// The operator's map size limit (FreeTrainOnline:MaximumMapCells) and per-client sign-in limiting.
[Collection("World creation")]
public class WorldLimitsTests
{
    private static readonly WorldLimits Small = new(WorldLimits.MinimumMapCells, 10_000);
    private static byte[] Save(int width, int height)
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "limits", new(width, height, 6), 1);
        return SaveCodec.Write(new TerrainSessionState(TerrainWorld.Empty(request, TerrainProfiles.Active), TerrainProvenance.From(request)));
    }
    private static async Task<string> Code(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()!;

    [Fact]
    public void Limits_count_cells_and_reject_unusable_settings()
    {
        Assert.True(Small.Allows(256, 256));
        Assert.True(Small.Allows(2048, 32));
        Assert.False(Small.Allows(257, 256));
        Assert.False(Small.Allows(int.MaxValue, int.MaxValue));
        new WorldLimits().Validate();
        Assert.True(new WorldLimits().Allows(1500, 1090));
        new WorldLimits().Require(new(1500, 1090, 45), 24);
        Assert.Equal("forestTooLarge", Assert.Throws<WorldLimitException>(() => new WorldLimits().Require(new(1500, 1090, 45), 25)).Message);
        new WorldLimits().Require(new(600, 600, 24), 90);
        Assert.Throws<InvalidOperationException>(() => new WorldLimits(MaximumForestCells: -1).Validate());
        Assert.Throws<InvalidOperationException>(() => new WorldLimits(WorldLimits.MinimumMapCells - 1).Validate());
        Assert.Throws<InvalidOperationException>(() => new WorldLimits(WorldCreationProfile.MaxCells + 1).Validate());
    }

    [Fact]
    public void Map_size_is_read_from_the_save_header_only()
    {
        var save = Save(300, 256);
        Assert.Equal((300, 256), SaveCodec.PeekMapSize(save));
        // A save cut off after its header still declares its size; other bytes are left to ReadWorld.
        var header = Encoding.UTF8.GetString(save).IndexOf("\"rails\"", StringComparison.Ordinal);
        Assert.Equal((300, 256), SaveCodec.PeekMapSize(save.AsSpan(0, header)));
        foreach (var other in new[] { "", "[]", "{}", "{\"map\":7}", "{\"map\":{\"width\":3}}", "{\"map\":{\"width\":-1,\"height\":3}}", "not json" })
            Assert.Null(SaveCodec.PeekMapSize(Encoding.UTF8.GetBytes(other)));
    }

    [Fact]
    public async Task Every_way_to_bring_in_a_world_respects_the_limit_and_keeps_the_current_one()
    {
        var directory = Path.Combine(Path.GetTempPath(), "world-limits-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var large = Save(300, 256);
            File.WriteAllBytes(Path.Combine(directory, "slot1.json"), large);
            await using var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true, limits: Small);
            var before = await server.Bootstrap();
            var original = await server.Http.GetByteArrayAsync("/api/saves/download");
            using var socket = await server.Connect();
            Assert.Contains($"\"maximumCells\":{Small.MaximumMapCells}", await server.Http.GetStringAsync("/api/worlds/limits"));

            var epoch = $"expectedWorldEpoch={before.WorldEpoch}";
            async Task Rejected(HttpResponseMessage response, string code = "mapTooLarge")
            {
                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
                Assert.Equal(code, await Code(response));
            }
            await Rejected(await server.Http.PostAsync($"/api/saves/upload?{epoch}", new ByteArrayContent(large)));
            await Rejected(await server.Http.PostAsync($"/api/saves/validate?{epoch}", new ByteArrayContent(large)));
            await Rejected(await server.Http.PostAsync($"/api/saves/slot1/load?{epoch}", null));
            await Rejected(await server.Http.PostAsync($"/api/saves/partial/analyse?{epoch}&fileName=large.json", new ByteArrayContent(large)));
            Task<HttpResponseMessage> Create(string kind, object body) => server.Http.PostAsync($"/api/worlds/{kind}/preview",
                new StringContent(JsonSerializer.Serialize(body, NetworkSession.Json), Encoding.UTF8, "application/json"));
            await Rejected(await Create("empty", new EmptyPreviewRequest("large", new(300, 256, 6), 1, before.WorldEpoch, before.Snapshot.Revision)));
            await Rejected(await Create("generated", new GeneratedPreviewRequest("large", new(300, 256, 16), 4,
                WorldCreationProfile.Generated().Options, before.WorldEpoch, before.Snapshot.Revision)));
            var wooded = WorldCreationProfile.Generated().Options;
            await Rejected(await Create("generated", new GeneratedPreviewRequest("wooded", new(200, 200, 16), 4,
                wooded with { Forests = wooded.Forests with { CoveragePercent = 30 } }, before.WorldEpoch, before.Snapshot.Revision)), "forestTooLarge");
            await Rejected(await server.Http.PostAsync($"/api/worlds/heightmap/preview?name=large&h=300&v=256&z=16&water=4&epoch={before.WorldEpoch}&revision={before.Snapshot.Revision}",
                new ByteArrayContent([1])));
            Assert.Equal(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
            Assert.Equal(large, File.ReadAllBytes(Path.Combine(directory, "slot1.json")));

            // The largest allowed map still loads.
            var allowed = await server.Http.PostAsync($"/api/saves/upload?{epoch}", new ByteArrayContent(Save(256, 256)));
            Assert.True(allowed.IsSuccessStatusCode, await allowed.Content.ReadAsStringAsync());
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void An_oversized_checkpoint_stops_startup_and_is_never_discarded()
    {
        var directory = Path.Combine(Path.GetTempPath(), "world-limits-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "checkpoint.json");
            var large = Save(300, 256);
            File.WriteAllBytes(file, large);
            using (var storage = new SaveStorage(directory))
            {
                var error = Assert.Throws<InvalidOperationException>(() => new NetworkSession(new(), storage, startupWorld: TestWorlds.SmallStartup(), limits: Small));
                Assert.Contains(WorldLimits.MapKey, error.Message);
                Assert.Equal(large, File.ReadAllBytes(file));
                // Raising the limit continues the same game.
                Assert.Null(new NetworkSession(new(), storage, startupWorld: TestWorlds.SmallStartup()).StartupSaveError);
            }
            Assert.Equal(large, File.ReadAllBytes(file));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void A_startup_world_over_the_limit_is_a_configuration_error() =>
        Assert.Contains("StartupWorld", Assert.Throws<InvalidOperationException>(() =>
            new NetworkSession(new(), startupWorld: new() { Width = 400, Height = 600 }, limits: Small)).Message);

    [Fact]
    public async Task The_example_access_keys_are_refused()
    {
        async Task Refused(string owner, string player) => Assert.Contains("example", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NetworkTests.Harness.Start(owner, participants: new()
            {
                ["FreeTrainOnline:Participants:0:Id"] = "player", ["FreeTrainOnline:Participants:0:Role"] = "operator",
                ["FreeTrainOnline:Participants:0:Secret"] = player,
            }))).Message);
        await Refused("replace-with-a-random-operator-key", "player-secret");
        await Refused("owner-secret", "replace-with-a-random-key");
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_client()
    {
        await using var server = await NetworkTests.Harness.Start("owner-secret", trustedProxy: "127.0.0.1");
        async Task<HttpStatusCode> SignIn(string client, string secret)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/access") { Content = JsonContent.Create(new { secret }) };
            request.Headers.Add("X-Forwarded-For", client);
            return (await server.Http.SendAsync(request)).StatusCode;
        }
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.Unauthorized, await SignIn("203.0.113.7", "guess"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await SignIn("203.0.113.7", "owner-secret"));
        Assert.Equal(HttpStatusCode.NoContent, await SignIn("198.51.100.4", "owner-secret"));
        Assert.Equal(NetworkEndpoints.AccessClient(IPAddress.Parse("2001:db8:1:2::1")), NetworkEndpoints.AccessClient(IPAddress.Parse("2001:db8:1:2:ffff::9")));
        Assert.NotEqual(NetworkEndpoints.AccessClient(IPAddress.Parse("2001:db8:1:2::1")), NetworkEndpoints.AccessClient(IPAddress.Parse("2001:db8:1:3::1")));
        Assert.Equal("203.0.113.7", NetworkEndpoints.AccessClient(IPAddress.Parse("::ffff:203.0.113.7")));
    }
}
