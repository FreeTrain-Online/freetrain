using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FreeTrain.Online.Tests;

// STRETCH-OG-SAVES OG-2: staged legacy imports (doc/developer/save-content-compatibility.md).
[Collection("World creation")]
public sealed class LegacyImportJobTests : IDisposable
{
    private const string Jobs = "/api/saves/legacy/jobs";
    private readonly string staging = Directory.CreateTempSubdirectory("freetrain-imports-").FullName;
    public void Dispose() => Directory.Delete(staging, recursive: true);

    private static byte[] Sample(string name = "exav-2.1.1.12.ftgd")
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return File.ReadAllBytes(Path.Combine(dir.FullName, "tests/fixtures/legacy-samples", name));
        throw new InvalidOperationException("repository root not found");
    }

    private static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
    private LegacyImportOptions Options(string runner = LegacyImportOptions.InProcess) => new() { Directory = staging, Runner = runner };
    private Task<NetworkTests.Harness> Server(LegacyImportOptions? options = null, Dictionary<string, string?>? participants = null) =>
        NetworkTests.Harness.Start(canonical: true, imports: options ?? Options(), participants: participants);

    private static async Task<JsonElement> Read(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }
    private static async Task<string?> Code(HttpResponseMessage response, HttpStatusCode expected) =>
        (await Read(response, expected)).GetProperty("code").GetString();

    private static Task<HttpResponseMessage> Create(HttpClient http, long size, long epoch, string name = "sample.ftgd", string locale = "en") =>
        http.PostAsJsonAsync(Jobs, new { fileName = name, sizeBytes = size, locale, expectedWorldEpoch = epoch.ToString() });

    private static async Task<string> Upload(HttpClient http, byte[] data, long epoch, string name = "sample.ftgd", string locale = "en")
    {
        var job = await Read(await Create(http, data.Length, epoch, name, locale), HttpStatusCode.Created);
        var upload = job.GetProperty("upload");
        Assert.Equal("put", upload.GetProperty("strategy").GetString());
        var stored = await Read(await http.PutAsync(upload.GetProperty("url").GetString(), new ByteArrayContent(data)), HttpStatusCode.OK);
        Assert.Equal(Sha256(data), stored.GetProperty("sha256").GetString());
        return $"{Jobs}/{job.GetProperty("jobId").GetString()}";
    }

    private static async Task<List<JsonElement>> Events(HttpClient http, string job) =>
        (await http.GetStringAsync(job + "/events")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();

    [Theory]
    [InlineData(LegacyImportOptions.InProcess)]
    [InlineData(LegacyImportOptions.Subprocess)]
    public async Task UploadStartWatchAndConfirmReplacesTheWorldOnce(string runner)
    {
        await using var server = await Server(Options(runner));
        var before = await server.Bootstrap();
        var original = await server.Http.GetByteArrayAsync("/api/saves/download");
        var data = Sample();
        var job = await Upload(server.Http, data, before.WorldEpoch);
        Assert.Equal("uploaded", (await Read(await server.Http.GetAsync(job), HttpStatusCode.OK)).GetProperty("state").GetString());
        Assert.Equal("staleCandidate", await Code(await server.Http.PostAsJsonAsync(job + "/start", new { sha256 = new string('0', 64) }), HttpStatusCode.Conflict));
        await Read(await server.Http.PostAsJsonAsync(job + "/start", new { sha256 = Sha256(data) }), HttpStatusCode.Accepted);

        var lines = await Events(server.Http, job);
        var phases = lines.SkipLast(1).Select(l => l.GetProperty("progress").GetProperty("phase").GetString()!).ToArray();
        // The status is polled, so short phases may be missed but never reordered.
        Assert.Equal(ImportProgress.LegacyConvert.Where(phases.Contains), phases);
        var result = lines[^1].GetProperty("result");
        Assert.Equal(Sha256(data), result.GetProperty("digest").GetString());
        Assert.True(result.GetProperty("importable").GetBoolean());
        Assert.Contains("SHA-256: " + Sha256(data), result.GetProperty("text").GetString());

        // A reloaded page finds the same result by the job ID. The live world waits in the checkpoint.
        var ready = await Read(await server.Http.GetAsync(job), HttpStatusCode.OK);
        Assert.Equal("ready", ready.GetProperty("state").GetString());
        Assert.True(JsonElement.DeepEquals(result, ready.GetProperty("result")));
        Assert.Single(await Events(server.Http, job));
        Assert.Equal("worldLoading", await Code(await server.Http.GetAsync("/api/saves/download"), HttpStatusCode.Conflict));
        Assert.Equal("worldLoading", await Code(await server.Http.PostAsync($"/api/saves/upload?expectedWorldEpoch={before.WorldEpoch}", new ByteArrayContent(original)), HttpStatusCode.Conflict));

        var digest = Sha256(data);
        Assert.Equal("staleCandidate", await Code(await server.Http.PostAsJsonAsync(job + "/confirm", new { expectedWorldEpoch = before.WorldEpoch, digest = "wrong" }), HttpStatusCode.Conflict));
        Assert.Equal("staleEpoch", await Code(await server.Http.PostAsJsonAsync(job + "/confirm", new { expectedWorldEpoch = before.WorldEpoch + 1, digest }), HttpStatusCode.Conflict));

        var confirmed = await server.Http.PostAsJsonAsync(job + "/confirm?progress=1", new { expectedWorldEpoch = before.WorldEpoch.ToString(), digest });
        var loaded = (await confirmed.Content.ReadAsStringAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement).ToArray();
        Assert.Equal(["load", "apply"], loaded.SkipLast(1).Select(l => l.GetProperty("progress").GetProperty("phase").GetString()));
        Assert.Equal("confirmed", loaded[^1].GetProperty("result").GetProperty("status").GetString());
        Assert.Equal(before.WorldEpoch + 1, (await server.Bootstrap()).WorldEpoch);
        Assert.NotEqual(original, await server.Http.GetByteArrayAsync("/api/saves/download"));
        await Read(await server.Http.GetAsync(job), HttpStatusCode.NotFound);
        Assert.Empty(Directory.GetDirectories(staging));
    }

    [Fact]
    public async Task BothRunnersAndTheOfflineCommandConvertToTheSameSave()
    {
        var data = Sample("exav-2.1.1.12-buildings.ftgt");
        var saves = new List<byte[]>();
        foreach (var runner in new[] { LegacyImportOptions.InProcess, LegacyImportOptions.Subprocess })
        {
            await using var server = await Server(Options(runner));
            var job = await Upload(server.Http, data, (await server.Bootstrap()).WorldEpoch, "city.ftgt");
            await Read(await server.Http.PostAsync(job + "/start", null), HttpStatusCode.Accepted);
            Assert.True((await Events(server.Http, job))[^1].TryGetProperty("result", out _));
            var directory = Assert.Single(Directory.GetDirectories(staging));
            Assert.False(File.Exists(Path.Combine(directory, "input.bin")));
            saves.Add(File.ReadAllBytes(Path.Combine(directory, "world.save.json")));
        }
        var input = Path.Combine(staging, "city.ftgt");
        var output = Path.Combine(staging, "city.json");
        await File.WriteAllBytesAsync(input, data);
        Assert.Equal(0, LegacyImportCommand.Run(["--import-legacy", input, "--report", Path.Combine(staging, "report.json"), "--save", output]));
        saves.Add(File.ReadAllBytes(output));
        Assert.All(saves, save => Assert.Equal(saves[0], save));
    }

    [Theory]
    [InlineData(LegacyImportOptions.InProcess)]
    [InlineData(LegacyImportOptions.Subprocess)]
    public async Task SubstitutesOnlyWhatTheJobAllows(string runner)
    {
        await using var server = await Server(Options(runner));
        var data = Sample("freetrainex-20050903.ftgt");
        async Task<JsonElement> Result(object request)
        {
            var job = await Read(await server.Http.PostAsJsonAsync(Jobs, request), HttpStatusCode.Created);
            var path = $"{Jobs}/{job.GetProperty("jobId").GetString()}";
            await Read(await server.Http.PutAsync(path + "/upload", new ByteArrayContent(data)), HttpStatusCode.OK);
            await Read(await server.Http.PostAsync(path + "/start", null), HttpStatusCode.Accepted);
            return (await Events(server.Http, path))[^1].GetProperty("result");
        }
        var epoch = (await server.Bootstrap()).WorldEpoch.ToString();
        var without = await Result(new { fileName = "a.ftgt", sizeBytes = data.Length, locale = "en", expectedWorldEpoch = epoch, substituteTrains = true });
        Assert.Empty(without.GetProperty("substituted").EnumerateArray());
        var with = await Result(new { fileName = "a.ftgt", sizeBytes = data.Length, locale = "en", expectedWorldEpoch = epoch, substituteObjects = true });
        var count = Assert.Single(with.GetProperty("substituted").EnumerateArray());
        Assert.Equal(("Station", 2), (count.GetProperty("key").GetString(), count.GetProperty("count").GetInt32()));
        Assert.Contains("Substituted objects and trains", with.GetProperty("text").GetString());
    }

    [Fact]
    public async Task ReportsUseTheLanguageOfTheJob()
    {
        await using var server = await Server();
        var job = await Upload(server.Http, Sample(), (await server.Bootstrap()).WorldEpoch, locale: "ja");
        await server.Http.PostAsync(job + "/start", null);
        Assert.Contains("読み込みレポート", (await Events(server.Http, job))[^1].GetProperty("result").GetProperty("text").GetString());
    }

    [Fact]
    public async Task UploadsAreBoundedByTheDeclaredSizeAndCanBeRepeated()
    {
        await using var server = await Server(Options() with { MaximumBytes = 1_000_000 });
        var epoch = (await server.Bootstrap()).WorldEpoch;
        Assert.Contains("\"legacyImportBytes\":1000000", await server.Http.GetStringAsync("/api/saves/status"));
        Assert.Equal("saveTooLarge", await Code(await Create(server.Http, 1_000_001, epoch), HttpStatusCode.RequestEntityTooLarge));
        Assert.Equal("staleEpoch", await Code(await Create(server.Http, 10, epoch + 1), HttpStatusCode.Conflict));
        Assert.Equal("invalidInput", await Code(await Create(server.Http, 0, epoch), HttpStatusCode.BadRequest));
        Assert.Equal("invalidInput", await Code(await server.Http.PostAsync(Jobs, new StringContent("{")), HttpStatusCode.BadRequest));

        var created = await Read(await Create(server.Http, 100, epoch), HttpStatusCode.Created);
        var job = $"{Jobs}/{created.GetProperty("jobId").GetString()}";
        Assert.Equal("invalidJobState", await Code(await server.Http.PostAsync(job + "/start", null), HttpStatusCode.Conflict));
        Assert.Equal("saveTooLarge", await Code(await server.Http.PutAsync(job + "/upload", new ByteArrayContent(new byte[101])), HttpStatusCode.RequestEntityTooLarge));
        Assert.Equal("uploadIncomplete", await Code(await server.Http.PutAsync(job + "/upload", new ByteArrayContent(new byte[99])), HttpStatusCode.BadRequest));
        // Without a Content-Length the streamed bytes decide.
        using var chunked = new HttpRequestMessage(HttpMethod.Put, job + "/upload") { Content = new StreamContent(new MemoryStream(new byte[5000])) };
        chunked.Headers.TransferEncodingChunked = true;
        Assert.Equal("saveTooLarge", await Code(await server.Http.SendAsync(chunked), HttpStatusCode.RequestEntityTooLarge));
        Assert.Equal("created", (await Read(await server.Http.GetAsync(job), HttpStatusCode.OK)).GetProperty("state").GetString());
        await Read(await server.Http.PutAsync(job + "/upload", new ByteArrayContent(new byte[100])), HttpStatusCode.OK);

        // The bytes are no save: the conversion fails, and a new job replaces the failed one.
        await server.Http.PostAsync(job + "/start", null);
        Assert.Equal("invalidSave", (await Events(server.Http, job))[^1].GetProperty("error").GetProperty("code").GetString());
        var failed = await Read(await server.Http.GetAsync(job), HttpStatusCode.OK);
        Assert.Equal("failed", failed.GetProperty("state").GetString());
        Assert.StartsWith("unsupportedWrapper", failed.GetProperty("error").GetProperty("detail").GetString());
        await Read(await Create(server.Http, 100, epoch), HttpStatusCode.Created);
        await Read(await server.Http.GetAsync(job), HttpStatusCode.NotFound);
    }

    private static byte[] Zip(params (string Name, byte[] Data)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, data) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(data);
            }
        return stream.ToArray();
    }

    [Fact]
    public async Task AZippedSaveConvertsLikeTheSaveItself()
    {
        var data = Sample();
        await using var server = await Server(Options(LegacyImportOptions.Subprocess));
        var zip = Zip(("readme.txt", [1]), ("map/", []), ("__MACOSX/map/._堀竹.FTGD", [1]), ("map/堀竹.FTGD", data));
        var job = await Upload(server.Http, zip, (await server.Bootstrap()).WorldEpoch, "city.zip");
        await Read(await server.Http.PostAsync(job + "/start", null), HttpStatusCode.Accepted);
        var result = (await Events(server.Http, job))[^1].GetProperty("result");
        Assert.Equal(Sha256(data), result.GetProperty("digest").GetString());
        var source = result.GetProperty("report").GetProperty("source");
        Assert.Equal("city.ftgd", source.GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task ArchivesWithoutExactlyOneSaveOfTheAllowedSizeAreRefused()
    {
        var store = new LocalImportStore(staging);
        async Task<(string?, string?)> Convert(byte[] input, long maximumBytes = 1 << 26)
        {
            var now = DateTimeOffset.UtcNow;
            var meta = new ImportJobMeta(Guid.CreateVersion7().ToString("N"), "a.zip", input.Length, "en", maximumBytes, 1_000_000, now, now.AddHours(1));
            await store.Create(meta);
            await store.WriteInput(meta.JobId, new MemoryStream(input), input.Length);
            await ImportJobWorker.Run(store, meta.JobId, FreeTrain.Online.Content.OptionalPluginRegistry.Empty, ex => Assert.Fail(ex.ToString()), default);
            var status = await store.ReadStatus(meta.JobId);
            Assert.Equal(ImportJobState.Failed, status!.State);
            Assert.DoesNotContain(Directory.GetFiles(store.JobDirectory(meta.JobId)), f => f.Contains("unpacked"));
            return (status.ErrorCode, status.ErrorDetail);
        }
        var data = Sample();
        Assert.Equal(("saveArchive", null), await Convert(Zip(("readme.txt", data))));
        Assert.Equal(("saveArchive", null), await Convert(Zip(("a.ftgd", data), ("b.ftgt", data))));
        Assert.Equal(("saveTooLarge", null), await Convert(Zip(("a.ftgd", data)), data.Length - 1));
        Assert.Equal("invalidSave", (await Convert(Zip(("a.json", "{}"u8.ToArray())))).Item1);
        // A broken archive.
        Assert.Equal("invalidSave", (await Convert(Zip(("a.ftgd", data))[..^30])).Item1);
        // An archive that declares less than it unpacks to is cut off there, not unpacked further.
        var zip = Zip(("a.ftgd", data));
        var directory = zip.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        BitConverter.TryWriteBytes(zip.AsSpan(directory + 24), 100);
        Assert.Equal("invalidSave", (await Convert(zip)).Item1);
    }

    [Fact]
    public async Task NoUploadExceedsTheServersSaveLimit()
    {
        await using var server = await Server();
        var epoch = (await server.Bootstrap()).WorldEpoch;
        Assert.Equal("saveTooLarge", await Code(await Create(server.Http, SaveCodec.MaximumBytes + 1L, epoch), HttpStatusCode.RequestEntityTooLarge));
        await Read(await Create(server.Http, SaveCodec.MaximumBytes, epoch), HttpStatusCode.Created);
    }

    [Fact]
    public async Task OversizedMapsFailBeforeConversion()
    {
        // No committed sample exceeds the smallest limit a server may set, so narrow the job's own.
        var store = new LocalImportStore(staging);
        var now = DateTimeOffset.UtcNow;
        var meta = new ImportJobMeta(Guid.CreateVersion7().ToString("N"), "sample.ftgd", Sample().Length, "en", 1 << 26, 100, now, now.AddHours(1));
        await store.Create(meta);
        await store.WriteInput(meta.JobId, new MemoryStream(Sample()), meta.SizeBytes);
        await ImportJobWorker.Run(store, meta.JobId, FreeTrain.Online.Content.OptionalPluginRegistry.Empty, ex => Assert.Fail(ex.ToString()), default);
        var status = await store.ReadStatus(meta.JobId);
        Assert.Equal((ImportJobState.Failed, "mapTooLarge", "map"), (status!.State, status.ErrorCode, status.Phase));
    }

    [Fact]
    public async Task OnlyAnOwnerMayUseJobs()
    {
        await using var server = await Server(participants: new()
        {
            ["FreeTrainOnline:Participants:0:Id"] = "viewer", ["FreeTrainOnline:Participants:0:Role"] = "observer", ["FreeTrainOnline:Participants:0:Secret"] = "observer-test",
        });
        var epoch = (await server.Bootstrap()).WorldEpoch;
        var job = await Upload(server.Http, Sample(), epoch);
        using var observer = new HttpClient(new HttpClientHandler { CookieContainer = new() }) { BaseAddress = server.Http.BaseAddress };
        Assert.Equal(HttpStatusCode.Unauthorized, (await observer.GetAsync(job)).StatusCode);
        Assert.True((await observer.PostAsJsonAsync("/api/access", new { secret = "observer-test" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Create(observer, 10, epoch)).StatusCode);
        foreach (var (method, path) in new[] { ("PUT", "/upload"), ("POST", "/start"), ("GET", ""), ("GET", "/events"), ("POST", "/confirm"), ("DELETE", "") })
            Assert.Equal(HttpStatusCode.Forbidden, (await observer.SendAsync(new(new HttpMethod(method), job + path))).StatusCode);
        // An ID is never a path.
        await Read(await server.Http.GetAsync($"{Jobs}/..%2F..%2Fetc"), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ scheduling

    /// <summary>Leaves the job to the test: it ends when released or cancelled.</summary>
    private sealed class HeldRunner : IImportJobRunner
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Run(string jobId, CancellationToken cancellation) { Started.TrySetResult(); return Release.Task.WaitAsync(cancellation); }
    }

    private static NetworkSession World() => new(new(), startupWorld: TestWorlds.SmallStartup());

    private async Task<(ImportJobs Jobs, LocalImportStore Store, HeldRunner Runner, string Id)> Held(NetworkSession? session = null, ParticipantContext? participant = null)
    {
        var store = new LocalImportStore(staging);
        var runner = new HeldRunner();
        var jobs = new ImportJobs(store, runner, Options(), session ?? World(), NullLogger<ImportJobs>.Instance);
        var id = (await jobs.Create("a.ftgd", 3, "en", 1000)).JobId;
        await jobs.Upload(id, _ => new MemoryStream([1, 2, 3]), default);
        await jobs.Start(id, null, participant);
        await runner.Started.Task;
        return (jobs, store, runner, id);
    }

    [Fact]
    public async Task ARunningJobBlocksOthersUntilItIsCancelled()
    {
        var (jobs, store, _, id) = await Held();
        var refused = await Assert.ThrowsAsync<ImportJobException>(() => jobs.Create("b.ftgd", 3, "en", 1000));
        Assert.Equal(("queueFull", 409, id), (refused.Message, refused.Status, refused.ActiveJobId));
        Assert.Equal("queueFull", (await Assert.ThrowsAsync<ImportJobException>(() => jobs.Start(id, null))).Message);
        Assert.True(await jobs.Delete(id));
        Assert.Empty(await store.List());
        Assert.False(await jobs.Delete(id));
        Assert.Equal("missingJob", (await Assert.ThrowsAsync<ImportJobException>(() => jobs.Start(id, null))).Message);
        await jobs.Create("b.ftgd", 3, "en", 1000);
    }

    [Fact]
    public async Task AWorkerThatStopsWithoutAnOutcomeFailsTheJob()
    {
        var (jobs, _, runner, id) = await Held();
        runner.Release.SetResult();
        ImportJobStatus status;
        while ((status = (await jobs.Find(id))!.Value.Status).State != ImportJobState.Failed) await Task.Delay(10);
        Assert.Equal("importFailed", status.ErrorCode);
    }

    [Fact]
    public async Task AWorkerWithoutEnoughMemorySaysSo()
    {
        var (jobs, _, runner, id) = await Held();
        runner.Release.SetException(new InsufficientMemoryException());
        ImportJobStatus status;
        while ((status = (await jobs.Find(id))!.Value.Status).State != ImportJobState.Failed) await Task.Delay(10);
        Assert.Equal("importOutOfMemory", status.ErrorCode);
    }

    [Fact]
    public async Task TheMemoryLimitOfTheSubprocessIsReported()
    {
        var store = new LocalImportStore(staging);
        var now = DateTimeOffset.UtcNow;
        var meta = new ImportJobMeta(Guid.CreateVersion7().ToString("N"), "sample.ftgd", Sample().Length, "en", 1 << 26, 1_000_000, now, now.AddHours(1));
        await store.Create(meta);
        await store.WriteInput(meta.JobId, new MemoryStream(Sample()), meta.SizeBytes);
        await store.WriteStatus(meta.JobId, new(ImportJobState.Queued));
        // Enough for the runtime to start, too little for the bundled content.
        var runner = new SubprocessImportRunner(store, Options(LegacyImportOptions.Subprocess) with { WorkerMemoryBytes = 24 << 20 }, [], null, NullLogger<SubprocessImportRunner>.Instance);
        try { await runner.Run(meta.JobId, default); }
        catch (InsufficientMemoryException) { return; }
        // The worker may still have had the room to report it itself.
        Assert.Equal("importOutOfMemory", (await store.ReadStatus(meta.JobId))!.ErrorCode);
    }

    [Fact]
    public async Task TheCityStopsFromTheConversionUntilTheReviewEnds()
    {
        var session = World();
        var city = await Save(session);

        // Cancelled during the conversion.
        var (jobs, store, runner, id) = await Held(session);
        Assert.Equal(WorldLoading.Import, session.Loading?.Source);
        await jobs.Delete(id);
        Assert.Null(session.Loading);
        Assert.Equal(city, await Save(session));

        // Failed.
        (jobs, _, runner, id) = await Held(session);
        runner.Release.SetResult();
        while (session.Loading != null) await Task.Delay(5);
        Assert.Equal(city, await Save(session));
        await jobs.Delete(id);

        // Declined after the report.
        (jobs, store, runner, id) = await Held(session);
        await store.WriteStatus(id, new(ImportJobState.Ready));
        runner.Release.SetResult();
        while (jobs.Working) await Task.Delay(5);
        await jobs.CheckReview(DateTimeOffset.UtcNow);
        Assert.NotNull(session.Loading);
        await jobs.Delete(id);
        Assert.Null(session.Loading);

        // Not answered: the city continues and the job stays ready.
        foreach (var (connected, minutes) in new[] { (false, 1.5), (true, 11) })
        {
            (jobs, store, runner, id) = await Held(session, new("operator-1"));
            var peer = connected ? session.Connect(DateTimeOffset.UtcNow, new("operator-1")) : null;
            await store.WriteStatus(id, new(ImportJobState.Ready));
            runner.Release.SetResult();
            while (jobs.Working) await Task.Delay(5);
            if (connected) await jobs.CheckReview(DateTimeOffset.UtcNow.AddMinutes(9));
            Assert.NotNull(session.Loading);
            await jobs.CheckReview(DateTimeOffset.UtcNow.AddMinutes(minutes));
            Assert.Null(session.Loading);
            Assert.Equal(ImportJobState.Ready, (await jobs.Find(id))!.Value.Status.State);
            Assert.Equal(city, await Save(session));
            if (peer != null) session.Disconnect(peer, DateTimeOffset.UtcNow);
            await jobs.Delete(id);
        }
    }

    private static async Task<byte[]> Save(NetworkSession session)
    {
        var save = session.CaptureSave();
        session.Tick(DateTimeOffset.UtcNow);
        return await save;
    }

    [Fact]
    public async Task CancellingASubprocessWaitsForItsEnd()
    {
        var store = new LocalImportStore(staging);
        var now = DateTimeOffset.UtcNow;
        var meta = new ImportJobMeta(Guid.CreateVersion7().ToString("N"), "sample.ftgd", Sample().Length, "en", 1 << 26, 1_000_000, now, now.AddHours(1));
        await store.Create(meta);
        await store.WriteInput(meta.JobId, new MemoryStream(Sample()), meta.SizeBytes);
        await store.WriteStatus(meta.JobId, new(ImportJobState.Queued));
        var runner = new SubprocessImportRunner(store, Options(), [], null, NullLogger<SubprocessImportRunner>.Instance);
        // Shorter than the runtime's own start, so the worker cannot have finished.
        using var cancellation = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.Run(meta.JobId, cancellation.Token));
        // Nothing is left that would write into the job again.
        await store.Delete(meta.JobId);
        await Task.Delay(500);
        Assert.Empty(Directory.GetDirectories(staging));
    }

    [Fact]
    public async Task CancellingAnUploadStopsReceivingIt()
    {
        var store = new LocalImportStore(staging);
        var jobs = new ImportJobs(store, new HeldRunner(), Options(), World(), NullLogger<ImportJobs>.Instance);
        var id = (await jobs.Create("a.ftgd", 3, "en", 1000)).JobId;
        var pipe = new System.IO.Pipelines.Pipe();
        var upload = jobs.Upload(id, _ => pipe.Reader.AsStream(), default);
        await pipe.Writer.WriteAsync(new byte[] { 1 });
        Assert.True(await jobs.Delete(id));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload);
        Assert.Empty(await store.List());
    }

    [Fact]
    public async Task OnlyReadyUnexpiredJobsSurviveARestart()
    {
        var store = new LocalImportStore(staging);
        var now = DateTimeOffset.UtcNow;
        async Task<string> Job(ImportJobState state, TimeSpan left)
        {
            var id = Guid.CreateVersion7().ToString("N");
            await store.Create(new(id, "a.ftgd", 1, "en", 1, 1, now, now + left));
            await store.WriteStatus(id, new(state));
            return id;
        }
        var ready = await Job(ImportJobState.Ready, TimeSpan.FromHours(1));
        await Job(ImportJobState.Ready, TimeSpan.FromSeconds(-1));
        await Job(ImportJobState.Running, TimeSpan.FromHours(1));
        await Job(ImportJobState.Uploaded, TimeSpan.FromHours(1));
        var damaged = await Job(ImportJobState.Ready, TimeSpan.FromHours(1));
        await File.WriteAllTextAsync(Path.Combine(staging, damaged, "meta.json"), "{");
        Directory.CreateDirectory(Path.Combine(staging, "not-a-job"));
        var jobs = new ImportJobs(store, new HeldRunner(), Options(), World(), NullLogger<ImportJobs>.Instance);
        await jobs.StartAsync(default);
        await jobs.StopAsync(default);
        Assert.Equal([ready], await store.List());
        Assert.True(Directory.Exists(Path.Combine(staging, "not-a-job")));
    }

    [Fact]
    public async Task AJobFromOtherCodeOrContentIsNotLoaded()
    {
        var store = new LocalImportStore(staging);
        var jobs = new ImportJobs(store, new HeldRunner(), Options(), World(), NullLogger<ImportJobs>.Instance);
        var id = (await jobs.Create("a.ftgd", 1, "en", 1000)).JobId;
        byte[] save = [1, 2, 3];
        async Task Stage(string build, string saveHash)
        {
            await store.WriteOutput(id, new("d", JsonSerializer.SerializeToElement(1), "", [], [], true, 3, saveHash, build, "catalog", JsonSerializer.SerializeToElement(1)), save);
            await store.WriteStatus(id, new(ImportJobState.Ready));
        }
        Task Unexpected(byte[] _, WorldLoading? __) { Assert.Fail("loaded"); return Task.CompletedTask; }
        await Stage("other", Sha256(save));
        Assert.Equal("staleCandidate", (await Assert.ThrowsAsync<ImportJobException>(() => jobs.Confirm(id, "d", "catalog", Unexpected))).Message);
        await Stage(ImportJobIdentity.ServerBuild, Sha256(save));
        Assert.Equal("staleCandidate", (await Assert.ThrowsAsync<ImportJobException>(() => jobs.Confirm(id, "d", "other", Unexpected))).Message);
        await Stage(ImportJobIdentity.ServerBuild, new string('0', 64));
        await Assert.ThrowsAsync<InvalidDataException>(() => jobs.Confirm(id, "d", "catalog", Unexpected));
        // A failed load keeps the job, so the Owner can try again.
        await Stage(ImportJobIdentity.ServerBuild, Sha256(save));
        await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.Confirm(id, "d", "catalog", (_, _) => throw new InvalidOperationException("staleEpoch")));
        byte[]? loaded = null;
        await jobs.Confirm(id, "d", "catalog", (bytes, _) => { loaded = bytes; return Task.CompletedTask; });
        Assert.Equal(save, loaded);
        Assert.Empty(await store.List());
    }
}
