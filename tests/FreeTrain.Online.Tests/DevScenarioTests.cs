using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Xunit;
using static global::NetworkTests;

namespace FreeTrain.Online.Tests;

// Developer scenarios: the P7-32 capacity cities offered for hands-on testing,
// served only when FreeTrainOnline:DevScenarios:Enabled is set, started only by
// an Owner and loaded through the save path.
public class DevScenarioTests
{
    static Dictionary<string, string?> Settings(bool enabled) => new()
    {
        [DevScenarioEndpoints.EnabledKey] = enabled ? "true" : null,
        ["FreeTrainOnline:Participants:0:Id"] = "viewer", ["FreeTrainOnline:Participants:0:Role"] = "observer", ["FreeTrainOnline:Participants:0:Secret"] = "viewer-key"
    };
    static async Task<Harness> Owner(bool enabled)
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
    // Census of the parts the small scene budgets (doc/web-parity-city-capacity.md).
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
        Assert.Equal(["small", "medium"], offer.GetProperty("sizes").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(3, offer.GetProperty("defaultSeed").GetInt32());
        Assert.Equal("idle", offer.GetProperty("job").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsync("/api/dev/scenarios/cancel", null)).StatusCode);
        foreach (var query in new[] { $"size=large&expectedWorldEpoch={epoch}", "size=small", $"size=small&seed=x&expectedWorldEpoch={epoch}" })
            Assert.Equal(HttpStatusCode.BadRequest, (await server.Http.PostAsync("/api/dev/scenarios/build?" + query, null)).StatusCode);
        var stale = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch + 1}", null);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("staleEpoch", await stale.Content.ReadAsStringAsync());
        Assert.Equal("idle", (await Status(server.Http)).GetProperty("state").GetString());
        Assert.Equal(epoch, (await server.Bootstrap()).WorldEpoch);
    }

    [Fact]
    public async Task Owner_cancels_a_build_then_builds_and_loads_the_small_city()
    {
        await using var server = await Owner(enabled: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;

        Assert.Equal(HttpStatusCode.Accepted, (await server.Http.PostAsync($"/api/dev/scenarios/build?size=medium&expectedWorldEpoch={epoch}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Http.PostAsync("/api/dev/scenarios/cancel", null)).StatusCode);
        Assert.Equal("cancelled", (await Until(server.Http, "cancelled", "completed", "failed")).GetProperty("state").GetString());
        Assert.Equal(epoch, (await server.Bootstrap()).WorldEpoch);

        var started = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var job = await started.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("building", "small", 3), (job.GetProperty("state").GetString(), job.GetProperty("size").GetString(), job.GetProperty("seed").GetInt32()));
        var busy = await server.Http.PostAsync($"/api/dev/scenarios/build?size=small&expectedWorldEpoch={epoch}", null);
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        Assert.Contains("creationBusy", await busy.Content.ReadAsStringAsync());
        job = await Until(server.Http, "completed", "failed", "cancelled");
        Assert.Equal("completed", job.GetProperty("state").GetString());
        Assert.Equal(1.0, job.GetProperty("progress").GetDouble());

        Assert.True((await server.Bootstrap()).WorldEpoch > epoch);
        var save = await server.Http.GetByteArrayAsync("/api/saves/download");
        var world = SaveCodec.ReadWorld(save, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal((8, 8, 200, 0), Census(world));
    }

    [Fact]
    public async Task Startup_scenario_is_the_accepted_small_city_and_is_validated()
    {
        Assert.Throws<InvalidOperationException>(() => new NetworkSession(new(), startupWorld: new() { Scenario = "large" }));
        var session = new NetworkSession(new(), startupWorld: new() { Scenario = "small" });
        var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
        var bytes = await capture;
        Assert.Equal((8, 8, 200, 0), Census(SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!));
        // The same world CityCapacityTests pins at the accepted minute.
        Assert.Equal("805e4d03673704fdc8ceb558edbd5b9edec2a8f0b247aa4894c6df94056e39cc", Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }
}
