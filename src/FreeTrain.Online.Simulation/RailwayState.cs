// State contracts: pinned ExAV 883cf7d Traffic, RailPattern, SlopeRailRoad,
// BridgePierVoxel and special rails; see doc/parity/parity-railway-contract.md.
using System.Collections.Frozen;
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum RailwayHandler
{
    Normal, Junction, Slope, Bridge, Girder, Tunnel, Garage, Signal,
    Pole, Crossing, Road, Car, Platform, Pier, SlopeSupport, SlopeWall, Stationary, ConstructionArt,
    // STRETCH-ROAD-CARS: ExAV DummyCar, a stationary TrafficVoxel.Accessory (not the Car slot).
    DummyCar,
    // ExAV RoadAccessory: a TrafficVoxel.Accessory drawn before and after the rail/car pass.
    RoadAccessory,
    // STRETCH-TRAIN-SIGNALS: signals that hold a train, and what the pass-monitor signal watches.
    // Their own handlers keep them out of diagrams, which know only Signal (TrainSignals.cs).
    SingleTrackSignal, PassMonitorSignal, MonitoringPoint
}
public static class RailwayHandlers
{
    /// <summary>Everything the signal tool places: straight track with a facing direction.</summary>
    public static bool IsSignal(this RailwayHandler handler) => handler is RailwayHandler.Signal or
        RailwayHandler.SingleTrackSignal or RailwayHandler.PassMonitorSignal or RailwayHandler.MonitoringPoint;
}
public sealed record StationaryType(int SizeX, int SizeY, int Height, long Price);
// Colors: a DummyCar's colour-variation count (DummyCarContribution.colorVariations).
public sealed record RailwayBinding(DefinitionReference Reference, RailwayHandler Handler, int Variant = -1,
    StationaryType? Stationary = null, bool IsRoadCar = false, int Colors = 0);

// Trusted state handlers, not command or renderer registration. Road/car/platform
// consumers must supply explicit bindings; bundled art alone never enables them.
public sealed class RailwayProfile
{
    public const string Ruleset = "mixed-railway-1";
    public const string ContentVersion = "mixed-railway-content-1";
    public TerrainProfile Terrain { get; }
    public ImmutableArray<RailwayBinding> Bindings { get; }
    public FleetProfile? FleetProfile { get; }
    public StationProfile? Stations { get; }
    public CityProfile? City { get; }
    // P8-14: the bundled stock market content (P8-13); null in profiles without it.
    public StockMarketProfile? StockMarket { get; }
    private readonly FrozenDictionary<DefinitionReference, RailwayBinding> bindings;
    public DefinitionReference TrafficOwner { get; }
    public DefinitionReference SlopeOwner { get; }
    public RailwayProfile(TerrainProfile terrain, IEnumerable<RailwayBinding> bindings, FleetProfile? fleetProfile = null, StationProfile? stations = null,
        CityProfile? city = null, StockMarketProfile? stockMarket = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        Terrain = terrain; FleetProfile = fleetProfile; Stations = stations; City = city; StockMarket = stockMarket;
        if (city != null && !terrain.Packs.OrderBy(p => p.Id).SequenceEqual(city.Packs.OrderBy(p => p.Id)))
            throw new ArgumentException("Railway/city pack mismatch.");
        if (stations != null && !terrain.Packs.OrderBy(p => p.Id).SequenceEqual(stations.Packs.OrderBy(p => p.Id)))
            throw new ArgumentException("Railway/station pack mismatch.");
        if (fleetProfile != null && !terrain.Packs.OrderBy(p => p.Id).SequenceEqual(fleetProfile.Packs.OrderBy(p => p.Id)))
            throw new ArgumentException("Railway/fleet pack mismatch.");
        // The system pack owns the ground recipes. Not Packs[0]: packs sort by ID, and an optional
        // pack (exav-additional-…) sorts before the bundled one (fto-bundled).
        var pack = terrain.GroundRecipes[0].PackId;
        if (city != null && city.PropertyDefinition.PackId != pack) throw new ArgumentException("Railway/city system pack mismatch.");
        TrafficOwner = new(pack, "system:traffic", "geometry:traffic-components-1");
        SlopeOwner = new(pack, "system:slope", "geometry:eight-cell-slope-1");
        Bindings = bindings.Take(4097).ToImmutableArray();
        if (Bindings.Length > 4096 || Bindings.Any(b => b is null || b.Reference is null || !Enum.IsDefined(b.Handler)) ||
            Bindings.Select(b => b.Reference).Distinct().Count() != Bindings.Length)
            throw new ArgumentException("Invalid railway handlers.");
        foreach (var b in Bindings)
        {
            b.Reference.Validate();
            if ((b.Handler == RailwayHandler.DummyCar) != (b.Colors > 0) || b.Colors > 256)
                throw new ArgumentException("Invalid dummy car binding.");
            if (b.IsRoadCar && b.Handler != RailwayHandler.Car ||
                (b.Handler == RailwayHandler.Stationary) != (b.Stationary != null) ||
                b.Stationary is {} type && (type.SizeX is < 1 or > 32 || type.SizeY is < 1 or > 32 || type.Height is < 1 or > 32 || type.Price < 0))
                throw new ArgumentException("Invalid stationary binding.");
            if (!terrain.Packs.Any(p => p.Id == b.Reference.PackId) || b.Reference == TrafficOwner || b.Reference == SlopeOwner ||
                b.Handler == RailwayHandler.Normal && b.Variant is not (>= 0 and < 12) ||
                b.Handler == RailwayHandler.Junction && b.Variant is not (>= 12 and < 28) ||
                b.Handler == RailwayHandler.Slope && b.Variant is not (>= 28 and < 60))
                throw new ArgumentException("Invalid railway binding.");
        }
        this.bindings = Bindings.ToFrozenDictionary(b => b.Reference);
        // Every DummyCar or road accessory the city catalog lists has a state binding of its kind.
        if (city != null && city.RoadExtensions.Any(e => e.Definitions.Any(d => !this.bindings.TryGetValue(d, out var b) || b.Handler != CityRoadExtension.Handler(e.SourceType))))
            throw new ArgumentException("Road extension catalog/binding mismatch.");
    }
    public RailwayBinding Resolve(DefinitionReference reference) => bindings.TryGetValue(reference, out var b)
        ? b : throw new ArgumentException("Unavailable railway definition/recipe.");
}

