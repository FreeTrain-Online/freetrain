using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>Loading a map stops the live city, keeps it safe on disk, and brings it back unless the load succeeds.</summary>
public sealed class WorldLoadingTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly string directory = Directory.CreateTempSubdirectory("freetrain-loading-").FullName;
    private readonly SaveStorage storage;
    public WorldLoadingTests() => storage = new(directory);
    public void Dispose() { storage.Dispose(); Directory.Delete(directory, recursive: true); }

    private NetworkSession Session(Func<long, TimeSpan, SessionHost>? host = null) => new(new(), storage, hostFactory: host, startupWorld: TestWorlds.SmallStartup());
    private static WireMessage? Next(NetworkSession session, NetworkSession.Peer peer) => session.TryReadOutput(peer, out var message) ? message : null;
    private static List<WireMessage> Drain(NetworkSession session, NetworkSession.Peer peer)
    {
        var messages = new List<WireMessage>();
        while (Next(session, peer) is { } message) messages.Add(message);
        return messages;
    }
    private static async Task<byte[]> Save(NetworkSession session) { var save = session.CaptureSave(); session.Tick(Now); return await save; }
    private static async Task<WireMessage> Send(NetworkSession session, NetworkSession.Peer peer, CommandPayload payload)
    {
        var result = session.Submit(peer, new(Guid.NewGuid().ToString("N"), session.WorldEpoch, payload), Now);
        session.Tick(Now);
        return await result;
    }

    [Fact]
    public async Task While_a_map_loads_the_city_is_stopped_saved_and_out_of_reach()
    {
        var session = Session();
        var epoch = session.WorldEpoch;
        var owner = session.Connect(Now, new("owner"), worldLoading: true)!;
        var legacy = session.Connect(Now, new("legacy", ParticipantRole.Operator))!;
        Assert.IsType<JoinMessage>(Next(session, owner));
        Assert.Equal(new WorldLoadingMessage(false), Next(session, owner));
        Assert.Equal("""{"type":"worldLoading","active":false}""", JsonSerializer.Serialize<WireMessage>(new WorldLoadingMessage(false), NetworkSession.Json));
        Assert.IsType<AcceptedMessage>(await Send(session, owner, new RunCommand()));
        for (var tick = 1; tick < 20; tick++) session.Tick(Now.AddMilliseconds(tick * 50));
        var city = await Save(session);
        var running = session.Bootstrap().Snapshot;
        Assert.False(running.Paused);
        Drain(session, owner); Drain(session, legacy);

        var work = session.BeginLoading(epoch, new("owner"), WorldLoading.Import);
        Assert.Equal([new WorldLoadingMessage(true, "owner", "import")], Drain(session, owner));
        Assert.Equal("worldLoading", Assert.Throws<InvalidOperationException>(() => session.BeginLoading(epoch, null, WorldLoading.Save)).Message);
        await session.Suspend(work);
        // The checkpoint is the city; nothing replaces it while the stand-in is in the server.
        Assert.Equal(city, storage.Read("checkpoint"));
        Assert.False(session.AutomaticCheckpointAvailable);
        await session.AutomaticCheckpoint();
        await session.FinalCheckpoint();
        Assert.Equal(city, storage.Read("checkpoint"));
        Assert.Equal("worldLoading", (await Assert.ThrowsAsync<InvalidOperationException>(() => session.CaptureSave())).Message);
        Assert.Equal("worldLoading", (await Assert.ThrowsAsync<InvalidOperationException>(() => session.Checkpoint("slot1"))).Message);
        Assert.Equal("worldLoading", (await Assert.ThrowsAsync<InvalidOperationException>(() => session.LoadSlot("checkpoint", epoch))).Message);
        Assert.Equal("worldLoading", Assert.Throws<InvalidOperationException>(() => session.PreviewLand(null!)).Message);
        Assert.Equal("worldLoading", Assert.IsType<RejectedMessage>(await Send(session, owner, new StepCommand())).Code);
        // No time passes and no state is published, also not on request.
        for (var tick = 20; tick < 60; tick++) session.Tick(Now.AddMilliseconds(tick * 50));
        session.Resync(owner, Now);
        Assert.Empty(Drain(session, owner));
        Assert.Empty(Drain(session, legacy));

        // A reloaded page joins the stand-in and learns what is going on.
        session.Disconnect(owner, Now);
        owner = session.Connect(Now, new("owner"), worldLoading: true)!;
        var joined = Drain(session, owner);
        Assert.Equal(16, Assert.IsType<JoinMessage>(joined[0]).Snapshot.Map.Width);
        Assert.Equal(new WorldLoadingMessage(true, "owner", "import"), Assert.Single(joined.Skip(1)));

        // Given up: the same world continues, delivered in full before the end is announced.
        await session.EndLoading(work);
        await session.EndLoading(work);
        foreach (var peer in new[] { owner, legacy })
        {
            var messages = Drain(session, peer);
            var state = Assert.IsType<SnapshotMessage>(messages[0]);
            Assert.Equal((epoch, running.Tick, running.Revision, false, 32), (state.WorldEpoch, state.Tick, state.Revision, state.Paused, state.Map.Width));
            Assert.Equal(peer == owner ? [new WorldLoadingMessage(false)] : [], messages.Skip(1));
        }
        Assert.Equal(city, await Save(session));
        for (var tick = 60; tick < 80; tick++) session.Tick(Now.AddMilliseconds(tick * 50));
        Assert.True(session.Bootstrap().Snapshot.Tick > running.Tick);
        Assert.Contains(Drain(session, legacy), message => message is DeltaMessage);
    }

    [Fact]
    public async Task A_server_that_dies_while_loading_starts_with_the_city()
    {
        var session = Session();
        var city = await Save(session);
        await session.Suspend(session.BeginLoading(session.WorldEpoch, null, WorldLoading.Import));
        // Neither the crashed session nor its shutdown wrote anything else.
        var restarted = Session();
        Assert.Null(restarted.StartupSaveError);
        Assert.Equal(city, await Save(restarted));
    }

    [Fact]
    public async Task A_successful_load_starts_one_new_epoch_for_everyone()
    {
        var session = Session();
        var epoch = session.WorldEpoch;
        var owner = session.Connect(Now, new("owner"), worldLoading: true)!;
        Drain(session, owner);
        var next = SaveCodec.Write(Terrain("Loaded", 20));
        await session.LoadSave(next, epoch, new("owner"));
        Assert.Null(session.Loading);
        Assert.Equal(epoch + 1, session.WorldEpoch);
        var messages = Drain(session, owner);
        // The start was replaced by the end before this peer was free: it hears one status, after the state.
        var state = Assert.IsType<SnapshotMessage>(messages[0]);
        Assert.Equal((epoch + 1, 20), (state.WorldEpoch, state.Map.Width));
        Assert.Equal([new WorldLoadingMessage(false)], messages.Skip(1));
        Assert.True(session.TakeCheckpointRequest());
        Assert.Equal(next, await Save(session));
    }

    [Fact]
    public async Task A_failed_load_brings_the_city_back()
    {
        var session = Session();
        var epoch = session.WorldEpoch;
        var city = await Save(session);
        var broken = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(city).Replace("\"rulesetVersion\"", "\"x\"")[..^40]);
        await Assert.ThrowsAsync<InvalidDataException>(() => session.LoadSave(broken, epoch));
        Assert.Null(session.Loading);
        Assert.Equal(epoch, session.WorldEpoch);
        Assert.Equal(city, await Save(session));
        // An import that holds the city keeps holding it, so the Owner can decide again.
        var work = session.BeginLoading(epoch, null, WorldLoading.Import);
        await session.Suspend(work);
        await Assert.ThrowsAsync<InvalidDataException>(() => session.LoadSave(broken, epoch, held: work));
        Assert.Same(work, session.Loading);
        await session.LoadSave(city, epoch, held: work);
        Assert.Null(session.Loading);
        Assert.Equal(epoch + 1, session.WorldEpoch);
    }

    [Fact]
    public async Task A_city_that_cannot_be_saved_stays_in_memory()
    {
        var session = Session();
        var epoch = session.WorldEpoch;
        var city = await Save(session);
        Directory.CreateDirectory(Path.Combine(directory, "checkpoint.json")); // Nothing can replace it.
        var work = session.BeginLoading(epoch, null, WorldLoading.Import);
        await session.Suspend(work);
        Assert.Equal(32, session.Bootstrap().Snapshot.Map.Width);
        Assert.Equal("worldLoading", (await Assert.ThrowsAsync<InvalidOperationException>(() => session.CaptureSave())).Message);
        await session.EndLoading(work);
        Assert.Equal(city, await Save(session));
        await session.LoadSave(SaveCodec.Write(Terrain("Loaded", 20)), epoch);
        Assert.Equal(20, session.Bootstrap().Snapshot.Map.Width);
    }

    [Fact]
    public async Task A_city_that_cannot_be_read_back_is_kept_in_a_file()
    {
        var available = true;
        var session = Session((epoch, _) => new(Terrain("City", 24), "operator-1",
            (ruleset, content, packs) => available ? TerrainProfiles.Resolve(ruleset, content, packs) : null, worldEpoch: epoch));
        var city = await Save(session);
        var epoch = session.WorldEpoch;
        var work = session.BeginLoading(epoch, null, WorldLoading.Import);
        await session.Suspend(work);
        available = false;
        await session.EndLoading(work);
        Assert.Null(session.Loading);
        Assert.Equal(epoch + 1, session.WorldEpoch);
        Assert.Equal(city, File.ReadAllBytes(Assert.Single(Directory.GetFiles(directory, "set-aside-*.json"))));
    }

    // A world whose saves are read through `reading`, which can fail as a full server would.
    private static Func<long, TimeSpan, SessionHost> City(Action reading) => (epoch, _) => new(Terrain("City", 24), "operator-1",
        (ruleset, content, packs) => { reading(); return TerrainProfiles.Resolve(ruleset, content, packs); }, worldEpoch: epoch);

    [Theory]
    [InlineData(2)] // The load and the first attempt to restore the city.
    [InlineData(3)] // The second attempt too.
    public async Task A_city_that_does_not_fit_in_memory_is_read_back_once_more(int failures)
    {
        var reads = 0;
        var session = Session(City(() => { if (++reads <= failures) throw new OutOfMemoryException(); }));
        var epoch = session.WorldEpoch;
        var city = await Save(session);
        await Assert.ThrowsAsync<OutOfMemoryException>(() => session.LoadSave(SaveCodec.Write(Terrain("Loaded", 20)), epoch));
        Assert.Equal(3, reads);
        Assert.Null(session.Loading);
        var kept = Directory.GetFiles(directory, "set-aside-*.json");
        if (failures == 2)
        {
            Assert.Equal(epoch, session.WorldEpoch);
            Assert.Empty(kept);
        }
        else
        {
            Assert.Equal(epoch + 1, session.WorldEpoch);
            Assert.Equal(city, File.ReadAllBytes(Assert.Single(kept)));
        }
        Assert.Equal(city, await Save(session)); // The new world of this test equals the city.
    }

    [Fact]
    public async Task A_failed_load_is_out_of_memory_before_the_city_returns()
    {
        WeakReference? loaded = null;
        var reads = 0; var released = false;
        var session = Session(City(() =>
        {
            if (++reads == 1) throw new OutOfMemoryException();
            // The stack that started this attempt can hold the save for a moment longer.
            released = SpinWait.SpinUntil(() => { GC.Collect(); return !loaded!.IsAlive; }, TimeSpan.FromSeconds(10));
        }));
        await Assert.ThrowsAsync<OutOfMemoryException>(Load);
        Assert.Equal(2, reads);
        Assert.True(released);

        [MethodImpl(MethodImplOptions.NoInlining)]
        Task Load()
        {
            var save = SaveCodec.Write(Terrain("Loaded", 20));
            loaded = new(save);
            return session.LoadSave(save, session.WorldEpoch);
        }
    }

    [Fact]
    public async Task An_upload_that_does_not_fit_in_memory_says_so()
    {
        var full = false;
        var saves = Path.Combine(directory, "server");
        await using var server = await NetworkTests.Harness.Start(saveDirectory: saves, hostFactory: City(() => { if (full) { full = false; throw new OutOfMemoryException(); } }));
        var before = await server.Bootstrap();
        foreach (var path in new[] { "validate", "upload" })
        {
            full = true;
            var response = await server.Http.PostAsync($"/api/saves/{path}?expectedWorldEpoch={before.WorldEpoch}", new ByteArrayContent(SaveCodec.Write(Terrain("Loaded", 20))));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("outOfMemory", JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
            var after = await server.Bootstrap();
            Assert.Equal((before.WorldEpoch, 24), (after.WorldEpoch, after.Snapshot.Map.Width));
        }
    }

    private static TerrainSessionState Terrain(string name, int side)
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, name, new(side, side, 8), 1);
        return new(TerrainWorld.Empty(request, TerrainProfiles.Active), TerrainProvenance.From(request));
    }
}
