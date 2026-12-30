using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

/// <summary>One exclusive load or import. Only <see cref="NetworkSession"/> changes it, under its gate.</summary>
public sealed class WorldLoading(ParticipantContext? participant, string source)
{
    public const string Save = "save", Import = "import";
    public ParticipantContext? Participant => participant;
    public string Source => source;
    // The stopped city, once its memory was given up; until then it is still in the host.
    internal byte[]? City;
}

// Loading a map is exclusive: the live city stops for everyone, is written to the checkpoint and leaves the
// server's memory, so a large map needs room for one world, not two. A load that fails or is cancelled brings
// the city back as it was; a server that stops meanwhile starts from the checkpoint.
public sealed partial class NetworkSession
{
    public const string WorldLoadingCode = "worldLoading";
    /// <summary>A save operation that failed for lack of memory. A conversion says importOutOfMemory instead.</summary>
    public const string OutOfMemoryCode = "outOfMemory";
    private WorldLoading? loading;
    // Increases whenever a queued state stops describing the host's world although the epoch is the same.
    private int worldGeneration;

    /// <summary>The host for commands, queries and saves. The stand-in answers none of them.</summary>
    private SessionHost Live => loading == null ? host : throw new InvalidOperationException(WorldLoadingCode);
    public WorldLoading? Loading { get { lock (gate) return loading; } }
    public bool IsConnected(string participantId) { lock (gate) return peers.ContainsKey(participantId); }

    public WorldLoading BeginLoading(long epoch, ParticipantContext? participant, string source)
    {
        lock (gate)
        {
            if (participant != null && participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
            if (host.WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
            if (loading != null) throw new InvalidOperationException(WorldLoadingCode);
            loading = new(participant, source);
            ReleaseStates();
            NotifyLoading();
            return loading;
        }
    }

    /// <summary>Saves the stopped city and gives up its memory. If that is impossible the city stays in memory,
    /// still stopped, and loading goes on beside it.</summary>
    public async Task Suspend(WorldLoading work)
    {
        try
        {
            Func<byte[]>? encode; bool gameOver;
            lock (gate)
            {
                if (loading != work || work.City != null) return;
                encode = host.Suspend(); gameOver = host.IsGameOver;
            }
            var encoding = Task.Run(encode);
            encode = null; // It holds the frozen world.
            var city = await encoding;
            encoding = null!;
            // A game that is over keeps its last checkpoint, as in AutomaticCheckpoint.
            if (storage != null && !gameOver) await storage.Write("checkpoint", city);
            lock (gate)
            {
                if (loading != work) return;
                work.City = city;
                host.Park(StandIn());
                ReleaseStates();
            }
            lock (deltaGate) { deltaTarget = null; deltas.Clear(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { logger?.LogWarning(ex, "The running game could not be saved; it stays in memory while another map is loaded."); }
    }

    /// <summary>Returns unused memory to the system: the suspended city's, for a conversion in another process, or a
    /// failed load's, for the city.</summary>
    public static void ReturnMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    /// <summary>Ends loading without a new map: the city continues where it stopped. Does nothing once the load
    /// has succeeded or was already ended.</summary>
    public async Task EndLoading(WorldLoading work)
    {
        SessionHost capturedHost; byte[] city;
        lock (gate)
        {
            if (loading != work) return;
            if (work.City == null) { Resume(); return; }
            capturedHost = host; city = work.City;
        }
        SaveCodec.LoadedWorld? world = null;
        try { world = await ReadBack(capturedHost, city); }
        catch (Exception ex)
        {
            // The server wrote these bytes itself, so they are good; a large city can still need more memory than
            // there is, even twice. Keep them, whatever happens to the checkpoint.
            var name = "";
            try { if (storage != null) name = await storage.SetAside(city); }
            catch (Exception failure) { logger?.LogError(failure, "The stopped game could not be set aside."); }
            logger?.LogCritical(ex, "The stopped game could not be restored; a new world replaces it. Its save was kept as {Name}.", name);
        }
        lock (gate)
        {
            if (loading != work) return;
            if (world != null) host.Restore(world);
            else
            {
                host.Dispose();
                host = hostFactory(host.WorldEpoch + 1, options.InputExpiry);
                foreach (var peer in peers.Values) host.RegisterParticipant(peer.Participant);
            }
            Resume();
        }
    }

    // A load that ran out of memory can leave too little for the city as well. What it used is garbage by now
    // (LoadSave drops it), but fragmented or not yet collected, so one more attempt follows a full collection.
    private async Task<SaveCodec.LoadedWorld> ReadBack(SessionHost capturedHost, byte[] city)
    {
        try { return await PrepareAsync(capturedHost, city); }
        catch (OutOfMemoryException ex) { logger?.LogWarning(ex, "There was not enough memory to restore the stopped game; trying once more."); }
        await Task.Run(ReturnMemory);
        return await PrepareAsync(capturedHost, city);
    }

    // Under the gate, with the host holding the world that play continues in.
    private void Resume()
    {
        loading = null;
        ReleaseStates();
        NotifyLoading();
        if (peers.Count > 0) Stage(host.LiveSnapshot(), DateTimeOffset.UtcNow);
    }

    // Not inline in LoadSave: an async method keeps a second copy of a parameter that a lambda captures, so it
    // could not let go of the document.
    private static Task<SaveCodec.LoadedWorld> PrepareAsync(SessionHost host, ReadOnlyMemory<byte> document, CancellationToken cancellation = default) =>
        Task.Run(() => Prepare(host, document), cancellation);

    private static SaveCodec.LoadedWorld Prepare(SessionHost host, ReadOnlyMemory<byte> document)
    {
        var world = host.PrepareSave(document);
        // Warms the shared read caches outside the gate.
        if (world.Mixed is { } mixed) _ = MixedWire.LiveSnapshot(mixed, 1);
        if (world.Terrain is { } terrain) _ = TerrainWire.Snapshot(terrain, 1);
        return world;
    }

    // Peers forget the state they hold, so their next one is complete. Command results still go out.
    private void ReleaseStates()
    {
        worldGeneration++;
        foreach (var peer in peers.Values)
        {
            peer.Latest = null; peer.LastSnapshot = null;
            KeepResults(peer);
        }
    }

    private void NotifyLoading()
    {
        foreach (var peer in peers.Values)
            if (peer.WorldLoading) { peer.WorldLoadingPending = true; peer.Wake(); }
    }

    private WorldLoadingMessage LoadingStatus() => loading is { } work
        ? new(true, work.Participant?.ParticipantId, work.Source) : new(false);

    // Peers may join while a map loads; what they get is never shown (protocol README, World loading).
    private static TerrainSessionState StandIn()
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "", new(16, 16, 8), 0);
        return new(TerrainWorld.Empty(request, TerrainProfiles.Active), TerrainProvenance.From(request));
    }
}
