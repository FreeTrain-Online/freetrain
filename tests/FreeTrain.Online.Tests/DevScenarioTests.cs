using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;
using static global::NetworkTests;

namespace FreeTrain.Online.Tests;

// Developer scenarios: the DevCityScene worlds offered for hands-on testing,
// served only when FreeTrainOnline:DevScenarios:Enabled is set, started only by
// an Owner, cached by build identity and loaded through the save path.
public sealed class DevScenarioTests : IDisposable
{
    readonly string cacheDirectory = Path.Combine(Path.GetTempPath(), "dev-scenario-cache-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(cacheDirectory)) Directory.Delete(cacheDirectory, true); }

    Dictionary<string, string?> Settings(bool enabled) => new()
    {
        [DevScenarioEndpoints.EnabledKey] = enabled ? "true" : null,
        ["FreeTrainOnline:DevScenarios:CacheDirectory"] = cacheDirectory,
        ["FreeTrainOnline:Participants:0:Id"] = "viewer", ["FreeTrainOnline:Participants:0:Role"] = "observer", ["FreeTrainOnline:Participants:0:Secret"] = "viewer-key"
    };
    async Task<Harness> Owner(bool enabled)
    {
        var server = await Harness.Start("owner-key", participants: Settings(enabled), canonical: true);
        Assert.Equal(HttpStatusCode.NoContent, (await server.Http.PostAsJsonAsync("/api/access", new { secret = "owner-key" })).StatusCode);
        return server;
    }
    static async Task<JsonElement> Status(HttpClient http) =>
        (await http.GetFromJsonAsync<JsonElement>("/api/dev/scenarios")).GetProperty("job");
    static async Task<JsonElement> Until(HttpClient http, params string[] states)
    {
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (DateTime.UtcNow < deadline)
        {
            var job = await Status(http);
            if (states.Contains(job.GetProperty("state").GetString())) return job;
            await Task.Delay(200);
        }
        throw new TimeoutException("Developer scenario did not finish.");
    }
    static async Task<JsonElement> Finished(HttpClient http) => await Until(http, "completed", "failed", "cancelled");
    static async Task<MixedSessionState> Downloaded(Harness server) =>
        SaveCodec.ReadWorld(await server.Http.GetByteArrayAsync("/api/saves/download"), TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    // Census of the small world: 6 stations, 8 trains and 200 structures.
    static (int Stations, int Trains, int Structures, int Sites) Census(MixedSessionState s) =>
        (s.World.Stations!.Buildings.Length, s.Fleet!.Trains.Length, s.World.City!.State.Structures.Length,
         s.World.City.State.Structures.Count(x => !x.Construction.IsEmpty));

    [Fact]
    public async Task Developer_scenarios_are_not_served_unless_enabled()
    {
        await using var server = await Owner(enabled: false);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Http.GetAsync("/api/dev/scenarios")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Http.PostAsync("/api/dev/scenarios/build?size=small&expectedWorldEpoch=1", null)).StatusCode);
    }

    [Fact]
    public async Task Only_an_owner_starts_or_cancels_and_requests_are_checked()
    {
        await using var server = await Owner(enabled: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;
        using (var anonymous = new HttpClient { BaseAddress = server.Http.BaseAddress })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/dev/scenarios")).StatusCode);
        using var viewer = new HttpClient(new HttpClientHandler { CookieContainer = new() }) { BaseAddress = server.Http.BaseAddress };
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.PostAsJsonAsync("/api/access", new { secret = "viewer-key" })).StatusCode);
        var offer = await viewer.GetFromJsonAsync<JsonElement>("/api/dev/scenarios");
        Assert.Equal(["small", "medium", "large"], offer.GetProperty("sizes").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(3, offer.GetProperty("defaultSeed").GetInt32());
        Assert.Equal("idle", offer.GetProperty("job").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/dev/scenarios/cancel", null)).StatusCode);
        foreach (var query in new[] { $"size=extent&expectedWorldEpoch={epoch}", "size=small", $"size=small&seed=x&expectedWorldEpoch={epoch}",
                     $"size=small&complete=maybe&expectedWorldEpoch={epoch}" })
            Assert.Equal(HttpStatusCode.BadRequest, (await server.Http.PostAsync("/api/dev/scenarios/build?" + query, null)).StatusCode);
        var stale = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch + 1}", null);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("staleEpoch", await stale.Content.ReadAsStringAsync());
        Assert.Equal("idle", (await Status(server.Http)).GetProperty("state").GetString());
        Assert.Equal(epoch, (await server.Bootstrap()).WorldEpoch);
    }

