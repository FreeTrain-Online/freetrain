using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Plugins.ManualController;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation.Prototype;

namespace FreeTrain.Online.Server;

public static class SessionComposition
{
    public static SessionHost CreateGeneratedHost(StartupWorldOptions options, long epoch = 1)
        => new(options.Create(), "operator-1", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve, worldEpoch: epoch);

    // A startup developer scenario (StartupWorldOptions.Scenario). The save is
    // taken from the cache or built once, on first use, and every host starts
    // from it as a loaded one would.
    public static Func<long, SessionHost> CreateScenarioHosts(StartupWorldOptions options, DevScenarioCache? cache = null)
    {
        cache ??= new(null);
        var save = new Lazy<byte[]>(() => cache.Get(options.Scenario!, options.Seed ?? DevScenarios.DefaultSeed, options.ScenarioComplete).Save);
        return epoch => new(SaveCodec.ReadWorld(save.Value, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!,
            "operator-1", TerrainProfiles.Resolve, RailwayProfiles.Resolve, worldEpoch: epoch);
    }

    public static SessionHost CreateSavedHost(ReadOnlySpan<byte> bytes, long epoch = 1)
    {
        var saved = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        // Match the epoch advance of loading a save through SessionHost.
        return saved.Mixed is {} mixed ? new(mixed,"operator-1",TerrainProfiles.Resolve,RailwayProfiles.Resolve,worldEpoch:epoch + 1)
            : saved.Terrain is { } terrain
            ? new(terrain, "operator-1", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve, worldEpoch: epoch + 1)
            : new(saved.Reference!, "operator-1", worldEpoch: epoch + 1, terrainResolver: TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
    }

    // Explicit canonical rail fixture for regression tests and headless tools.
    // Explicit contribution registration; no assembly scanning or arbitrary DLL loading.
    public static SessionHost CreateReferenceHost(long epoch = 1, TimeSpan? inputExpiry = null)
        => new(SpatialReferenceScenario.Create(), "operator-1", worldEpoch: epoch, terrainResolver: TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);

    // Explicit historical regression harness only; never selected by server configuration.
    public static SessionHost CreatePrototypeHost(long epoch = 1, TimeSpan? inputExpiry = null) => new(ReferenceScenario.Create(), "operator-1",
        [() => new AutomaticController(), () => new ManualTrainController()], worldEpoch: epoch) { InputExpiry = inputExpiry ?? TimeSpan.FromMilliseconds(500) };
}
