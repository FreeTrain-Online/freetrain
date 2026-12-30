using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class NetworkTests
{
    private static NetworkSession ReferenceNetwork(NetworkOptions options) =>
        new(options, hostFactory: (epoch, expiry) => SessionComposition.CreateReferenceHost(epoch, expiry));

    [Fact]
    public async Task Spatial_preview_is_authenticated_read_only_and_fenced_by_world_epoch()
    {
        await using var server = await Harness.Start();
        var path = $"/api/spatial/preview?protocolVersion=20&contentVersion={ProtocolIdentity.ReferenceContent}";
        var query = new SpatialQuery(1, new(12, 25, 1), new(10, 20, 1), 8);
        Task<HttpResponseMessage> Preview(SpatialQuery q) => server.Http.PostAsync(path, new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(q, NetworkSession.Json)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Preview(query)).StatusCode);
        var before = await server.Bootstrap();
        Assert.Equal(ProtocolIdentity.Version, before.ProtocolVersion);
        Assert.Equal((HttpStatusCode)426, (await server.Http.GetAsync($"/api/bootstrap?protocolVersion=2&contentVersion={ProtocolIdentity.ReferenceContent}")).StatusCode);
        var response = await Preview(query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = JsonSerializer.Deserialize<SpatialPreviewRead>(await response.Content.ReadAsStringAsync(), NetworkSession.Json)!;
        Assert.Equal(new PositionRead(12, 22, 1), result.Position); Assert.Equal(3, result.Heading);
        Assert.Equal(HttpStatusCode.Conflict, (await Preview(query with { ExpectedWorldEpoch = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Preview(query with { Position = new(int.MaxValue, 0, 1) })).StatusCode);
        Assert.Equal(JsonSerializer.Serialize(before.Snapshot, NetworkSession.Json), JsonSerializer.Serialize((await server.Bootstrap()).Snapshot, NetworkSession.Json));
    }

    [Fact]
    public async Task Observer_can_query_spatial_geometry_without_mutation_authority()
    {
        await using var server = await Harness.Start("owner-secret", participants: new()
        {
            ["FreeTrainOnline:Participants:0:Id"] = "viewer",
            ["FreeTrainOnline:Participants:0:Role"] = "observer",
            ["FreeTrainOnline:Participants:0:Secret"] = "viewer-secret"
        });
        Assert.Equal(HttpStatusCode.NoContent, (await server.Http.PostAsJsonAsync("/api/access", new { secret = "viewer-secret" })).StatusCode);
        var before = await server.Bootstrap();
        Assert.Equal("observer", before.Role);
        var query = new SpatialQuery(1, new(10, 20, 1), null, 0);
        var response = await server.Http.PostAsync($"/api/spatial/preview?protocolVersion=20&contentVersion={ProtocolIdentity.ReferenceContent}", new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(query, NetworkSession.Json)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before.Snapshot.Revision, (await server.Bootstrap()).Snapshot.Revision);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("127.0.0.1", true)]
    public async Task Only_explicitly_trusted_proxy_can_supply_https_for_origin_and_secure_cookie(string? trustedProxy, bool trusted)
    {
        await using var server = await Harness.Start("proxy-secret", trustedProxy: trustedProxy);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/access")
        { Content = JsonContent.Create(new { secret = "proxy-secret" }) };
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("Origin", server.Http.BaseAddress!.ToString().Replace("http:", "https:").TrimEnd('/'));
        var response = await server.Http.SendAsync(request);
        Assert.Equal(trusted ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, response.StatusCode);
        if (trusted)
        {
            var cookie = response.Headers.GetValues("Set-Cookie").Single();
            Assert.Contains("secure", cookie); Assert.Contains("httponly", cookie); Assert.Contains("samesite=strict", cookie);
            using var foreign = new HttpRequestMessage(HttpMethod.Post, "/api/access")
            { Content = JsonContent.Create(new { secret = "proxy-secret" }) };
            foreign.Headers.Add("X-Forwarded-Proto", "https");
            foreign.Headers.Add("Origin", "https://foreign.example");
            Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(foreign)).StatusCode);
        }
    }
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static CommandMessage Command(string id, CommandPayload payload, long epoch = 1) => new(id, epoch, payload);
    private static async Task<WireMessage> Apply(NetworkSession session, NetworkSession.Peer peer, CommandMessage command, DateTimeOffset? now = null)
    {
        session.Touch(peer, now ?? Now);
        var task = session.Submit(peer, command, now ?? Now);
        session.Tick(now ?? Now);
        return await task;
    }
    [Fact]
    public async Task Receipts_share_pending_and_committed_outcomes_and_do_not_apply_twice()
    {
        var session = ReferenceNetwork(new());
        var peer = session.Connect(Now)!;
        var initialTick = session.Bootstrap().Snapshot.Tick;
        var command = Command("step-once", new StepCommand());
        var pending = session.Submit(peer, command, Now);
        Assert.False(pending.IsCompleted);
        Assert.Same(pending, session.Submit(peer, command, Now));
        session.Tick(Now);
        var accepted = Assert.IsType<AcceptedMessage>(await pending);
        Assert.Equal(1, accepted.Sequence);
        Assert.Equal(initialTick + 1, session.Bootstrap().Snapshot.Tick);
        Assert.Equal(accepted, await session.Submit(peer, command, Now.AddSeconds(10)));
        Assert.Equal(initialTick + 1, session.Bootstrap().Snapshot.Tick);
        Assert.Equal("requestConflict", Assert.IsType<RejectedMessage>(await session.Submit(peer, command with { Payload = new RunCommand() }, Now)).Code);
        session.Disconnect(peer, Now);
        var next = session.Connect(Now)!;
        Assert.Equal(accepted, await session.Submit(next, command, Now.AddSeconds(11)));
    }
    [Fact]
    public async Task Receipt_capacity_rejects_new_ids_without_evicting_retry_guarantees()
    {
        var session = ReferenceNetwork(new() { ReceiptCapacity = 1 });
        var peer = session.Connect(Now)!;
        await session.ReadOutput(peer);
        var command = Command("step", new StepCommand());
        var first = await Apply(session, peer, command);
        while (session.TryReadOutput(peer, out _)) { }
        Assert.Equal("retryWindowFull", Assert.IsType<RejectedMessage>(await session.Submit(peer, Command("other", new StepCommand()), Now)).Code);
        Assert.Equal(first, await session.Submit(peer, command, Now));
        // Expiry is explicit: a fresh ID becomes available after two minutes.
        Assert.IsType<AcceptedMessage>(await Apply(session, peer, Command("fresh", new StepCommand()), Now.AddMinutes(3)));
    }
    [Fact]
    public async Task Stale_epochs_and_rejected_edits_preserve_state_and_rejections_are_deduplicated()
    {
        var session = ReferenceNetwork(new()); var peer = session.Connect(Now)!;
        var initial = session.Bootstrap().Snapshot;
        var stale = Command("stale", new StepCommand(), 2);
        Assert.Equal("staleEpoch", Assert.IsType<RejectedMessage>(await Apply(session, peer, stale)).Code);
        var edit = Command("edit", new RenameStationCommand("station-1", 99, "新宿駅"));
        var rejected = await Apply(session, peer, edit);
        Assert.Equal("operationUnavailable", Assert.IsType<RejectedMessage>(rejected).Code);
        Assert.Equal(rejected, await session.Submit(peer, edit, Now));
        Assert.Equal(initial.Revision, session.Bootstrap().Snapshot.Revision);
    }
    [Fact]
    public async Task Disconnect_grace_pauses_running_game_and_idle_retention_resets_ephemeral_world()
    {
        var session = ReferenceNetwork(new()); var peer = session.Connect(Now)!;
        var initialTick = session.Bootstrap().Snapshot.Tick;
        await Apply(session, peer, Command("run", new RunCommand()), Now.AddMilliseconds(650));
        session.Disconnect(peer, Now.AddMilliseconds(700));
        session.Tick(Now.AddMilliseconds(800)); Assert.False(session.Bootstrap().Snapshot.Paused);
        session.Tick(Now.AddSeconds(2)); Assert.True(session.Bootstrap().Snapshot.Paused);
        var next = session.Connect(Now.AddSeconds(2))!;
        Assert.Null(session.Connect(Now.AddSeconds(2)));
        Assert.True(session.Bootstrap().Snapshot.Paused);
        session.Disconnect(next, Now.AddSeconds(3));
        session.Tick(Now.AddMinutes(6));
        Assert.Equal(2, session.Bootstrap().WorldEpoch);
        Assert.Equal(initialTick, session.Bootstrap().Snapshot.Tick);
        Assert.True(session.Bootstrap().Snapshot.Paused);
    }
    [Fact]
    public async Task Slow_browser_is_bounded_by_applied_credit_and_recovers_to_the_current_revision()
    {
        var session = new NetworkSession(new() { OutputCapacity = 2 }, hostFactory: (epoch, _) =>
            new SessionHost(TerrainCapacityScenario.Create(16, 16, 8), "operator-1",
                TerrainProfiles.Resolve, worldEpoch: epoch));
        var peer = session.Connect(Now, appliedRevisions: true)!;
        var join = Assert.IsType<JoinMessage>(await session.ReadOutput(peer));
        Assert.True(join.AppliedRevisions);
        Assert.Equal("synchronizing", Assert.IsType<RejectedMessage>(
            await session.Submit(peer, Command("early", new RunCommand()), Now)).Code);
        Assert.False(session.Acknowledge(peer, new(join.WorldEpoch + 1, join.Snapshot.Revision), Now));
        Assert.True(session.Acknowledge(peer, new(join.WorldEpoch, join.Snapshot.Revision), Now));

        await Apply(session, peer, Command("run", new RunCommand()));
        var first = Assert.IsType<DeltaMessage>(await session.ReadOutput(peer));
        for (var i = 1; i <= 20; i++) session.Tick(Now.AddMilliseconds(i * 100));
        var backlog = session.Backlog(peer, Now.AddSeconds(2));
        Assert.False(session.TryReadOutput(peer, out _));
        Assert.True(backlog.HasLatest);
        Assert.Equal(0, backlog.QueuedBytes);
        Assert.Equal(0, backlog.InFlightBytes);
        Assert.Equal(OutboundWire.Serialize(first).Length, backlog.AwaitingBytes);
        Assert.Equal(2000, backlog.OldestMilliseconds);
        Assert.True(session.Acknowledge(peer, new(first.WorldEpoch, first.Revision), Now.AddSeconds(2)));

        var catchUp = Assert.IsType<DeltaMessage>(await session.ReadOutput(peer));
        Assert.Equal(first.Revision, catchUp.BaseRevision);
        Assert.True(catchUp.Revision > first.Revision + 1);
        Assert.Equal(session.Bootstrap().Snapshot.Revision, catchUp.Revision);
        Assert.Equal(session.Bootstrap().Snapshot.Tick, catchUp.Tick);

        session.Tick(Now.AddSeconds(7));
        Assert.True(peer.Stop.IsCancellationRequested);
        Assert.Equal(0, session.Backlog(peer, Now.AddSeconds(7)).AwaitingBytes);
        var recovered = session.Connect(Now.AddSeconds(7), appliedRevisions: true)!;
        var current = Assert.IsType<JoinMessage>(await session.ReadOutput(recovered));
        Assert.Equal(session.Bootstrap().Snapshot.Revision, current.Snapshot.Revision);
        Assert.True(session.Acknowledge(recovered, new(current.WorldEpoch, current.Snapshot.Revision), Now.AddSeconds(7)));
        Assert.False(session.TryReadOutput(recovered, out _));
    }
    [Fact]
    public async Task Receipts_are_ordered_across_coalescing_and_one_resync_preserves_retries()
    {
        var session = ReferenceNetwork(new() { OutputCapacity = 2 });
        var peer = session.Connect(Now, appliedRevisions: true)!;
        var join = Assert.IsType<JoinMessage>(await session.ReadOutput(peer));
        Assert.True(session.Acknowledge(peer, new(join.WorldEpoch, join.Snapshot.Revision), Now));
        var step = Command("step-1", new StepCommand());
        var accepted = Assert.IsType<AcceptedMessage>(await Apply(session, peer, step));
        session.Reply(peer, accepted, Now);
        var first = Assert.IsType<DeltaMessage>(await session.ReadOutput(peer));
        Assert.Equal(accepted.Revision, first.Revision);
        var rejected = Assert.IsType<RejectedMessage>(await Apply(session, peer, Command("stale", new StepCommand(), 99)));
        session.Reply(peer, rejected, Now);
        session.Reply(peer, await session.Submit(peer, step, Now), Now);
        Assert.Equal(2, session.Backlog(peer, Now).OrderedCount);
        Assert.False(session.TryReadOutput(peer, out _));

        session.Resync(peer, Now);
        session.Resync(peer, Now);
        var snapshot = Assert.IsType<SnapshotMessage>(await session.ReadOutput(peer));
        Assert.Equal(first.Revision, snapshot.Revision);
        Assert.Equal(join.Snapshot.Tick + 1, snapshot.Tick);
        Assert.False(session.TryReadOutput(peer, out _));
        Assert.True(session.Acknowledge(peer, new(snapshot.WorldEpoch, snapshot.Revision), Now));
        Assert.Same(accepted, await session.ReadOutput(peer));
        Assert.Same(rejected, await session.ReadOutput(peer));
        Assert.False(session.TryReadOutput(peer, out _));

        // The receiver can lose a delivered result and retry the same command.
        session.Reply(peer, await session.Submit(peer, step, Now), Now);
        Assert.Same(accepted, await session.ReadOutput(peer));
        Assert.Equal(snapshot.Tick, session.Bootstrap().Snapshot.Tick);
    }
    [Fact]
    public void Idle_socket_is_released_and_deltas_include_scalars_tracks_and_all_removals()
    {
        var session = ReferenceNetwork(new()); var peer = session.Connect(Now)!;
        session.Tick(Now.AddSeconds(16)); Assert.True(peer.Stop.IsCancellationRequested);
        var old = session.Bootstrap().Snapshot;
        var next = old with { Revision = old.Revision + 1, Tick = old.Tick + 1, Cash = 9007199254740993L, Paused = false,
            Tracks = old.Tracks.Skip(1).ToArray() };
        var delta = NetworkSession.Difference(old, next);
        Assert.Equal(old.Revision, delta.BaseRevision); Assert.False(delta.Paused);
        Assert.Equal(next.Cash, delta.Cash); Assert.Single(delta.Removed.TrackPositions);
        Assert.Empty(delta.Tracks);
    }
    [Fact]
    public async Task Publication_slots_preserve_rate_under_timer_jitter_without_catch_up_bursts()
    {
        var started = new DateTimeOffset(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
        var session = ReferenceNetwork(new()); var peer = session.Connect(started)!;
        await Apply(session, peer, Command("run", new RunCommand()), started);
        while (session.TryReadOutput(peer, out _)) { }
        var publications = 0;
        for (var index = 1; index <= 20; index++)
        {
            session.Tick(started.AddMilliseconds(index * 50 - (index % 3 == 0 ? 0 : 1)));
            while (session.TryReadOutput(peer, out var message)) if (message is DeltaMessage) publications++;
        }
        Assert.Equal(9, publications); // 100..900ms slots; first publication was at 0ms.
        session.Tick(started.AddSeconds(3));
        Assert.True(session.TryReadOutput(peer, out var afterStall)); Assert.IsType<DeltaMessage>(afterStall);
        Assert.False(session.TryReadOutput(peer, out _));
    }
    [Fact]
    public async Task Real_http_and_socket_enforce_access_versions_origins_and_exclusive_owner()
    {
        await using var server = await Harness.Start("test-operator-secret");
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Http.GetAsync(Harness.BootstrapPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Http.PostAsJsonAsync("/api/access", new { secret = "wrong" })).StatusCode);
        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/access") { Content = JsonContent.Create(new { secret = "test-operator-secret" }) };
        crossSite.Headers.Add("Origin", "https://untrusted.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(crossSite)).StatusCode);
        var login = await server.Http.PostAsJsonAsync("/api/access", new { secret = "test-operator-secret" });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie); Assert.Contains("samesite=strict", cookie);
        Assert.Equal((HttpStatusCode)426, (await server.Http.GetAsync($"/api/bootstrap?protocolVersion=99&contentVersion={ProtocolIdentity.ReferenceContent}")).StatusCode);
        // P9-04: protocol 17 clients cannot validate the Fastest rate (8) and are refused.
        Assert.Equal((HttpStatusCode)426, (await server.Http.GetAsync($"/api/bootstrap?protocolVersion=17&contentVersion={ProtocolIdentity.ReferenceContent}")).StatusCode);
        // STRETCH-ROAD-CARS: protocol 18 clients cannot validate a car accessory's colour or the car query.
        Assert.Equal((HttpStatusCode)426, (await server.Http.GetAsync($"/api/bootstrap?protocolVersion=18&contentVersion={ProtocolIdentity.ReferenceContent}")).StatusCode);
        Assert.Equal((HttpStatusCode)426, (await server.Http.GetAsync("/api/bootstrap?protocolVersion=20&contentVersion=bad")).StatusCode);
        var join = await server.Bootstrap(); Assert.Equal("operator-1", join.ParticipantId);
        using var socket = await server.Connect(); Assert.IsType<JoinMessage>(await Read(socket));
        using var competitor = new ClientWebSocket(); competitor.Options.Cookies = server.Cookies;
        await Assert.ThrowsAsync<WebSocketException>(() => competitor.ConnectAsync(server.SocketUri, CancellationToken.None));
        // A client that asks learns why it was refused, and the connected one is not disturbed.
        using var refused = new ClientWebSocket(); refused.Options.Cookies = server.Cookies;
        await refused.ConnectAsync(new Uri(server.SocketUri + "&refusalReason=true"), CancellationToken.None);
        var closed = await refused.ReceiveAsync(new ArraySegment<byte>(new byte[256]), CancellationToken.None);
        Assert.Equal(WebSocketMessageType.Close, closed.MessageType);
        Assert.Equal(4003, (int?)closed.CloseStatus); Assert.Equal("participantConnected", closed.CloseStatusDescription);
        await refused.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        Assert.Equal(WebSocketState.Open, socket.State);
        using var unauthenticated = new ClientWebSocket();
        await Assert.ThrowsAsync<WebSocketException>(() => unauthenticated.ConnectAsync(server.SocketUri, CancellationToken.None));
        using var evil = new ClientWebSocket(); evil.Options.Cookies = server.Cookies; evil.Options.SetRequestHeader("Origin", "https://untrusted.invalid");
        await Assert.ThrowsAsync<WebSocketException>(() => evil.ConnectAsync(server.SocketUri, CancellationToken.None));
    }
    [Fact]
    public async Task Real_socket_commits_before_ack_retries_and_reconnects_to_confirmed_snapshot()
    {
        await using var server = await Harness.Start(); await server.Bootstrap();
        using var socket = await server.Connect(); var join = Assert.IsType<JoinMessage>(await Read(socket));
        var step = Command("retry", new StepCommand());
        await Send(socket, step);
        var delta = Assert.IsType<DeltaMessage>(await Read(socket));
        Assert.Equal(join.Snapshot.Tick + 1, delta.Tick); Assert.Equal(join.Snapshot.Revision, delta.BaseRevision);
        var accepted = Assert.IsType<AcceptedMessage>(await Read(socket)); Assert.Equal(delta.Revision, accepted.Revision);
        await Send(socket, step); Assert.Equal(accepted, await Read(socket));
        await Send(socket, Command("stale", new StepCommand(), 99));
        Assert.Equal("staleEpoch", Assert.IsType<RejectedMessage>(await Read(socket)).Code);
        await Send(socket, Command("rate", new SetPlaybackRateCommand(2)));
        Assert.Equal(2, Assert.IsType<DeltaMessage>(await Read(socket)).PlaybackRate);
        Assert.IsType<AcceptedMessage>(await Read(socket));
        await Send(socket, new ResyncMessage()); Assert.Equal(join.Snapshot.Tick + 1, Assert.IsType<SnapshotMessage>(await Read(socket)).Tick);
        socket.Abort();
        using var recovered = await server.ConnectEventually();
        var fresh = Assert.IsType<JoinMessage>(await Read(recovered));
        Assert.Equal(2, fresh.Snapshot.PlaybackRate); Assert.Equal(join.Snapshot.Tick + 1, fresh.Snapshot.Tick);
        await Send(recovered, step); Assert.Equal(accepted, await Read(recovered));
        await Send(recovered, Command("run", new RunCommand()));
        await Until(recovered, x => x is AcceptedMessage a && a.RequestId == "run");
        await Send(recovered, Command("explicit-pause", new PauseCommand()));
        var paused = Assert.IsType<DeltaMessage>(await Until(recovered, x => x is DeltaMessage d && d.Paused));
        Assert.True(paused.Paused);
    }
    [Fact]
    public async Task Fragmented_delayed_sender_does_not_freeze_clock_or_publication()
    {
        await using var server = await Harness.Start(); await server.Bootstrap();
        using var socket = await server.Connect(); await Read(socket);
        await Send(socket, Command("run", new RunCommand()));
        var accepted = Assert.IsType<AcceptedMessage>(await Until(socket, x => x is AcceptedMessage));
        // Leave a message unfinished while the real server continues ticking and publishing.
        var data = JsonSerializer.SerializeToUtf8Bytes<WireMessage>(Command("paused-step", new StepCommand()), NetworkSession.Json);
        await socket.SendAsync(new ArraySegment<byte>(data, 0, 10), WebSocketMessageType.Text, false, CancellationToken.None);
        var update = Assert.IsType<DeltaMessage>(await Until(socket, x => x is DeltaMessage d && d.Tick >= accepted.Tick + 2));
        Assert.True(update.Tick > accepted.Tick);
        await socket.SendAsync(new ArraySegment<byte>(data, 10, data.Length - 10), WebSocketMessageType.Text, true, CancellationToken.None);
        var rejected = Assert.IsType<RejectedMessage>(await Until(socket, x => x is RejectedMessage));
        Assert.Equal("invalidInput", rejected.Code);
        await Send(socket, Command("explicit-pause", new PauseCommand()));
        Assert.IsType<DeltaMessage>(await Until(socket, x => x is DeltaMessage d && d.Paused));
    }
    [Theory]
    [InlineData("{\"type\":\"command\",\"requestId\":\"bad\",\"expectedWorldEpoch\":\"1\",\"payload\":null}")]
    [InlineData("{\"type\":\"heartbeat\",\"extra\":true}")]
    [InlineData("oversized")]
    public async Task Malformed_or_oversized_messages_close_only_the_connection(string json)
    {
        await using var server = await Harness.Start(); var initial = await server.Bootstrap();
        using var socket = await server.Connect(); await Read(socket);
        var bytes = Encoding.UTF8.GetBytes(json == "oversized" ? new string('x', 16385) : json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(async () => await Read(socket));
        using var recovered = await server.ConnectEventually();
        Assert.Equal(initial.Snapshot.Tick, Assert.IsType<JoinMessage>(await Read(recovered)).Snapshot.Tick);
    }
    [Fact]
    public async Task Incompatible_save_transfers_preserve_world_and_writing_is_available()
    {
        await using var server = await Harness.Start();
        var before = await server.Bootstrap();
        var download = await server.Http.GetAsync("/api/saves/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        foreach (var body in new[] { "{\"saveVersion\":1}", "{\"saveVersion\":2}", "{\"saveVersion\":999}" })
        {
            var response = await server.Http.PostAsync("/api/saves/upload?expectedWorldEpoch=1", new StringContent(body));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("incompatibleSave", await response.Content.ReadAsStringAsync());
        }
        var malformed = await server.Http.PostAsync("/api/saves/upload?expectedWorldEpoch=1", new StringContent("{broken"));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Contains("invalidSave", await malformed.Content.ReadAsStringAsync());
        // The same world: a restored one may only list its rails in another order.
        var after = await server.Bootstrap();
        Assert.Equal((before.WorldEpoch, before.Snapshot.Revision, before.Snapshot.Paused), (after.WorldEpoch, after.Snapshot.Revision, after.Snapshot.Paused));
        Assert.Equal(await download.Content.ReadAsByteArrayAsync(), await server.Http.GetByteArrayAsync("/api/saves/download"));
        var status = await server.Http.GetStringAsync("/api/saves/status");
        Assert.Contains("\"savingAvailable\":true", status);
    }

    internal static Task Send(ClientWebSocket socket, WireMessage message) => socket.SendAsync(
        new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes<WireMessage>(message, NetworkSession.Json)), WebSocketMessageType.Text, true, CancellationToken.None);
    internal static async Task<WireMessage> Read(ClientWebSocket socket, CancellationToken cancellationToken = default)
    {
        var message = await ReadFrame(socket, cancellationToken);
        if (message is not StateChunkMessage first) return message;
        Assert.InRange(first.TotalBytes, 1, ProtocolIdentity.MaximumStateBytes);
        var bytes = new byte[first.TotalBytes];
        for (var index = 0; index < first.Count; index++)
        {
            var chunk = index == 0 ? first : Assert.IsType<StateChunkMessage>(await ReadFrame(socket, cancellationToken));
            Assert.Equal(index, chunk.Index); Assert.Equal(first.TransferId, chunk.TransferId);
            Assert.Equal(first.WorldEpoch, chunk.WorldEpoch); Assert.Equal(first.Revision, chunk.Revision);
            Assert.Equal(first.Sha256, chunk.Sha256); Assert.InRange(chunk.Data.Length, 1, ProtocolIdentity.StateChunkBytes);
            chunk.Data.CopyTo(bytes, index * ProtocolIdentity.StateChunkBytes);
        }
        Assert.Equal(first.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        var payload = JsonSerializer.Deserialize<StateTransferPayload>(bytes, NetworkSession.Json)!;
        if (payload.PackedTerrain is not { } packed) return payload.Message;
        var header = payload.Message is JoinMessage join ? join.Snapshot : Assert.IsType<SnapshotMessage>(payload.Message);
        var terrain = packed.Restore(header.Map, FreeTrain.Online.Content.TerrainProfiles.Bundled,
            new FreeTrain.Online.Simulation.Clock().Capture(), header.Paused,
            new FreeTrain.Online.Simulation.RandomStreams(FreeTrain.Online.Simulation.RandomStreams.ReferenceSeed).Capture(), header.Revision);
        var snapshot = header with { Entities = [..TerrainWire.Entities(terrain.World.Spatial), ..header.Entities ?? []], Terrain = TerrainWire.Read(terrain) };
        return payload.Message is JoinMessage j ? j with { Snapshot = snapshot } : snapshot;
    }
    private static async Task<WireMessage> ReadFrame(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        using var timeout = cancellationToken.CanBeCanceled ? null : new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var receiveToken = timeout?.Token ?? cancellationToken;
        using var output = new MemoryStream(); var buffer = new byte[4096]; WebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(buffer, receiveToken);
            if (frame.MessageType == WebSocketMessageType.Close) throw new InvalidDataException("Closed");
            output.Write(buffer, 0, frame.Count);
        } while (!frame.EndOfMessage);
        return JsonSerializer.Deserialize<WireMessage>(output.ToArray(), NetworkSession.Json)!;
    }
    internal static async Task<WireMessage> Until(ClientWebSocket socket, Func<WireMessage, bool> predicate,
        CancellationToken cancellationToken = default)
    {
        for (var count = 0; count < 40; count++) { var message = await Read(socket, cancellationToken); if (predicate(message)) return message; }
        throw new InvalidOperationException("Expected message not received");
    }
    internal sealed class Harness(WebApplication app, HttpClient http, CookieContainer cookies) : IAsyncDisposable
    {
        private static string CanonicalVersions => ProtocolIdentity.ReferenceContent + "&contentVersion=" + FreeTrain.Online.Simulation.TerrainProfile.ContentVersion + "&contentVersion=" + ProtocolIdentity.MixedContent;
        public static string BootstrapPath => "/api/bootstrap?protocolVersion=20&contentVersion=" + CanonicalVersions;
        public HttpClient Http => http;
        public CookieContainer Cookies => cookies;
        public Uri SocketUri => new(new Uri(http.BaseAddress!.ToString().Replace("http:", "ws:")), "/api/session?protocolVersion=20&contentVersion=" + CanonicalVersions);
        public static async Task<Harness> Start(string? secret = null, string? saveDirectory = null, string? trustedProxy = null, Dictionary<string, string?>? participants = null, bool canonical = false, bool referenceFixture = false, WorldLimits? limits = null, LegacyImportOptions? imports = null, Func<long, TimeSpan, SessionHost>? hostFactory = null)
        {
            var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["FreeTrainOnline:OperatorSecret"] = secret, ["FreeTrainOnline:TrustedProxy"] = trustedProxy });
            if (participants != null) builder.Configuration.AddInMemoryCollection(participants);
            if (saveDirectory != null) builder.Services.AddSingleton(_ => new SaveStorage(saveDirectory));
            builder.Services.AddSingleton(new NetworkOptions()); builder.Services.AddSingleton<NetworkSession>(services => new(new NetworkOptions(), services.GetService<SaveStorage>(),
                hostFactory: hostFactory ?? (referenceFixture || !canonical ? (epoch,expiry) => SessionComposition.CreateReferenceHost(epoch,expiry) : null),
                startupWorld: TestWorlds.SmallStartup(), limits: limits)); builder.Services.AddHostedService<SessionDriver>();
            if (imports != null) builder.Services.AddLegacyImports(imports, saveDirectory ?? Path.GetTempPath(), [], null);
            builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = SaveCodec.MaximumBytes);
            var app = builder.Build(); app.UseDeployment(); app.MapNetwork(); await app.StartAsync();
            var cookies = new CookieContainer();
            return new(app, new(new HttpClientHandler { CookieContainer = cookies }) { BaseAddress = new(app.Urls.Single()) }, cookies);
        }
        public async Task<JoinMessage> Bootstrap()
        {
            var response = JsonSerializer.Deserialize<WireMessage>(await http.GetStringAsync(BootstrapPath), NetworkSession.Json);
            if (response is JoinMessage join) return join;
            var offer = Assert.IsType<SessionOfferMessage>(response);
            // Large terrain is offered as metadata over HTTP; use the coherent
            // server read here. Socket tests separately reassemble its chunks.
            return app.Services.GetRequiredService<NetworkSession>().Bootstrap(new(offer.ParticipantId,
                Enum.Parse<FreeTrain.Online.Session.ParticipantRole>(offer.Role, ignoreCase: true)));
        }
        public async Task<ClientWebSocket> Connect(CookieContainer? participantCookies = null)
        {
            var socket = new ClientWebSocket(); socket.Options.Cookies = participantCookies ?? cookies;
            try { await socket.ConnectAsync(SocketUri, CancellationToken.None); return socket; } catch { socket.Dispose(); throw; }
        }
        public async Task<ClientWebSocket> ConnectEventually(CookieContainer? participantCookies = null)
        {
            for (var count = 0; count < 50; count++) { try { return await Connect(participantCookies); } catch (WebSocketException) { await Task.Delay(20); } }
            throw new InvalidOperationException("Lease never released");
        }
        public async ValueTask DisposeAsync() { http.Dispose(); await app.StopAsync(); await app.DisposeAsync(); }
    }
}