    [Fact]
    public async Task Owner_cancels_a_build_then_builds_loads_and_reuses_the_small_city()
    {
        await using var server = await Owner(enabled: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;

        Assert.Equal(HttpStatusCode.Accepted, (await server.Http.PostAsync($"/api/dev/scenarios/build?size=medium&expectedWorldEpoch={epoch}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Http.PostAsync("/api/dev/scenarios/cancel", null)).StatusCode);
        Assert.Equal("cancelled", (await Finished(server.Http)).GetProperty("state").GetString());
        Assert.Equal(epoch, (await server.Bootstrap()).WorldEpoch);

        var started = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var job = await started.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("building", "small", 3, true), (job.GetProperty("state").GetString(), job.GetProperty("size").GetString(),
            job.GetProperty("seed").GetInt32(), job.GetProperty("complete").GetBoolean()));
        var busy = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null);
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.Contains("creationBusy", await busy.Content.ReadAsStringAsync());
        job = await Finished(server.Http);
        Assert.Equal(("completed", false, 1.0), (job.GetProperty("state").GetString(), job.GetProperty("cached").GetBoolean(), job.GetProperty("progress").GetDouble()));
        var loaded = (await server.Bootstrap()).WorldEpoch;
        Assert.True(loaded > epoch);
        Assert.Equal((6, 8, 200, 0), Census(await Downloaded(server)));
        Assert.Single(Directory.GetFiles(cacheDirectory, "small-3-complete-*.json"));

        // The same request again is served from the cache.
        Assert.Equal(HttpStatusCode.Accepted, (await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={loaded}", null)).StatusCode);
        job = await Finished(server.Http);
        Assert.Equal(("completed", true), (job.GetProperty("state").GetString(), job.GetProperty("cached").GetBoolean()));
        Assert.True((await server.Bootstrap()).WorldEpoch > loaded);
        Assert.Equal((6, 8, 200, 0), Census(await Downloaded(server)));
    }

    [Fact]
    public async Task Unfinished_city_loads_at_monday_morning_with_its_buildings_under_construction()
    {
        await using var server = await Owner(enabled: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;
        Assert.Equal(HttpStatusCode.Accepted, (await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&complete=false&expectedWorldEpoch={epoch}", null)).StatusCode);
        var job = await Finished(server.Http);
        Assert.Equal(("completed", false), (job.GetProperty("state").GetString(), job.GetProperty("complete").GetBoolean()));
        var world = await Downloaded(server);
        var (stations, trains, structures, sites) = Census(world);
        Assert.Equal((6, 8, 200), (stations, trains, structures));
        Assert.True(sites > 0);
        Assert.Equal(CapacityCityScene.BuildMinute, world.Clock.Time.AbsoluteMinute);
        Assert.Single(Directory.GetFiles(cacheDirectory, "small-3-unfinished-*.json"));
    }

    [Fact]
    public void Cache_keys_requests_discards_unreadable_saves_and_keeps_the_newest_entries()
    {
        Assert.Null(DevScenarioCache.Create(new() { CacheDirectory = "none" }).Directory);
        Assert.EndsWith("freetrain-dev-scenarios", DevScenarioCache.Create(new()).Directory);
        var names = new[] { ("small", 3, true), ("small", 4, true), ("small", 3, false), ("medium", 3, true) }
            .Select(r => DevScenarioCache.FileName(r.Item1, r.Item2, r.Item3)).ToArray();
        Assert.Equal(names.Length, names.Distinct().Count());
        Assert.Equal(DevScenarioCache.FileName("small", 3, false), names[2]);
        Assert.StartsWith("small-3-unfinished-", names[2]);

        Directory.CreateDirectory(cacheDirectory);
        for (int n = 0; n < DevScenarioCache.MaximumEntries + 2; n++)
        {
            var old = Path.Combine(cacheDirectory, $"old-{n}.json"); File.WriteAllText(old, "{}");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1 - n));
        }
        var target = Path.Combine(cacheDirectory, names[2]);
        File.WriteAllText(target, "{broken");
        var cache = new DevScenarioCache(cacheDirectory);
        var (save, cached) = cache.Get("small", 3, complete: false);
        Assert.False(cached);
        Assert.Equal(save, File.ReadAllBytes(target));
        var files = Directory.GetFiles(cacheDirectory);
        Assert.Equal(DevScenarioCache.MaximumEntries, files.Length);
        Assert.Contains(target, files);
        Assert.DoesNotContain(Path.Combine(cacheDirectory, $"old-{DevScenarioCache.MaximumEntries + 1}.json"), files);
        var again = cache.Get("small", 3, complete: false);
        Assert.True(again.Cached);
        Assert.Equal(save, again.Save);
    }

    [Fact]
    public async Task Startup_scenario_is_the_accepted_small_city_and_is_validated()
    {
        Assert.Throws<InvalidOperationException>(() => new NetworkSession(new(), startupWorld: new() { Scenario = "extent" }));
        var session = new NetworkSession(new(), startupWorld: new() { Scenario = "small" });
        var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
        var bytes = await capture;
        Assert.Equal((6, 8, 200, 0), Census(SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!));
        // The accepted small world itself, built again.
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(SaveCodec.Write(DevScenarios.Build("small")))), Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public async Task Unfinished_startup_scenario_comes_from_the_cache()
    {
        var cache = new DevScenarioCache(cacheDirectory);
        Assert.False(cache.Get("small", 3, complete: false).Cached);
        // A cache hit refreshes the entry's time (the pruning order).
        var entry = Path.Combine(cacheDirectory, DevScenarioCache.FileName("small", 3, false));
        File.SetLastWriteTimeUtc(entry, DateTime.UtcNow.AddDays(-1));
        var session = new NetworkSession(new(), startupWorld: new() { Scenario = "small", ScenarioComplete = false }, scenarioCache: cache);
        Assert.True(File.GetLastWriteTimeUtc(entry) > DateTime.UtcNow.AddHours(-1));
        var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
        var world = SaveCodec.ReadWorld(await capture, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(CapacityCityScene.BuildMinute, world.Clock.Time.AbsoluteMinute);
        Assert.True(Census(world).Sites > 0);
    }
}
