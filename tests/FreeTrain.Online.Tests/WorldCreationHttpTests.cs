using System.Net;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

[Collection("World creation")]
public class WorldCreationHttpTests
{
    [Fact]
    public async Task Legacy_analysis_is_read_only_and_confirmation_replaces_once()
    {
        await using var server = await NetworkTests.Harness.Start(canonical: true);
        var before = await server.Bootstrap();
        var original = await server.Http.GetByteArrayAsync("/api/saves/download");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FreeTrain.Online.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var legacy = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd"));
        var path = $"/api/saves/legacy/analyse?expectedWorldEpoch={before.WorldEpoch}&fileName=sample.ftgd";
        var analysed = await server.Http.PostAsync(path, new ByteArrayContent(legacy));
        Assert.Equal(HttpStatusCode.OK, analysed.StatusCode);
        using var report = JsonDocument.Parse(await analysed.Content.ReadAsStringAsync());
        var digest = report.RootElement.GetProperty("digest").GetString();
        Assert.Equal(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        var confirm = $"/api/saves/legacy/confirm?expectedWorldEpoch={before.WorldEpoch}&digest=";
        Assert.Equal(HttpStatusCode.Conflict, (await server.Http.PostAsync(confirm + "wrong", new ByteArrayContent(legacy))).StatusCode);
        Assert.Equal(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        var applied = await server.Http.PostAsync(confirm + digest, new ByteArrayContent(legacy));
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(before.WorldEpoch + 1, (await server.Bootstrap()).WorldEpoch);
        Assert.NotEqual(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        Assert.Equal(HttpStatusCode.Conflict, (await server.Http.PostAsync(confirm + digest, new ByteArrayContent(legacy))).StatusCode);
    }
    static List<JsonElement> Lines(string body) => body.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToList();

    [Fact]
    public async Task Legacy_progress_streams_phases_before_the_result()
    {
        await using var server = await NetworkTests.Harness.Start(canonical: true);
        var before = await server.Bootstrap();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FreeTrain.Online.slnx"))) root = root.Parent;
        var legacy = await File.ReadAllBytesAsync(Path.Combine(root!.FullName, "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd"));
        var analysed = await server.Http.PostAsync($"/api/saves/legacy/analyse?expectedWorldEpoch={before.WorldEpoch}&fileName=sample.ftgd&progress=1",
            new ByteArrayContent(legacy));
        Assert.Equal(HttpStatusCode.OK, analysed.StatusCode);
        Assert.StartsWith("application/x-ndjson", analysed.Content.Headers.ContentType?.ToString());
        var lines = Lines(await analysed.Content.ReadAsStringAsync());
        Assert.Equal(["read", "map", "resolve", "cascade", "report"], lines.SkipLast(1).Select(l => l.GetProperty("progress").GetProperty("phase").GetString()));
        Assert.Equal(0, lines[0].GetProperty("progress").GetProperty("fraction").GetDouble());
        var digest = lines[^1].GetProperty("result").GetProperty("digest").GetString();
        var confirmed = await server.Http.PostAsync($"/api/saves/legacy/confirm?expectedWorldEpoch={before.WorldEpoch}&digest={digest}&progress=1",
            new ByteArrayContent(legacy));
        lines = Lines(await confirmed.Content.ReadAsStringAsync());
        var phases = lines.SkipLast(1).Select(l => l.GetProperty("progress").GetProperty("phase").GetString()).ToArray();
        Assert.Equal(new[] { "load", "apply" }, phases[^2..].Select(p => p!).ToArray());
        Assert.Contains("economy", phases);
        Assert.DoesNotContain("admit", phases); // the final load is the admission
        Assert.Equal("confirmed", lines[^1].GetProperty("result").GetProperty("status").GetString());
        Assert.Equal(before.WorldEpoch + 1, (await server.Bootstrap()).WorldEpoch);
        // A failure after the stream started is the last line, not an HTTP status.
        var stale = await server.Http.PostAsync($"/api/saves/legacy/analyse?expectedWorldEpoch={before.WorldEpoch + 1}&progress=1",
            new ByteArrayContent([1, 2, 3]));
        Assert.Equal("invalidSave", Lines(await stale.Content.ReadAsStringAsync())[^1].GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Current_save_from_another_catalog_revision_is_analysed_then_rebound()
    {
        await using var server = await NetworkTests.Harness.Start(canonical: true);
        var before = await server.Bootstrap();
        var current = await server.Http.GetByteArrayAsync("/api/saves/download");
        var installed = FreeTrain.Online.Content.RailwayProfiles.Bundled.Terrain.Packs.Single().Version;
        var old = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(current).Replace($"\"version\":\"{installed}\"", "\"version\":\"1\""));
        var query = $"expectedWorldEpoch={before.WorldEpoch}&fileName=old.json";
        Assert.Equal(HttpStatusCode.BadRequest, (await server.Http.PostAsync($"/api/saves/validate?{query}", new ByteArrayContent(old))).StatusCode);
        // Not a D4 case: the packs already match.
        var same = await server.Http.PostAsync($"/api/saves/partial/analyse?{query}", new ByteArrayContent(current));
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
        Assert.Contains("incompatibleSave", await same.Content.ReadAsStringAsync());

        var analysed = await server.Http.PostAsync($"/api/saves/partial/analyse?{query}&progress=1", new ByteArrayContent(old));
        var lines = Lines(await analysed.Content.ReadAsStringAsync());
        Assert.True(lines[^1].TryGetProperty("result", out _), lines[^1].ToString());
        Assert.Equal(["scan", "verify"], lines.SkipLast(1).Select(l => l.GetProperty("progress").GetProperty("phase").GetString()));
        var result = lines[^1].GetProperty("result");
        Assert.True(result.GetProperty("importable").GetBoolean());
        Assert.Equal(0, result.GetProperty("removed").GetArrayLength());
        Assert.Equal(current, await server.Http.GetByteArrayAsync("/api/saves/download"));
        var digest = result.GetProperty("digest").GetString();
        Assert.Equal(HttpStatusCode.Conflict, (await server.Http.PostAsync($"/api/saves/partial/confirm?{query}&digest=wrong", new ByteArrayContent(old))).StatusCode);
        var confirmed = await server.Http.PostAsync($"/api/saves/partial/confirm?{query}&digest={digest}", new ByteArrayContent(old));
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(before.WorldEpoch + 1, (await server.Bootstrap()).WorldEpoch);
    }
    static Task<HttpResponseMessage> Post(HttpClient http, string path, object data) => http.PostAsync(path,
        new StringContent(JsonSerializer.Serialize(data, NetworkSession.Json), Encoding.UTF8, "application/json"));
    static async Task<EmptyCandidateRead> Candidate(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return JsonSerializer.Deserialize<EmptyCandidateRead>(await response.Content.ReadAsStringAsync(), NetworkSession.Json)!;
    }

    [Fact]
    public async Task Empty_confirmation_rejects_forged_hash_revision_epoch_and_replay_without_mutation()
    {
        await using var server = await NetworkTests.Harness.Start(canonical: true);
        var before = await server.Bootstrap();
        using var socket = await server.Connect(); await NetworkTests.Read(socket);
        var original = await server.Http.GetByteArrayAsync("/api/saves/download");
        async Task<EmptyCommitRequest> Preview()
        {
            var current = await server.Bootstrap();
            var c = await Candidate(await Post(server.Http, "/api/worlds/empty/preview",
                new EmptyPreviewRequest("HTTP fences", new(30,42,6), 1, current.WorldEpoch, current.Snapshot.Revision)));
            return new(c.Id, c.RequestHash, c.CandidateHash, current.WorldEpoch, current.Snapshot.Revision);
        }
        var commit = await Preview();
        Assert.Equal(HttpStatusCode.Conflict, (await Post(server.Http, "/api/worlds/empty/commit", commit with { CandidateHash = new string('0',64) })).StatusCode);
        Assert.Equal(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        await NetworkTests.Send(socket, new CommandMessage("step-fence", before.WorldEpoch, new StepCommand()));
        await NetworkTests.Until(socket, m => m is AcceptedMessage);
        var stepped = await server.Http.GetByteArrayAsync("/api/saves/download");
        Assert.Equal(HttpStatusCode.Conflict, (await Post(server.Http, "/api/worlds/empty/commit", commit)).StatusCode);
        Assert.Equal(stepped, await server.Http.GetByteArrayAsync("/api/saves/download"));
        commit = await Preview();
        Assert.True((await server.Http.PostAsync($"/api/saves/upload?expectedWorldEpoch={before.WorldEpoch}", new ByteArrayContent(original))).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(server.Http, "/api/worlds/empty/commit", commit)).StatusCode);
        Assert.Equal(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        commit = await Preview();
        Assert.True((await Post(server.Http, "/api/worlds/empty/commit", commit)).IsSuccessStatusCode);
        var committed = await server.Http.GetByteArrayAsync("/api/saves/download");
        Assert.Equal(HttpStatusCode.Conflict, (await Post(server.Http, "/api/worlds/empty/commit", commit)).StatusCode);
        Assert.Equal(committed, await server.Http.GetByteArrayAsync("/api/saves/download"));
    }

    [Fact]
    public async Task Generated_preview_rejects_invalid_fields_roles_and_stale_fences_and_confirmation_rejects_forged_hash()
    {
        var participants = new Dictionary<string,string?> {
            ["FreeTrainOnline:Participants:0:Id"]="viewer", ["FreeTrainOnline:Participants:0:Role"]="observer",
            ["FreeTrainOnline:Participants:0:Secret"]="observer-test" };
        await using var server = await NetworkTests.Harness.Start(canonical: true, participants: participants);
        var before = await server.Bootstrap(); using var socket = await server.Connect(); await NetworkTests.Read(socket);
        var original = await server.Http.GetByteArrayAsync("/api/saves/download");
        var r = WorldCreationProfile.Generated(0,"HTTP relief");
        var input = new GeneratedPreviewRequest(r.Name,new(32,32,32),4,r.Options with { StartingArea=0 },before.WorldEpoch,before.Snapshot.Revision);
        foreach (var invalid in new[] { input with { Dimensions=new(2049,32,32) },
            input with { Options=input.Options with { StartingArea=257 } },
            input with { Options=input.Options with { Coast=new(CoastKind.Sides,CoastSides.None,0) } } })
            Assert.Equal(HttpStatusCode.BadRequest,(await Post(server.Http,"/api/worlds/generated/preview",invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(server.Http,"/api/worlds/generated/preview",input with { Revision=input.Revision+1 })).StatusCode);
        var c=await Candidate(await Post(server.Http,"/api/worlds/generated/preview",input));
        var commit=new EmptyCommitRequest(c.Id,c.RequestHash,new string('0',64),before.WorldEpoch,before.Snapshot.Revision);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(server.Http,"/api/worlds/empty/commit",commit)).StatusCode);
        Assert.Equal(original,await server.Http.GetByteArrayAsync("/api/saves/download"));
        Assert.True((await server.Http.PostAsync($"/api/saves/upload?expectedWorldEpoch={before.WorldEpoch}",new ByteArrayContent(original))).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(server.Http,"/api/worlds/empty/commit",commit with { CandidateHash=c.CandidateHash })).StatusCode);
        using var observer = new HttpClient(new HttpClientHandler { CookieContainer=new() }) { BaseAddress=server.Http.BaseAddress };
        Assert.True((await Post(observer,"/api/access",new { secret="observer-test" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await Post(observer,"/api/worlds/generated/preview",input)).StatusCode);
        Assert.Equal(original,await server.Http.GetByteArrayAsync("/api/saves/download"));
    }
}
