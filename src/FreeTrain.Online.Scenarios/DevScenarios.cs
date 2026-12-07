using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Scenarios;

// Developer worlds for hands-on and end-to-end testing: the P7-32 capacity
// cities (CapacityCityScene), built through production operations on every
// request, so they always match the current save format and rules.
// The large and full-extent scenes are not offered: their 10,000 structures
// exceed the protocol-13 city wire limits (doc/web-parity-city-capacity.md).
public static class DevScenarios
{
    public static readonly IReadOnlyList<string> Sizes = ["small", "medium"];
    public const int DefaultSeed = CapacityCityScene.Seed;
    public static bool Offers(string? size) => size != null && Sizes.Contains(size);

    // Progress is the share of the simulated construction week completed (0-1),
    // reported each simulated hour; placement before the first minute reports 0.
    public static MixedSessionState Build(string size, int seed = DefaultSeed, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (!Offers(size)) throw new ArgumentException("Unknown developer scenario.", nameof(size));
        const double span = CapacityCityScene.AcceptedMinute - CapacityCityScene.BuildMinute;
        progress?.Report(0);
        var hooks = progress == null ? null : new CityBuildHooks
        {
            AfterMinute = s =>
            {
                var minute = s.Clock.Time.AbsoluteMinute;
                if (minute % 60 == 0) progress.Report(Math.Clamp((minute - CapacityCityScene.BuildMinute) / span, 0, 1));
            }
        };
        var scene = CapacityCityScene.Build(size, seed, hooks: hooks, cancel: cancel);
        progress?.Report(1);
        return scene.Session;
    }
}
