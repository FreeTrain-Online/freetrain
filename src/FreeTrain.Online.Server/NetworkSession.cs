using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Session;
using FreeTrain.Online.Persistence;

namespace FreeTrain.Online.Server;

public sealed class NetworkOptions
{
    public int MaximumPeers { get; init; } = 32;
    public int OutputCapacity { get; init; } = 32;
    public int ReceiptCapacity { get; init; } = 1024;
    public TimeSpan ReceiptRetention { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan InputExpiry { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan DisconnectGrace { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan SocketIdle { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan IdleRetention { get; init; } = TimeSpan.FromMinutes(5);
    public void Validate()
    {
        if (MaximumPeers is < 2 or > 256 || OutputCapacity is < 2 or > 1024 || ReceiptCapacity is < 1 or > 65536 ||
            ReceiptRetention < TimeSpan.FromSeconds(10) || InputExpiry <= TimeSpan.Zero ||
            DisconnectGrace < TimeSpan.Zero || SocketIdle <= InputExpiry || IdleRetention <= ReceiptRetention)
            throw new InvalidOperationException("Invalid FreeTrainOnline:Network limits.");
    }
}

// All transport state is bounded and guarded here. The host remains the sole world owner.
public sealed partial class NetworkSession
{
    private readonly NetworkOptions options;
    private readonly SaveStorage? storage;
    private readonly ILogger<NetworkSession>? logger;
    public NetworkSession(NetworkOptions options, SaveStorage? storage = null, ILogger<NetworkSession>? logger = null,
        Func<long, TimeSpan, SessionHost>? hostFactory = null, StartupWorldOptions? startupWorld = null, DevScenarioCache? scenarioCache = null,
        WorldLimits? limits = null)
    {
        options.Validate();
        this.options = options; this.storage = storage; this.logger = logger;
        startupWorld ??= new();
        startupWorld.Validate();
        this.limits = limits ?? new();
        this.limits.Validate();
        var scenarioHosts = startupWorld.Scenario != null ? SessionComposition.CreateScenarioHosts(startupWorld, scenarioCache) : null;
        this.hostFactory = hostFactory ?? (scenarioHosts != null ? (epoch, _) => scenarioHosts(epoch)
            : (epoch, _) => SessionComposition.CreateGeneratedHost(startupWorld, epoch));
        // Restore before generating: a saved world must not pay generation cost,
        // consume a fresh seed, or depend on new-world parameter validity.
        if (hostFactory == null && storage?.Exists("checkpoint") == true)
        {
            RequireCheckpointFits(storage);
            SessionHost? saved = null;
            if (RestoreCheckpoint(storage, bytes => saved = SessionComposition.CreateSavedHost(bytes))) { host = saved!; return; }
        }
        if (hostFactory == null && startupWorld.Scenario != null)
            logger?.LogInformation("Preparing startup developer scenario {Scenario}; a build that is not cached can take minutes.", startupWorld.Scenario);
        if (hostFactory == null && startupWorld.Scenario == null)
            try { this.limits.Require(new(startupWorld.Width, startupWorld.Height, 1), startupWorld.TreesPercent); }
            catch (WorldLimitException)
            {
                throw new InvalidOperationException($"The {startupWorld.Width}×{startupWorld.Height} startup world with {startupWorld.TreesPercent}% trees exceeds " +
                    $"{WorldLimits.MapKey} ({this.limits.MaximumMapCells}) or {WorldLimits.ForestKey} ({this.limits.MaximumForestCells}); set a smaller FreeTrainOnline:StartupWorld.");
            }
        host = this.hostFactory(1, options.InputExpiry);
        if (hostFactory != null && storage?.Exists("checkpoint") == true)
            RestoreCheckpoint(storage, bytes => { var load = host.LoadSave(bytes); host.Pump(); load.GetAwaiter().GetResult(); });
    }
    private readonly Func<long, TimeSpan, SessionHost> hostFactory;
    private readonly WorldLimits limits;
    public WorldLimits Limits => limits;
    // An oversized checkpoint is a good game on too small a server, not a damaged file. Discarding it
    // as unreadable would destroy the game, so the server refuses to start and leaves the file alone.
    private void RequireCheckpointFits(SaveStorage saves)
    {
        byte[] checkpoint;
        try { checkpoint = saves.Read("checkpoint"); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { return; } // Reported by the load.
        try { limits.RequireSave(checkpoint); }
        catch (WorldLimitException)
        {
            throw new InvalidOperationException($"The saved game's map exceeds {WorldLimits.MapKey} ({limits.MaximumMapCells} cells). " +
                "checkpoint.json was kept. Raise the limit, or move the file away to start a new world.");
        }
    }
    // Loads the checkpoint, or discards a damaged or retired one and returns false. A game that may be good but
    // cannot be loaded here stops startup and keeps the file: it cannot be read (such as wrong permissions after
    // a restore), or needs a pack or content this server does not have.
    private bool RestoreCheckpoint(SaveStorage saves, Action<byte[]> load)
    {
        string reason;
        try { load(ReadCheckpoint(saves)); return true; }
        catch (InvalidDataException ex) { reason = ex.Message; }
        // The load checks the JSON and the format before the packs, so only this code can mean other packs.
        if (reason == "incompatibleSave" && RebindCheckpoint(saves) is var (rebound, versions))
        {
            try { load(rebound); }
            catch (InvalidDataException ex)
            {
                throw Kept($"The saved game was made with other versions of the loaded plugin packs ({versions}) and could not be converted to them: " +
                    $"{ex.Message}{(ex.InnerException is { } inner ? ": " + inner.Message : "")}.", "Start with the matching release and packs", ex);
            }
            logger?.LogInformation("Loaded the checkpoint with changed plugin packs: {Packs}. All of its content is available.", versions);
            return true;
        }
        StartupSaveError = reason;
        saves.DiscardCheckpoint();
        logger?.LogWarning("Discarded checkpoint ({Reason}); starting a new world.", reason);
        return false;
    }
    // The checkpoint bound to the loaded pack versions, as Saves does for an upload (SaveRebind), when every
    // contribution it refers to is available. Null when its packs are not the reason it failed to load.
    private static (byte[] Rebound, string Versions)? RebindCheckpoint(SaveStorage saves)
    {
        SaveRebindAnalysis analysis;
        try { analysis = SaveRebind.Analyse(ReadCheckpoint(saves), null, ContentProfiles.Active.Terrain.Packs, ContentProfiles.Knows); }
        catch (InvalidDataException) { return null; }
        // Not loaded even if the city uses nothing from the pack: more likely it was forgotten.
        var absent = analysis.Packs.Where(p => p.Status == SaveRebindStatus.Absent).Select(p => p.Id).ToArray();
        if (absent.Length > 0)
            throw Kept($"The saved game needs plugin packs that are not loaded: {string.Join(", ", absent)}.", "Start with these packs");
        var versions = string.Join(", ", analysis.Packs.Where(p => p.Status == SaveRebindStatus.Revised)
            .Select(p => $"{p.Id} {p.Version} (loaded: {p.InstalledVersion})"));
        if (versions.Length == 0) return null;
        if (analysis.Rebound is { } rebound) return (rebound, versions);
        const int shown = 10;
        var missing = analysis.Missing.Select(m => $"{m.PackId} {m.ContributionId}").Distinct().ToArray();
        throw Kept($"The saved game was made with other versions of the loaded plugin packs: {versions}. They lack {missing.Length} contribution(s) it uses: " +
            $"{string.Join(", ", missing.Take(shown))}{(missing.Length > shown ? ", …" : "")}.", "Start with the matching release and packs");
    }
    private static byte[] ReadCheckpoint(SaveStorage saves)
    {
        try { return saves.Read("checkpoint"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw Kept($"The saved game could not be read: {ex.Message}", "Make the file readable", ex); }
    }
    private static InvalidOperationException Kept(string problem, string remedy, Exception? cause = null) =>
        new($"{problem} checkpoint.json was kept. {remedy}, or move the file away to start a new world.", cause);
    public bool SavingAvailable => host.SavingAvailable;
    public long WorldEpoch { get { lock (gate) return host.WorldEpoch; } }
    // While a map loads, the checkpoint already holds the stopped city.
    public bool AutomaticCheckpointAvailable => SavingAvailable && Loading == null;
    public string? StartupSaveError { get; private set; }
    private bool disconnectCheckpoint;
    // The latest automatic checkpoint's failure code (null while checkpoints succeed). A failed
    // checkpoint leaves the game running in memory and the previous checkpoint file in place;
    // opted-in peers hear each change so players know progress is not being saved.
    private string? checkpointError;
    public string? CheckpointError { get { lock (gate) return checkpointError; } }
    public void ReportCheckpoint(string? error)
    {
        lock (gate)
        {
            if (checkpointError == error) return;
            checkpointError = error;
            NotifyCheckpointStatus();
        }
    }
    public static string CheckpointErrorCode(Exception ex) =>
        ex is InvalidDataException { Message: "saveTooLarge" } ? "saveTooLarge" : "checkpointFailed";
    public bool TakeCheckpointRequest() { lock (gate) { var requested = disconnectCheckpoint; disconnectCheckpoint = false; return requested; } }
    private readonly SemaphoreSlim saveWorkers = new(2);
    public async Task<byte[]> CaptureSave(long? epoch = null, ParticipantContext? participant = null)
    {
        if (!await saveWorkers.WaitAsync(0)) throw new InvalidOperationException("saveFailed");
        try { Task<byte[]> capture; lock (gate) capture = Live.CaptureSave(epoch, participant); return await capture; }
        finally { saveWorkers.Release(); }
    }
    public async Task Checkpoint(string id = "checkpoint", long? epoch = null, ParticipantContext? participant = null)
    {
        if (!SavingAvailable) throw new InvalidDataException("savingUnavailable");
        if (storage == null) return;
        await storage.Write(id, await CaptureSave(epoch, participant));
    }
    /// <summary>Saves to a new slot; returns its ID.</summary>
    public async Task<string> SaveNewSlot(long epoch, ParticipantContext participant)
    {
        if (!SavingAvailable) throw new InvalidDataException("savingUnavailable");
        if (storage == null) throw new InvalidOperationException("unavailable");
        storage.RequireFreeSlot(); // Before the world is captured; writing checks again.
        return await storage.WriteNew(await CaptureSave(epoch, participant));
    }
    /// <summary>Deletes a manual slot. The running world is not touched.</summary>
    public Task DeleteSlot(string id) => storage?.Delete(id) ?? throw new InvalidOperationException("unavailable");
    // A world that ended in hard bankruptcy keeps its previous checkpoint: overwriting it
    // would leave nothing to load but the game over.
    public async Task AutomaticCheckpoint()
    {
        if (!SavingAvailable) throw new InvalidDataException("savingUnavailable");
        if (storage == null) return;
        if (!await saveWorkers.WaitAsync(0)) throw new InvalidOperationException("saveFailed");
        byte[]? save;
        try
        {
            Task<byte[]?> capture;
            lock (gate) { if (loading != null) return; capture = host.CaptureCheckpoint(); }
            save = await capture;
            // A load that began meanwhile writes a later checkpoint of the same world.
            lock (gate) if (loading != null) return;
        }
        finally { saveWorkers.Release(); }
        if (save != null) await storage.Write("checkpoint", save);
    }
    // P10-08: an import's final load reports its two phases ("load" decodes and admits, "apply" replaces the
    // world) and stops on cancellation until the replacement is handed to the host. Once applied it completes:
    // the world has already changed for every participant. The load is exclusive (NetworkSession.Loading.cs);
    // an import that already stopped the city passes its own `held` state, which a failure leaves in place.
    // Callers with a large document should not keep it while they wait: a failed load needs its memory for the city.
    public async Task LoadSave(ReadOnlyMemory<byte> document, long epoch, ParticipantContext? participant = null,
        CancellationToken cancellation = default, Action<string>? progress = null, WorldLoading? held = null)
    {
        if (!await saveWorkers.WaitAsync(0)) throw new InvalidOperationException("saveFailed");
        WorldLoading? work = null;
        SaveCodec.LoadedWorld? prepared = null;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            limits.RequireSave(document.Span);
            progress?.Invoke("load");
            work = held ?? BeginLoading(epoch, participant, WorldLoading.Save);
            if (held == null) await Suspend(work);
            SessionHost capturedHost;
            lock (gate)
            {
                if (loading != work || host.WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
                capturedHost = host;
            }
            prepared = await PrepareAsync(capturedHost, document, cancellation);
            cancellation.ThrowIfCancellationRequested();
            progress?.Invoke("apply");
            Task<SnapshotMessage> loaded;
            lock (gate)
            {
                if (loading != work || host != capturedHost) throw new InvalidOperationException("staleEpoch");
                loaded = host.ApplyPreparedSave(prepared, epoch, participant);
                while (!loaded.IsCompleted) host.Pump();
                if (loaded.IsCompletedSuccessfully)
                {
                    disconnectCheckpoint = true;
                    Resume();
                }
            }
            await loaded;
        }
        finally
        {
            document = default; prepared = null; // Not needed any more, and the city may need the room.
            // Without effect after a success.
            if (work != null && held == null) await EndLoading(work);
            saveWorkers.Release();
        }
    }
    public async Task ValidateSave(ReadOnlyMemory<byte> document, long epoch, ParticipantContext participant, CancellationToken cancellation = default)
    {
        if (!await saveWorkers.WaitAsync(0)) throw new InvalidOperationException("saveFailed");
        try
        {
            SessionHost capturedHost;
            lock (gate)
            {
                if (participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
                if (host.WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
                capturedHost = Live;
            }
            limits.RequireSave(document.Span);
            await Task.Run(() => capturedHost.PrepareSave(document), cancellation);
            lock (gate) { if (host != capturedHost || host.WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch"); }
        }
        finally { saveWorkers.Release(); }
    }
    /// <summary>A stored slot's bytes, for the D4 analysis of a slot written against other content.</summary>
    public byte[] ReadSlot(string id) => storage?.Read(id) ?? throw new InvalidOperationException("unavailable");
    public Task LoadSlot(string id, long epoch, ParticipantContext? participant = null) => LoadSave(storage?.Read(id) ?? throw new InvalidOperationException("unavailable"), epoch, participant);
    public int MaximumSaveSlots => storage?.MaximumSlots ?? 0;
    /// <summary>The checkpoint first, also when there is none, then the slots in use, oldest slot first.</summary>
    public object[] SaveSlots(bool includePreviews) => (storage?.Slots() ?? []).Prepend(SaveStorage.Checkpoint).Select(id =>
        {
            var (updatedAt, preview) = storage?.Describe(id, includePreviews) ?? default;
            return new { id, exists = updatedAt.HasValue, updatedAt, preview };
        })
        .Where(slot => slot.exists || slot.id == SaveStorage.Checkpoint) // A slot deleted while the list was read.
        .ToArray();
    public void PrepareShutdown()
    {
        lock (gate)
        {
            foreach (var peer in peers.Values.ToArray()) Disconnect(peer, DateTimeOffset.UtcNow);
            host.RequestInputReset(true); host.Pump();
        }
    }
    // Shutdown has stopped the driver, so explicitly drain this final queued capture.
    public async Task FinalCheckpoint()
    {
        if (storage == null || !SavingAvailable) return;
        Task<byte[]?> capture;
        lock (gate)
        {
            if (loading?.City != null) return; // The checkpoint is the stopped city.
            capture = host.CaptureCheckpoint(); host.Pump();
        }
        if (await capture is {} save) await storage.Write("checkpoint", save);
    }
    public string ContentVersion => host.LiveSnapshot().ContentVersion;
    public static readonly JsonSerializerOptions Json = WireJson.CreateOptions();
    private sealed record Receipt(string Payload, DateTimeOffset Expires, Task<WireMessage> Result);
    private readonly object gate = new();
    private readonly Dictionary<(string ParticipantId, string RequestId), Receipt> receipts = new();
    private SessionHost host;
    private readonly Dictionary<string, Peer> peers = new(StringComparer.Ordinal);
    private bool IsActive(Peer peer) => peers.TryGetValue(peer.Participant.ParticipantId, out var current) && current == peer;
    private bool HasOperators => peers.Values.Any(p => p.Participant.Role != ParticipantRole.Observer);
    private DateTimeOffset? disconnectedAt;
    private long lastPublicationSlot = -1;
    private long lastPublishedEpoch = -1;
    private bool checkpointedDisconnect;
    public string Incarnation { get; } = Guid.NewGuid().ToString("N");
    public const int MaximumAccessCredentials = 1024;
    private sealed record AccessCredential(ParticipantContext Participant, DateTimeOffset Expires);
    private readonly Dictionary<string, AccessCredential> accessCredentials = new(StringComparer.Ordinal);
    // Opaque, incarnation-local login credentials can be revoked independently of
    // configured access keys. Keep the registry bounded and prune expired logins.
    public string? IssueAccess(ParticipantContext participant, DateTimeOffset? now = null)
    {
        lock (gate)
        {
            var issuedAt = now ?? DateTimeOffset.UtcNow;
            PruneAccess(issuedAt);
            if (accessCredentials.Count >= MaximumAccessCredentials) return null;
            var credential = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            accessCredentials.Add(credential, new(participant, issuedAt.AddHours(8)));
            return credential;
        }
    }
    public ParticipantContext? ResolveAccess(string? credential, DateTimeOffset? now = null)
    {
        lock (gate)
            return credential != null && credential.Length == 64 && accessCredentials.TryGetValue(credential, out var access)
                && access.Expires > (now ?? DateTimeOffset.UtcNow) ? access.Participant : null;
    }
    public void RevokeAccess(string? credential, DateTimeOffset? now = null)
    {
        lock (gate)
        {
            if (credential == null || !accessCredentials.Remove(credential)) return;
            foreach (var peer in peers.Values.Where(p => p.AccessCredential == credential).ToArray())
                Disconnect(peer, now ?? DateTimeOffset.UtcNow);
        }
    }
    private void PruneAccess(DateTimeOffset now)
    {
        foreach (var credential in accessCredentials.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
            RevokeAccess(credential, now);
    }
    public JoinMessage Bootstrap(ParticipantContext? participant = null) { lock (gate) return Join(participant ?? new("operator-1")); }
    private JoinMessage Join(ParticipantContext participant)
    {
        var snapshot = host.LiveSnapshot() with { EffectsBaseline = host.EffectsBaseline() };
        return new(ProtocolIdentity.Version, snapshot.ContentVersion, Incarnation,
            "reference-spatial", participant.ParticipantId,
            participant.Role.ToString().ToLowerInvariant(), snapshot.WorldEpoch, snapshot, snapshot.Ruleset, snapshot.RequiredPacks);
    }
    public CornerTerrainPreviewRead PreviewCorner(CornerTerrainQuery query) { lock (gate) return Live.PreviewCorner(query); }
    public SlopePreviewRead PreviewSlope(SlopeQuery query) { lock (gate) return Live.PreviewSlope(query); }
    public PassagePreviewRead PreviewPassage(PassageQuery query) { lock (gate) return Live.PreviewPassage(query); }

    public ThinPlatformPreviewRead PreviewThinPlatform(ThinPlatformQuery query) { lock (gate) return Live.PreviewThinPlatform(query); }
    public StationInformationRead StationInformation(StationInformationQuery query) { lock (gate) return Live.StationInformation(query); }
    public SignalStatusRead SignalStatus(SignalStatusQuery query) { lock (gate) return Live.SignalStatus(query); }
    public PlatformPropertiesRead PlatformProperties(PlatformPropertiesQuery query) { lock (gate) return Live.PlatformProperties(query); }
    public WidePlatformPreviewRead PreviewWidePlatform(WidePlatformQuery query) { lock (gate) return Live.PreviewWidePlatform(query); }
    public LandPreviewRead PreviewLand(LandQuery query) { lock(gate) return Live.PreviewLand(query); }
    public LandValueMapRead LandValueMap(LandValueMapQuery query) { lock(gate) return Live.LandValueMap(query); }
    public FixedCityPreviewRead PreviewFixedCity(FixedCityQuery query) { lock(gate) return Live.PreviewFixedCity(query); }
    public CityPreviewRead PreviewCity(CityQuery query) { lock(gate) return Live.PreviewCity(query); }
    public EconomyPreviewRead PreviewEconomy(EconomyQuery query) { lock(gate) return Live.PreviewEconomy(query); }
    public AccountReportRead AccountReport(AccountReportQuery query) { lock(gate) return Live.AccountReport(query); }
    public AccountHistoryReportRead AccountHistoryReport(AccountReportQuery query) { lock(gate) return Live.AccountHistoryReport(query); }
    public SubsidiaryMarketReportRead SubsidiaryMarketReport(AccountReportQuery query) { lock(gate) return Live.SubsidiaryMarketReport(query); }
    public BalanceSheetRead BalanceSheetReport(AccountReportQuery query) { lock(gate) return Live.BalanceSheetReport(query); }
    public StationBuildingPreviewRead PreviewStationBuilding(StationBuildingQuery query) { lock (gate) return Live.PreviewStationBuilding(query); }
    public RailwayPreviewRead PreviewRailway(RailwayQuery query) { lock (gate) return Live.PreviewRailway(query); }
    public FleetDeploymentPreviewRead PreviewFleetDeployment(FleetDeploymentQuery query) { lock (gate) return Live.PreviewFleetDeployment(query); }
    public FleetTradePreviewRead PreviewFleetTrade(FleetTradeQuery query) { lock (gate) return Live.PreviewFleetTrade(query); }
    public RemovalPreviewRead PreviewRemoval(RemovalQuery query) { lock (gate) return Live.PreviewRemoval(query); }
    public SpatialPreviewRead PreviewSpatial(SpatialQuery query) { lock (gate) return Live.PreviewSpatial(query); }
    public Peer? Connect(DateTimeOffset now, ParticipantContext? participant = null, string? accessCredential = null, bool appliedRevisions = false,
        bool presence = false, bool checkpointStatus = false, bool worldLoading = false) =>
        Connect(out _, now, participant, accessCredential, appliedRevisions, presence, checkpointStatus, worldLoading);
    /// <summary>Refusal says why no peer was admitted; it stays null when the credential is no longer valid.</summary>
    public Peer? Connect(out ConnectRefusal? refusal, DateTimeOffset now, ParticipantContext? participant = null, string? accessCredential = null,
        bool appliedRevisions = false, bool presence = false, bool checkpointStatus = false, bool worldLoading = false)
    {
        refusal = null;
        lock (gate)
        {
            if (accessCredential != null)
            {
                var authenticated = ResolveAccess(accessCredential, now);
                if (authenticated == null || authenticated != participant) return null;
            }
            participant ??= new("operator-1");
            if (peers.ContainsKey(participant.ParticipantId)) { refusal = ConnectRefusal.ParticipantConnected; return null; }
            if (peers.Count >= options.MaximumPeers) { refusal = ConnectRefusal.SessionFull; return null; }
            participant = participant with { ConnectionId = Guid.NewGuid().ToString("N") };
            var peer = new Peer(now, participant, accessCredential, appliedRevisions, presence, checkpointStatus, worldLoading);
            peers.Add(participant.ParticipantId, peer);
            NotifyPresence();
            host.RegisterParticipant(participant);
            var join = Join(participant) with { AppliedRevisions = appliedRevisions ? true : null };
            peer.Full = (new(host.LiveSnapshot(), now, worldGeneration), join);
            peer.EffectsBaseline = join.Snapshot.EffectsBaseline;
            peer.Wake();
            if (HasOperators) { disconnectedAt = null; checkpointedDisconnect = false; }
            return peer;
        }
    }
    public void Disconnect(Peer peer, DateTimeOffset now)
    {
        lock (gate)
        {
            if (!IsActive(peer)) return;
            peers.Remove(peer.Participant.ParticipantId);
            peer.Signal.Writer.TryComplete();
            peer.Latest = null;
            peer.Full = null;
            peer.Ordered.Clear();
            peer.OrderedBytes = 0;
            peer.Sending = null;
            peer.Awaiting = null;
            peer.LastSnapshot = null;
            peer.Stop.Cancel();
            NotifyPresence();
            host.DisconnectParticipant(peer.Participant);
            if (!HasOperators) disconnectedAt ??= now;
        }
    }
    public bool Touch(Peer peer, DateTimeOffset now)
    {
        lock (gate)
        {
            if (!IsActive(peer)) return false;
            if (now - peer.Window >= TimeSpan.FromSeconds(1)) { peer.Window = now; peer.Messages = 0; }
            if (++peer.Messages > 64) { Disconnect(peer, now); return false; }
            peer.LastSeen = now;
            return true;
        }
    }
    public Task<WireMessage> Submit(Peer peer, CommandMessage command, DateTimeOffset now)
    {
        lock (gate)
        {
            Task<WireMessage> Reject(string code) => Task.FromResult<WireMessage>(new RejectedMessage(command.RequestId, code, new()));
            if (!IsActive(peer)) return Reject("notAuthorized");
            if (peer.Participant.Role == ParticipantRole.Observer) return Reject("notAuthorized");
            if (command.ExpectedWorldEpoch != host.WorldEpoch) return Reject("staleEpoch");
            foreach (var key in receipts.Where(x => x.Value.Expires <= now && x.Value.Result.IsCompleted).Select(x => x.Key).ToArray()) receipts.Remove(key);
            var payload = JsonSerializer.Serialize<WireMessage>(command, Json);
            if (receipts.TryGetValue((peer.Participant.ParticipantId, command.RequestId), out var receipt))
                return receipt.Payload == payload ? receipt.Result : Reject("requestConflict");
            if (loading != null) return Reject(WorldLoadingCode);
            if (peer.AppliedRevisions && (!peer.Joined || peer.Full != null || peer.Sending is { IsTransfer: true, Applied: false } ||
                peer.Awaiting?.IsTransfer == true || peer.LastSnapshot?.WorldEpoch != host.WorldEpoch))
                return Reject("synchronizing");
            if (receipts.Count >= options.ReceiptCapacity) return Reject("retryWindowFull");
            var result = host.Enqueue(peer.Participant, command);
            receipts.Add((peer.Participant.ParticipantId, command.RequestId), new(payload, now + options.ReceiptRetention, result));
            return result;
        }
    }
    public void Reply(Peer peer, WireMessage result, DateTimeOffset? timestamp = null)
    {
        lock (gate)
        {
            if (!IsActive(peer)) return;
            var now = timestamp ?? DateTimeOffset.UtcNow;
            // While a map loads there is no state to show the result in.
            Enqueue(peer, loading == null ? Stage(host.LiveSnapshot(), now) : null, result, now);
        }
    }
    public void Resync(Peer peer, DateTimeOffset? timestamp = null)
    {
        lock (gate)
        {
            if (loading != null || !IsActive(peer) || !peer.Joined || peer.Full != null ||
                peer.Sending?.IsTransfer == true || peer.Awaiting?.IsTransfer == true) return;
            var now = timestamp ?? DateTimeOffset.UtcNow;
            var snapshot = host.LiveSnapshot() with { EffectsBaseline = host.EffectsBaseline() };
            peer.Latest = null;
            peer.Full = (new(snapshot, now, worldGeneration), snapshot);
            peer.EffectsBaseline = snapshot.EffectsBaseline;
            peer.Awaiting = null;
            // The full state supersedes earlier visual events. Command outcomes
            // still belong to the request IDs that the browser may be retrying.
            KeepResults(peer);
            peer.Wake();
        }
    }
    private static void KeepResults(Peer peer)
    {
        var results = peer.Ordered.Where(item => item.Message is AcceptedMessage or RejectedMessage)
            .Select(item => item with { Target = null }).ToArray();
        peer.Ordered.Clear();
        foreach (var result in results) peer.Ordered.Enqueue(result);
        peer.OrderedBytes = results.Sum(item => item.Bytes);
    }
    public void ResetInput(Peer peer)
    {
        lock (gate) { if (IsActive(peer)) host.ResetParticipantInput(peer.Participant); } // Focus loss never pauses a shared world.
    }
    public void Tick(DateTimeOffset now)
    {
        lock (gate)
        {
            PruneAccess(now);
            disconnectedAt ??= !HasOperators ? now : null;
            foreach (var peer in peers.Values.ToArray())
            {
                if (Expired(peer, now)) StopOutput(peer, now, "outputLag");
                else if (now - peer.LastSeen >= options.SocketIdle) Disconnect(peer, now);
            }
            if (loading != null) { host.Pump(); return; } // The city is stopped, and nothing is published.
            if (disconnectedAt is { } lostAt && now - lostAt >= options.DisconnectGrace)
            {
                host.RequestInputReset(true);
                if (!checkpointedDisconnect) { disconnectCheckpoint = true; checkpointedDisconnect = true; }
            }
            if (storage == null && disconnectedAt is { } idleAt && now - idleAt >= options.IdleRetention)
            {
                host.Dispose();
                host = hostFactory(host.WorldEpoch + 1, options.InputExpiry);
                foreach (var peer in peers.Values) host.RegisterParticipant(peer.Participant);
                receipts.Clear(); disconnectedAt = now;
            }
            host.PumpRealtime(now); // Service input at 20Hz; pace all simulation systems together.
            // Mixed worlds trial 5 Hz for both confirmed motion and other read
            // state. Command results publish promptly, and simulation stays at 20 Hz.
            // Departure bells wait in the host for the same slot: a publication of
            // their own would break the even spacing that motion playback relies on.
            var interval = host.IsMixed ? 200 : 100;
            var slot = now.UtcTicks / TimeSpan.TicksPerMillisecond / 100;
            var publication = slot - slot % (interval / 100);
            if (publication > lastPublicationSlot || host.WorldEpoch != lastPublishedEpoch)
            {
                lastPublicationSlot = publication;
                var bells = host.TakeDepartureBells();
                if (peers.Count == 0) return;
                var target = Stage(host.LiveSnapshot(), now, bells.FirstOrDefault());
                foreach (var peer in peers.Values.ToArray())
                {
                    foreach (var bell in bells)
                        if (peer.EffectsBaseline is not { } baseline || baseline.LiveEpoch != bell.LiveEpoch ||
                            bell.PublicationSequence > baseline.PublicationSequence)
                            Enqueue(peer, target, bell, now);
                }
            }
        }
    }
    public static DeltaMessage Difference(SnapshotMessage previous, SnapshotMessage next)
        => StateDifference.Between(previous,next);

}

public sealed class CheckpointOptions
{
    public string Directory { get; init; } = "data/saves";
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);
    public int MaximumSlots { get; init; } = SaveStorage.DefaultMaximumSlots;
}

/// <summary>Why a session socket was refused. The values are WebSocket close codes (protocol README, Refused connections).</summary>
public enum ConnectRefusal { ParticipantConnected = 4003, SessionFull = 4004 }

public sealed class SessionDriver(NetworkSession session, ILogger<SessionDriver> logger, CheckpointOptions? options = null) : BackgroundService
{
    private Task? checkpoint;
    public string? CheckpointError => session.CheckpointError;
    // Any checkpoint failure (an oversized world as much as a disk error) is logged and reported
    // to players; it must never stop the host, which would end the game and lose its progress.
    // The stack is logged when the outcome changes, then one line per repeated failure.
    private void Completed(Exception? ex)
    {
        var code = ex == null ? null : NetworkSession.CheckpointErrorCode(ex);
        var changed = code != session.CheckpointError;
        session.ReportCheckpoint(code);
        if (ex == null) { if (changed) logger.LogInformation("Checkpoint succeeded; automatic saving has resumed"); }
        else if (changed) logger.LogError(ex, "Checkpoint failed ({Code}); current game remains in memory, the previous checkpoint is kept", code);
        else logger.LogWarning("Checkpoint failed again ({Code}): {Message}", code, ex.Message);
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options?.Interval ?? TimeSpan.FromSeconds(30);
        var next = DateTimeOffset.UtcNow + interval;
        var nextRuntimeSample = DateTimeOffset.MinValue;
        using var process = logger.IsEnabled(LogLevel.Debug) ? System.Diagnostics.Process.GetCurrentProcess() : null;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = DateTimeOffset.UtcNow;
                session.Tick(now);
                if (process != null && now >= nextRuntimeSample)
                {
                    process.Refresh();
                    logger.LogDebug("Session runtime at={UnixMs} cpuMs={CpuMs:F3} allocated={AllocatedBytes} " +
                        "gcPauseMs={GcPauseMs:F3} gc0={Gen0} gc1={Gen1} gc2={Gen2}", now.ToUnixTimeMilliseconds(),
                        process.TotalProcessorTime.TotalMilliseconds, GC.GetTotalAllocatedBytes(),
                        GC.GetTotalPauseDuration().TotalMilliseconds, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
                    nextRuntimeSample = now.AddSeconds(1);
                }
                if (checkpoint?.IsCompleted == true)
                {
                    try { await checkpoint; Completed(null); }
                    catch (Exception ex) { Completed(ex); }
                    checkpoint = null;
                }
                if (session.AutomaticCheckpointAvailable && checkpoint == null && (now >= next || session.TakeCheckpointRequest()))
                { checkpoint = session.AutomaticCheckpoint(); next = now + interval; }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        session.PrepareShutdown();
        if (checkpoint != null)
        {
            try { await checkpoint; }
            catch (Exception ex) { logger.LogError(ex, "Earlier checkpoint failed; attempting final shutdown checkpoint"); }
        }
        try { await session.FinalCheckpoint(); }
        catch (Exception ex)
        { logger.LogError(ex, "Final shutdown checkpoint failed ({Code}); the previous checkpoint is kept", NetworkSession.CheckpointErrorCode(ex)); }
    }
}
