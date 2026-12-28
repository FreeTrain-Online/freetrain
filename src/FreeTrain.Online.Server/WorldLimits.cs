using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

/// <summary>A world is larger than this server allows (<see cref="WorldLimits"/>). The message is the wire code.</summary>
public sealed class WorldLimitException(string code) : Exception(code);

/// <summary>The operator's limits, so that a server can be sized for less memory than the largest and most
/// wooded map needs (doc/developer/deployment.md, Server sizes). Memory follows the number of cells with a forest
/// or slope more than the map's area.</summary>
/// <param name="MaximumMapCells">Stored cells (H × V) of any world that is created, loaded or imported.</param>
/// <param name="MaximumForestCells">Cells a newly generated map may select for forest. Existing worlds and
/// planting during play are not limited, so a game can always be saved and loaded again.</param>
public sealed record WorldLimits(int MaximumMapCells = WorldCreationProfile.MaxCells, int MaximumForestCells = WorldLimits.DefaultForestCells)
{
    public const string MapKey = "FreeTrainOnline:MaximumMapCells", ForestKey = "FreeTrainOnline:MaximumForestCells";
    // A quarter of a 1500 × 1090 map; at most 666 × 666 may be wooded to the generator's own 90%.
    public const int DefaultForestCells = 400_000;
    // 256 × 256: the largest world size preset and developer scenario always fit.
    public const int MinimumMapCells = 65_536;

    public void Validate()
    {
        if (MaximumMapCells is < MinimumMapCells or > WorldCreationProfile.MaxCells)
            throw new InvalidOperationException($"{MapKey} must be between {MinimumMapCells} and {WorldCreationProfile.MaxCells}.");
        if (MaximumForestCells is < 0 or > WorldCreationProfile.MaxCells)
            throw new InvalidOperationException($"{ForestKey} must be between 0 and {WorldCreationProfile.MaxCells}.");
    }
    // Request JSON can leave out what the type calls required.
    public static int ForestPercent(GeneratedOptions? options) => options?.Forests?.CoveragePercent ?? 0;
    public bool Allows(long width, long height) => width * height <= MaximumMapCells;
    public void Require(WorldDimensions? dimensions, int forestPercent = 0)
    {
        // Missing or nonsensical input is left to the ordinary validation.
        if (dimensions is not { } d) return;
        if (!Allows(d.H, d.V)) throw new WorldLimitException("mapTooLarge");
        if ((long)d.H * d.V * Math.Clamp(forestPercent, 0, 100) / 100 > MaximumForestCells) throw new WorldLimitException("forestTooLarge");
    }
    // Reads only up to the save's map header, before the world is decoded.
    public void RequireSave(ReadOnlySpan<byte> save)
    {
        if (SaveCodec.PeekMapSize(save) is { } size && !Allows(size.Width, size.Height)) throw new WorldLimitException("mapTooLarge");
    }
}