// Rail pattern is independent of subtype recipe, and is always a serialized P0 ID.
// Variant stores special art selection; tunnel alone carries its four-corner backup.
public sealed record RailComponent(DefinitionReference Definition, int Pattern, int Variant = 0,
    QuarterCorners? TerrainBackup = null, int Direction = 0, long? ControllerId = null);
public sealed record RoadComponent(DefinitionReference Definition, int Edges);
// Direction: pole axis, or the sprite index of a DummyCar (0 N–S, 1 E–W) or a
// RoadAccessory (0 E–W, 1 N–S, as RoadAccessoryContribution numbers them). Color is
// a DummyCar's colour variation and 0 for every other accessory.
public sealed record AccessoryComponent(DefinitionReference Definition, int Direction = 0, int Color = 0);
// Fleet car reference, not a second whole-voxel owner. Trusted P4 fixtures keep
// their separate explicit-handler contract until a canonical FleetGraph is used.
public sealed record CarComponent(DefinitionReference Definition, long TrainId, long CarId);
public sealed record TrafficComponents(RailComponent? Rail = null, RoadComponent? Road = null,
    AccessoryComponent? Accessory = null, CarComponent? Car = null, DefinitionReference? Platform = null);
public enum RailwayVoxelKind { Traffic, SlopeFiller, SlopeSupport, SlopeWall, Pier, Stationary }
public sealed record ConstructionCell(int State = 0, int Ground = 0, bool NeedsDoor = false);
// OwnerId resolves through the ONE combined SpatialIndex. Pier's supported owner
// is separate; its deletion never implicitly deletes that owner or its rail.
public sealed record RailwayVoxel(Location Position, long OwnerId, RailwayVoxelKind Kind,
    TrafficComponents? Traffic = null, DefinitionReference? Definition = null, int Sprite = 0,
    bool DrawGroundBelow = true, bool DrawGroundAbove = true, long? SupportedOwnerId = null, ConstructionCell? Construction = null);
public sealed record SlopeOwnership(long EntityId, Heading Climb);
