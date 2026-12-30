using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// While another map is loaded or imported, the host can give up its world's memory: the caller keeps the
// encoded save, and a tiny stand-in keeps every reader working. The epoch stays the same throughout, because
// a restored city is the same world; only a successful load starts a new epoch.
public sealed partial class SessionHost
{
    /// <summary>Applies every queued command and freezes the world. The returned encoder runs anywhere.</summary>
    public Func<byte[]> Suspend()
    {
        lock (gate)
        {
            while (commands.Count > 0) PumpReference(0);
            return Freeze();
        }
    }

    /// <summary>Replaces the suspended world with <paramref name="standIn"/> and drops every reference to it.</summary>
    public void Park(TerrainSessionState standIn) { lock (gate) SwapWorld(null, standIn, null); }

    /// <summary>Brings a suspended world back from its own save.</summary>
    public void Restore(SaveCodec.LoadedWorld world) { lock (gate) SwapWorld(world.Reference, world.Terrain, world.Mixed); }

    private void SwapWorld(ReferenceWorld? reference, TerrainSessionState? terrain, MixedSessionState? mixed)
    {
        ClearCreation();
        referenceWorld = reference; terrainState = terrain; mixedState = mixed;
        publishedSnapshot = publishedLiveSnapshot = null;
        minuteAllowance = 0; lastRealtimePump = null;
    }
}
