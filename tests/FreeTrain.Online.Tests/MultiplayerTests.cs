using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using Xunit;
using static NetworkTests;

public class MultiplayerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
    private static NetworkSession ReferenceNetwork(NetworkOptions options) =>
        new(options, hostFactory: (epoch, expiry) => SessionComposition.CreateReferenceHost(epoch, expiry));
    private static CommandMessage Command(string id, CommandPayload payload, long epoch = 1) => new(id, epoch, payload);
    private static async Task<WireMessage> Apply(NetworkSession session, NetworkSession.Peer peer, CommandMessage command, DateTimeOffset? now = null)
    {
        var task = session.Submit(peer, command, now ?? Now); session.Tick(now ?? Now); return await task;
    }
    private static void Drain(NetworkSession session, NetworkSession.Peer peer) { while (session.TryReadOutput(peer, out _)) { } }
    private static string Json(object value) => JsonSerializer.Serialize(value, NetworkSession.Json);

    [Fact]
    public void Presence_is_opt_in_follows_the_join_and_coalesces_roster_changes()
    {
        var session = ReferenceNetwork(new());
        var legacy = session.Connect(Now, new("legacy", ParticipantRole.Operator))!;
        var owner = session.Connect(Now, new("owner"), presence: true)!;
        Assert.IsType<JoinMessage>(Assert.IsAssignableFrom<WireMessage>(Next(owner)));
        Assert.Equal(["owner:owner", "legacy:operator"], Roster(Next(owner)));
        Assert.Null(Next(owner));
        // Two changes before the owner reads its output produce one current list.
        var viewer = session.Connect(Now, new("viewer", ParticipantRole.Observer), presence: true)!;
        var helper = session.Connect(Now, new("helper", ParticipantRole.Operator))!;
        Assert.Equal(["owner:owner", "helper:operator", "legacy:operator", "viewer:observer"], Roster(Next(owner)));
        Assert.Null(Next(owner));
        session.Disconnect(helper, Now);
        Assert.Equal(["owner:owner", "legacy:operator", "viewer:observer"], Roster(Next(owner)));
        // The joining peer hears the roster only after its own join.
        Assert.IsType<JoinMessage>(Next(viewer));
        Assert.Equal(["owner:owner", "legacy:operator", "viewer:observer"], Roster(Next(viewer)));
        // A peer that did not opt in never receives presence.
        Assert.IsType<JoinMessage>(Next(legacy));
        Assert.Null(Next(legacy));

        WireMessage? Next(NetworkSession.Peer peer) => session.TryReadOutput(peer, out var message) ? message : null;
        static string[] Roster(WireMessage? message) =>
            Assert.IsType<PresenceMessage>(message).Participants.Select(p => $"{p.ParticipantId}:{p.Role}").ToArray();
    }

    [Fact]
    public void Checkpoint_status_is_opt_in_follows_the_join_and_reports_only_changes()
    {
        var session = ReferenceNetwork(new());
        var legacy = session.Connect(Now, new("legacy", ParticipantRole.Operator))!;
        var owner = session.Connect(Now, new("owner"), checkpointStatus: true)!;
        Assert.IsType<JoinMessage>(Next(owner));
        Assert.Null(Assert.IsType<CheckpointStatusMessage>(Next(owner)).Error);
        Assert.Equal("""{"type":"checkpointStatus"}""", Json((WireMessage)new CheckpointStatusMessage()));
        Assert.Null(Next(owner));
        Assert.Equal("saveTooLarge", NetworkSession.CheckpointErrorCode(new InvalidDataException("saveTooLarge")));
        Assert.Equal("checkpointFailed", NetworkSession.CheckpointErrorCode(new IOException("disk full")));
        // A repeated failure is not news; a different one and the recovery are.
        session.ReportCheckpoint("saveTooLarge");
        session.ReportCheckpoint("saveTooLarge");
        Assert.Equal("saveTooLarge", Assert.IsType<CheckpointStatusMessage>(Next(owner)).Error);
        Assert.Null(Next(owner));
        Assert.Equal("saveTooLarge", session.CheckpointError);
        // A peer joining while checkpoints fail hears the current failure after its join.
        var viewer = session.Connect(Now, new("viewer", ParticipantRole.Observer), checkpointStatus: true)!;
        Assert.IsType<JoinMessage>(Next(viewer));
        Assert.Equal("saveTooLarge", Assert.IsType<CheckpointStatusMessage>(Next(viewer)).Error);
        session.ReportCheckpoint(null);
        Assert.Null(Assert.IsType<CheckpointStatusMessage>(Next(owner)).Error);
        Assert.Null(Assert.IsType<CheckpointStatusMessage>(Next(viewer)).Error);
        // A peer that did not opt in never receives it.
        Assert.IsType<JoinMessage>(Next(legacy));
        Assert.Null(Next(legacy));

        WireMessage? Next(NetworkSession.Peer peer) => session.TryReadOutput(peer, out var message) ? message : null;
    }

    [Fact]
    public void Revocable_credentials_bind_identity_role_and_server_incarnation()
    {
        var session = ReferenceNetwork(new());
        var participant = new ParticipantContext("viewer", ParticipantRole.Observer);
        var credential = Assert.IsType<string>(session.IssueAccess(participant, Now));
        Assert.Equal(participant, session.ResolveAccess(credential, Now));
        Assert.Null(ReferenceNetwork(new()).ResolveAccess(credential, Now));
        var changed = (credential[0] == 'A' ? "B" : "A") + credential[1..];
        Assert.Null(session.ResolveAccess(changed, Now));
        var otherLogin = Assert.IsType<string>(session.IssueAccess(participant, Now));
        Assert.NotEqual(credential, otherLogin);
        session.RevokeAccess(credential, Now);
        Assert.Null(session.ResolveAccess(credential, Now));
        Assert.Equal(participant, session.ResolveAccess(otherLogin, Now));
        Assert.Null(session.ResolveAccess(otherLogin, Now.AddHours(8)));
    }

    [Fact]
    public void Credential_registry_is_bounded_and_reuses_revoked_and_expired_capacity()
    {
        var session = ReferenceNetwork(new());
        var first = Assert.IsType<string>(session.IssueAccess(new("viewer", ParticipantRole.Observer), Now));
        for (var i = 1; i < NetworkSession.MaximumAccessCredentials; i++)
            Assert.NotNull(session.IssueAccess(new("viewer", ParticipantRole.Observer), Now));
        Assert.Null(session.IssueAccess(new("extra"), Now));
        session.RevokeAccess(first, Now);
        Assert.NotNull(session.IssueAccess(new("replacement"), Now));
        Assert.NotNull(session.IssueAccess(new("after-expiry"), Now.AddHours(8)));
    }

    [Fact]
    public async Task Revoking_a_login_disconnects_only_its_peer_and_fences_queued_commands()
    {
        var session = ReferenceNetwork(new());
        var firstCredential = Assert.IsType<string>(session.IssueAccess(new("a"), Now));
        var otherCredential = Assert.IsType<string>(session.IssueAccess(new("b"), Now));
        var a = session.Connect(Now, new("a"), firstCredential)!;
        var b = session.Connect(Now, new("b"), otherCredential)!;
        var pending = session.Submit(a, Command("queued", new StepCommand()), Now);
        session.RevokeAccess(firstCredential, Now);
        session.Tick(Now);
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await pending).Code);
        Assert.True(a.Stop.IsCancellationRequested); Assert.False(b.Stop.IsCancellationRequested);
        Assert.Null(session.Connect(Now, new("a"), firstCredential));
        Assert.NotNull(session.ResolveAccess(otherCredential, Now));
    }

    [Fact]
    public void Concurrent_peer_limit_is_bounded_and_disconnected_capacity_can_be_reused()
    {
        var session = ReferenceNetwork(new() { MaximumPeers = 2 });
        var first = session.Connect(Now, new("first"))!;
        var second = session.Connect(Now, new("second"))!;
        Assert.Null(session.Connect(out var refusal, Now, new("third")));
        Assert.Equal(ConnectRefusal.SessionFull, refusal);
        // A full session still tells a connected participant the more useful reason.
        Assert.Null(session.Connect(out refusal, Now, new("first")));
        Assert.Equal(ConnectRefusal.ParticipantConnected, refusal);
        Assert.Null(session.Connect(out refusal, Now, new("first"), new string('A', 64)));
        Assert.Null(refusal);
        session.Disconnect(first, Now);
        Assert.NotNull(session.Connect(Now, new("third")));
        Assert.False(second.Stop.IsCancellationRequested);
    }

    [Fact]
    public async Task Concurrent_edits_are_ordered_and_receipts_are_scoped_to_participant()
    {
        var session = ReferenceNetwork(new());
        var alice = session.Connect(Now, new("alice", ParticipantRole.Owner))!;
        var bob = session.Connect(Now, new("bob", ParticipantRole.Operator))!;
        var observer = session.Connect(Now, new("viewer", ParticipantRole.Observer))!;
        var a = Command("same-id", new StepCommand());
        var b = Command("same-id", new StepCommand());
        Task<WireMessage> first = null!, second = null!;
        await Task.WhenAll(Task.Run(() => { first = session.Submit(alice, a, Now); }), Task.Run(() => { second = session.Submit(bob, b, Now); }));
        session.Tick(Now);
        var results = await Task.WhenAll(first, second);
        Assert.All(results, r => Assert.IsType<AcceptedMessage>(r));
        Assert.Equal(results[0], await session.Submit(alice, a, Now));
        Assert.Equal(results[1], await session.Submit(bob, b, Now));
        Assert.Equal("requestConflict", Assert.IsType<RejectedMessage>(await session.Submit(alice, a with { Payload = new RunCommand() }, Now)).Code);
        var before = Json(session.Bootstrap().Snapshot);
        foreach (var payload in new CommandPayload[] { new StepCommand(), new RunCommand(), new PauseCommand() })
            Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await session.Submit(observer, Command(Guid.NewGuid().ToString(), payload), Now)).Code);
        Assert.Equal(before, Json(session.Bootstrap().Snapshot));
    }

    [Fact]
    public async Task Disconnect_fences_queued_commands_reconnects_identity_and_preserves_other_operators_time()
    {
        var session = ReferenceNetwork(new()); var a = session.Connect(Now, new("a"))!; var b = session.Connect(Now, new("b"))!;
        await Apply(session, b, Command("run", new RunCommand()));
        var pending = session.Submit(a, Command("orphan", new PauseCommand()), Now);
        session.Disconnect(a, Now);
        var recovered = session.Connect(Now, new("a"))!;
        session.Tick(Now.AddSeconds(2));
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await pending).Code);
        Assert.False(session.Bootstrap().Snapshot.Paused); Assert.False(b.Stop.IsCancellationRequested);
        session.ResetInput(b); session.Tick(Now.AddSeconds(2.1)); Assert.False(session.Bootstrap().Snapshot.Paused);
        session.Disconnect(recovered, Now.AddSeconds(2.2)); session.Disconnect(b, Now.AddSeconds(2.2));
        session.Tick(Now.AddSeconds(3.3)); Assert.True(session.Bootstrap().Snapshot.Paused);
    }

    [Fact]
    public async Task Slow_observer_is_disconnected_without_interrupting_healthy_operator()
    {
        var session = ReferenceNetwork(new() { OutputCapacity = 2 });
        var active = session.Connect(Now, new("driver"))!; var slow = session.Connect(Now, new("viewer", ParticipantRole.Observer))!;
        var initialTick = session.Bootstrap().Snapshot.Tick;
        Drain(session, active);
        var join = session.TryBeginOutput(slow)!;
        var greeting = Assert.IsType<JoinMessage>(session.PrepareOutput(join));
        Assert.True(session.RecordOutput(slow, join, greeting, 0));
        session.CompleteOutput(slow, join, Now);
        await Apply(session, active, Command("run", new RunCommand()));
        var stalled = session.TryBeginOutput(slow)!;
        var delta = Assert.IsType<DeltaMessage>(session.PrepareOutput(stalled));
        Assert.True(session.RecordOutput(slow, stalled, delta, OutboundWire.Serialize(delta).Length));
        var healthyPublications = 0;
        for (var step = 0; step <= 50; step++)
        {
            var now = Now.AddMilliseconds(step * 100);
            session.Tick(now);
            if (session.TryReadOutput(active, out var packet) && packet is DeltaMessage) healthyPublications++;
        }
        Assert.True(slow.Stop.IsCancellationRequested);
        Assert.False(active.Stop.IsCancellationRequested);
        Assert.True(healthyPublications >= 45);
        Assert.False(session.Bootstrap().Snapshot.Paused);
        Assert.True(session.Bootstrap().Snapshot.Tick >= initialTick + 90);
    }

    [Fact]
    public async Task Incompatible_save_preserves_epoch_and_other_participants_work()
    {
        var session = ReferenceNetwork(new()); var a = session.Connect(Now, new("a"))!; var b = session.Connect(Now, new("b"))!;
        Drain(session, a); Drain(session, b);
        var before = session.Bootstrap().Snapshot;
        var load = session.LoadSave(System.Text.Encoding.UTF8.GetBytes("{\"saveVersion\":1}"), 1);
        session.Tick(Now);
        Assert.Equal("incompatibleSave", (await Assert.ThrowsAsync<InvalidDataException>(() => load)).Message);
        var after = session.Bootstrap().Snapshot;
        Assert.Equal(before.WorldEpoch, after.WorldEpoch);
        Assert.Equal(before.Revision, after.Revision);
        var step = session.Submit(b, Command("still-current", new StepCommand()), Now);
        session.Tick(Now); Assert.IsType<AcceptedMessage>(await step);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("owner-key")]
    public async Task Real_leave_revokes_cookie_and_socket_and_allows_sign_in_again(string? secret)
    {
        await using var server = await Harness.Start(secret);
        if (secret != null) await server.Http.PostAsJsonAsync("/api/access", new { secret });
        var initial = await server.Bootstrap();
        var credential = server.Cookies.GetCookies(new Uri(server.Http.BaseAddress!, "/api")).Single(c => c.Name == "freetrain-online.operator").Value;
        using var socket = await server.Connect(); await Read(socket);
        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/leave");
        crossSite.Headers.Add("Origin", "https://untrusted.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(crossSite)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Http.GetAsync(Harness.BootstrapPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await server.Http.PostAsync("/api/leave", null)).StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(async () => await Until(socket, _ => false));
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Http.GetAsync(Harness.BootstrapPath)).StatusCode);
        using var oldCookies = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = server.Http.BaseAddress };
        oldCookies.DefaultRequestHeaders.Add("Cookie", "freetrain-online.operator=" + credential);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldCookies.GetAsync(Harness.BootstrapPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldCookies.GetAsync("/api/saves/download")).StatusCode);
        using var replay = new ClientWebSocket(); replay.Options.SetRequestHeader("Cookie", "freetrain-online.operator=" + credential);
        await Assert.ThrowsAsync<WebSocketException>(() => replay.ConnectAsync(server.SocketUri, CancellationToken.None));
        // Repeated leave is safe even when the credential was already revoked.
        Assert.Equal(HttpStatusCode.NoContent, (await server.Http.PostAsync("/api/leave", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await server.Http.PostAsJsonAsync("/api/access", new { secret = secret ?? "" })).StatusCode);
        var after = await server.Bootstrap();
        Assert.Equal(initial.WorldEpoch, after.WorldEpoch); Assert.Equal(initial.Snapshot.Tick, after.Snapshot.Tick);
        var fresh = server.Cookies.GetCookies(new Uri(server.Http.BaseAddress!, "/api")).Single(c => c.Name == "freetrain-online.operator").Value;
        Assert.NotEqual(credential, fresh);
        using var rejoined = await server.ConnectEventually();
        Assert.IsType<JoinMessage>(await Read(rejoined));
    }

    [Fact]
    public async Task Real_clients_share_world_with_server_assigned_roles_receipts_and_reconnect_identity()
    {
        var settings = new Dictionary<string, string?> {
            ["FreeTrainOnline:Participants:0:Id"] = "builder", ["FreeTrainOnline:Participants:0:Role"] = "operator", ["FreeTrainOnline:Participants:0:Secret"] = "builder-key",
            ["FreeTrainOnline:Participants:1:Id"] = "viewer", ["FreeTrainOnline:Participants:1:Role"] = "observer", ["FreeTrainOnline:Participants:1:Secret"] = "viewer-key"
        };
        await using var server = await Harness.Start("owner-key", participants: settings);
        await server.Http.PostAsJsonAsync("/api/access", new { secret = "owner-key" });
        using var owner = await server.Connect(); var join = Assert.IsType<JoinMessage>(await Read(owner)); Assert.Equal("owner", join.Role);
        var builderCookies = new CookieContainer(); var viewerCookies = new CookieContainer();
        using var builder = new HttpClient(new HttpClientHandler { CookieContainer = builderCookies }) { BaseAddress = server.Http.BaseAddress };
        using var viewer = new HttpClient(new HttpClientHandler { CookieContainer = viewerCookies }) { BaseAddress = server.Http.BaseAddress };
        Assert.Equal(HttpStatusCode.NoContent, (await builder.PostAsJsonAsync("/api/access", new { secret = "builder-key" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.PostAsJsonAsync("/api/access", new { secret = "viewer-key" })).StatusCode);
        using var operatorSocket = new ClientWebSocket(); operatorSocket.Options.Cookies = builderCookies; await operatorSocket.ConnectAsync(server.SocketUri, CancellationToken.None);
        using var observerSocket = new ClientWebSocket(); observerSocket.Options.Cookies = viewerCookies; await observerSocket.ConnectAsync(server.SocketUri, CancellationToken.None);
        var operatorJoin = Assert.IsType<JoinMessage>(await Read(operatorSocket)); Assert.Equal("operator", operatorJoin.Role); Assert.Equal("builder", operatorJoin.ParticipantId);
        Assert.Equal("observer", Assert.IsType<JoinMessage>(await Read(observerSocket)).Role);
        Assert.Equal(Json(join.Snapshot), Json(operatorJoin.Snapshot));
        foreach (var http in new[] { builder, viewer })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync("/api/saves/upload?expectedWorldEpoch=1", new StringContent("{}"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/saves/slot1/download")).StatusCode);
        }
        await Send(observerSocket, Command("shared", new StepCommand()));
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Until(observerSocket, m => m is RejectedMessage)).Code);
        await Send(operatorSocket, Command("shared", new StepCommand()));
        var accepted = Assert.IsType<AcceptedMessage>(await Until(operatorSocket, m => m is AcceptedMessage));
        foreach (var socket in new[] { owner, observerSocket })
            Assert.Equal(join.Snapshot.Tick + 1, Assert.IsType<DeltaMessage>(await Until(socket, m => m is DeltaMessage d && d.Tick == join.Snapshot.Tick + 1)).Tick);
        operatorSocket.Abort();
        using var recovered = await server.ConnectEventually(builderCookies);
        var fresh = Assert.IsType<JoinMessage>(await Read(recovered)); Assert.Equal(operatorJoin.ParticipantId, fresh.ParticipantId); Assert.Equal(join.Snapshot.Tick + 1, fresh.Snapshot.Tick);
        await Send(recovered, Command("shared", new StepCommand()));
        Assert.Equal(accepted, await Until(recovered, m => m is AcceptedMessage));
    }
}
