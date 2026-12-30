using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        private sealed class RailwayPart
        {
            public readonly Dictionary<Location, RailwayVoxel> Voxels = [];
            public readonly List<SpatialEntity> Entities = [];
            public readonly List<SlopeOwnership> Slopes = [];
            public readonly Dictionary<Location, QuarterCorners> TunnelBackups = [];
            /// <summary>The port traffic owner of each legacy traffic voxel and rail road (by source ID).</summary>
            public readonly Dictionary<int, long> Owners = [];
            public SpeedLimits? SpeedLimits;
            public TrainSignals? Signals;
        }

        private static readonly Footprint Transparent = new([new(new(0, 0, 0), true)]);

        private RailwayBinding Binding(Func<RailwayBinding, bool> predicate, string what) =>
            profile.Bindings.Where(predicate).Take(2).ToArray() is [var b] ? b : throw new ArgumentException($"the profile binds no single {what}");

        private RailwayBinding Pattern(int pattern) => Binding(b => b.Handler is RailwayHandler.Normal or RailwayHandler.Junction or RailwayHandler.Slope && b.Variant == pattern,
            $"rail pattern {pattern}");

        // Every TrafficVoxel is its own owner (RailwayProfile.TrafficOwner), and a slope's eight voxels
        // share its SlopeEntity. Special rails keep their ExAV art index as the port's variant (the port's
        // construction computes the same index). Piers, slope fillers and supports are rebuilt from the
        // owner they support, as the port builds them; the ExAV derived voxels must sit where the port
        // would put them.
        private RailwayPart Railway(TerrainPart terrain)
        {
            var part = new RailwayPart();
            var slopeRails = new Dictionary<int, List<(LegacyTrafficVoxel Voxel, LegacyRail Rail)>>();
            var platforms = w.Platforms.ToDictionary(p => p.SourceId);
            var crossing = profile.Bindings.Where(b => b.Handler == RailwayHandler.Crossing).Select(b => b.Reference).ToHashSet();

            foreach (var t in w.Traffic)
            {
                var p = L(t.Location);
                RailComponent? rail = null;
                DefinitionReference? platformArt = null;
                if (t.Rail is { } r)
                {
                    if (r.Kind == LegacyRailKind.Slope)
                    {
                        var slope = r.SlopeEntityId ?? throw new ArgumentException($"slope rail {r.SourceId} has no slope entity");
                        if (!slopeRails.TryGetValue(slope, out var list)) slopeRails[slope] = list = [];
                        list.Add((t, r));
                        continue;
                    }
                    (rail, platformArt) = Rail(t, r, platforms, part);
                }
                var road = t.Road is { } road0 ? Road(t, road0) : null;
                AccessoryComponent? accessory = t.Accessory is { Kind: not LegacyAccessoryKind.RailroadCrossing } a ? Accessory(t, a) : null;
                var traffic = new TrafficComponents(rail, road, accessory, null, platformArt);
                // RRCrossing has no contribution: TrafficVoxel.onModified creates it from rail and road. A
                // dummy car or road accessory keeps its slot (STRETCH-ROAD-CARS: ExAV drew no crossing under it).
                if (traffic.Accessory is not { } parked || !TrafficLifecycle.IsRoadDecoration(profile.Resolve(parked.Definition).Handler))
                    traffic = TrafficLifecycle.Refresh(profile, traffic);
                if (t.Accessory is { Kind: LegacyAccessoryKind.RailroadCrossing } && (traffic.Accessory is null || !crossing.Contains(traffic.Accessory.Definition)))
                    Note(LegacyPortNoteKind.UnrepresentedState, t.Accessory.SourceId, t.Location, "railroad crossing without a crossing rail and road: not rebuilt");
                if (traffic.Rail is null && traffic.Road is null && traffic.Accessory is null)
                    throw new ArgumentException($"traffic voxel {t.SourceId} at {t.Location} is empty");
                var id = Allocate(t.SourceId);
                if (t.Rail is { } rr) part.Owners[rr.SourceId] = id;
                part.Entities.Add(new(id, 0, profile.TrafficOwner, p, Transparent, true, false, 0));
                part.Voxels.Add(p, new(p, id, RailwayVoxelKind.Traffic, traffic));
            }

            foreach (var (entity, rails) in slopeRails.OrderBy(s => s.Key)) Slope(entity, rails, terrain, part);

            foreach (var d in w.DerivedVoxels.Where(d => d.Kind == LegacyVoxelKind.BridgePier)) Pier(d, terrain, part);
            foreach (var d in w.DerivedVoxels.Where(d => d.Kind is LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport))
                if (!part.Voxels.TryGetValue(L(d.Location), out var rebuilt) || rebuilt.Kind == RailwayVoxelKind.Traffic || !Identities.TryGetValue(d.OwnerId, out var o) || rebuilt.OwnerId != o)
                    throw new ArgumentException($"slope voxel {d.SourceId} at {d.Location} is not where its slope puts it");

            if (w.SpeedLimit is { } limits)
            {
                ImmutableArray<Location> Locations(IReadOnlyList<LegacyLocation> list) => [.. list.Select(L).Where(p =>
                {
                    if (part.Voxels.TryGetValue(p, out var v) && v.Traffic is not null) return true;
                    Note(LegacyPortNoteKind.UnrepresentedState, limits.SourceId, null, $"speed limit at {p} has no traffic voxel");
                    return false;
                })];
                var speed = new SpeedLimits(Locations(limits.Low), Locations(limits.Medium), Locations(limits.Fast));
                part.SpeedLimits = speed.Locations.Any() ? speed : null;
            }
            if (w.SignalLinks is { } holder)
            {
                var rails = w.Traffic.Where(t => t.Rail is not null).ToDictionary(t => t.Rail!.SourceId, t => L(t.Location));
                Location? End(int id, RailwayHandler handler) => rails.TryGetValue(id, out var p) && part.Voxels[p].Traffic?.Rail is { } rail &&
                    profile.Resolve(rail.Definition).Handler == handler ? p : null;
                var links = new List<SignalLink>();
                foreach (var (signalId, pointId) in holder.Links)
                    if (End(signalId, RailwayHandler.PassMonitorSignal) is { } signal && End(pointId, RailwayHandler.MonitoringPoint) is { } point) links.Add(new(signal, point));
                    else Note(LegacyPortNoteKind.UnrepresentedState, holder.SourceId, null, $"link of signal {signalId} and monitoring point {pointId} lost an end");
                if (links.Count > 0) part.Signals = TrainSignals.Empty with { Links = TrainSignals.Sorted(links) };
            }
            return part;
        }

        private (RailComponent Rail, DefinitionReference? Platform) Rail(LegacyTrafficVoxel t, LegacyRail r, Dictionary<int, LegacyPlatform> platforms, RailwayPart part)
        {
            var pattern = r.Pattern.Id;
            var (a, _) = pattern < 12 ? NormalRailPatterns.Ports[pattern] : (-1, -1);
            switch (r.Kind)
            {
                case LegacyRailKind.Single:
                case LegacyRailKind.Junction:
                case LegacyRailKind.Passageway:
                    return (new(Pattern(pattern).Reference, pattern), null);
                case LegacyRailKind.Bridge:
                    // BridgeRail.pictureIndex: ElevatedRailwayConstruction computes the same index (axis, mode).
                    return (new(Binding(b => b.Handler == RailwayHandler.Bridge, "bridge").Reference, pattern, r.PictureIndex ?? 0, Direction: a), null);
                case LegacyRailKind.SteelSupported:
                    // StealSupportedRailContributionImpl draws by axis: the port's girder variant.
                    return (new(Binding(b => b.Handler == RailwayHandler.Girder, "girder").Reference, pattern, (a % 4) switch { 0 => 3, 1 => 1, 2 => 0, _ => 2 }, Direction: a), null);
                case LegacyRailKind.Garage:
                    return (new(Binding(b => b.Handler == RailwayHandler.Garage, "garage").Reference, pattern, r.PictureIndex ?? (a % 4 == 0 ? 1 : 0), Direction: a), null);
                case LegacyRailKind.Tunnel:
                {
                    var hs = r.TunnelHeights ?? throw new ArgumentException($"tunnel {r.SourceId} has no terrain backup");
                    var backup = new QuarterCorners(hs[0], hs[1], hs[2], hs[3]);
                    part.TunnelBackups[L(t.Location)] = backup;
                    return (new(Binding(b => b.Handler == RailwayHandler.Tunnel, "tunnel").Reference, pattern, r.PictureIndex ?? (a % 4 == 0 ? 1 : 0), backup,
                        r.TunnelSide?.Index ?? a), null);
                }
                case LegacyRailKind.Signal:
                {
                    var signal = definitions.Signal(Resolve(r.SignalContribution!)) ?? throw new ArgumentException($"signal {r.SignalContribution} has no port binding");
                    return (new(signal.Reference, pattern, Direction: r.SignalDirection?.Index ?? a), null);
                }
                case LegacyRailKind.PlatformLane:
                {
                    var platform = platforms[r.PlatformId ?? throw new ArgumentException($"lane {r.SourceId} has no platform")];
                    var stations = profile.Stations ?? throw new ArgumentException("the profile binds no stations");
                    var art = platform.Kind == LegacyPlatformKind.Thin
                        ? stations.ThinRecipe(new(platform.Direction.Index), ThinRoof(platform, r.LaneIndex ?? 0))
                        : stations.Recipe(StationArtKind.Yard, 0);
                    return (new(Pattern(pattern).Reference, pattern), art.Reference);
                }
                default:
                    throw new ArgumentException($"rail kind {r.Kind} has no port rule");
            }
        }

        /// <summary>A thin platform's roof: the port derives the lane roof from the platform's roof flag
        /// and the lane's index (ThinPlatform draws the roof over the middle half).</summary>
        private bool ThinRoof(LegacyPlatform p, int index) => ThinHasRoof(p) && index >= p.Length / 4 && index < p.Length - p.Length / 4;
        private bool ThinHasRoof(LegacyPlatform p) => w.Traffic.Any(t => t.Rail is { Kind: LegacyRailKind.PlatformLane, HasRoof: true } r && r.PlatformId == p.SourceId);

        private RoadComponent Road(LegacyTrafficVoxel t, LegacyRoad road)
        {
            var d = definitions.RoadDefinition(Resolve(road.Contribution!)) ?? throw new ArgumentException($"road {road.Contribution} has no port binding");
            // RoadPattern.dirs: one bit per cardinal direction (N=1, E=2, S=4, W=8), the source mask.
            return new(d.Reference, CityRoadDefinition.Edges(road.Directions));
        }

        private AccessoryComponent Accessory(LegacyTrafficVoxel t, LegacyAccessory a)
        {
            var r = Resolve(a.Contribution!);
            return a.Kind switch
            {
                // ElectricPole.index is the pole's axis (0 or 1).
                LegacyAccessoryKind.ElectricPole => new((definitions.Rail(r, RailwayHandler.Pole) ?? throw new ArgumentException($"pole {a.Contribution} has no port binding")).Reference,
                    a.Index ?? 0),
                // DummyCar.index is its sprite (0 N–S, 1 E–W) and color its colour variation (STRETCH-ROAD-CARS).
                LegacyAccessoryKind.ParkedCar => new((definitions.Rail(r, RailwayHandler.DummyCar) ?? throw new ArgumentException($"parked car {a.Contribution} has no port binding")).Reference,
                    a.Index ?? 0, a.Color ?? 0),
                // RoadAccessory.index is its sprite (0 E–W, 1 N–S).
                LegacyAccessoryKind.RoadAccessory => new((definitions.Rail(r, RailwayHandler.RoadAccessory) ?? throw new ArgumentException($"road accessory {a.Contribution} has no port binding")).Reference,
                    a.Index ?? 0),
                _ => throw new ArgumentException($"accessory {a.Kind} has no port binding"),
            };
        }

        // SlopeRailRoad: four rails of one SlopeEntity, levels 0–3 along the climb; the pair voxels are a
        // filler above the lower two and a support (or underground wall) below the upper two.
        private void Slope(int entity, List<(LegacyTrafficVoxel Voxel, LegacyRail Rail)> rails, TerrainPart terrain, RailwayPart part)
        {
            if (rails.Count != 4) throw new ArgumentException($"slope {entity} has {rails.Count} rails");
            var climbIndex = rails[0].Rail.Pattern.ClimbDirection ?? throw new ArgumentException($"slope {entity} has no climb direction");
            var climb = new Heading(climbIndex);
            var ordered = rails.OrderBy(x => (x.Rail.Pattern.Id - 28) % 4).ToArray();
            if (ordered.Select((x, i) => (x.Rail.Pattern.Id - 28) % 4 == i && x.Rail.Pattern.ClimbDirection == climbIndex).Any(ok => !ok))
                throw new ArgumentException($"slope {entity} rails are not the four levels of one climb");
            var @base = L(ordered[0].Voxel.Location);
            var id = Allocate(entity);
            var members = new List<RailwayVoxel>();
            var pierBinding = Binding(b => b.Handler == RailwayHandler.Pier && b.Variant == (climb.Index is 0 or 2 ? 0 : 1), "slope pier");
            for (var i = 0; i < 4; i++)
            {
                var (voxel, rail) = ordered[i];
                var p = L(voxel.Location);
                var column = @base;
                for (var j = 0; j < i; j++) column = column.Move(climb);
                if (p != column with { Z = @base.Z + i / 2 }) throw new ArgumentException($"slope {entity} rail {i} at {voxel.Location} is off its column");
                var pattern = rail.Pattern.Id;
                var underground = pattern >= 44;
                Identities[voxel.SourceId] = id;
                part.Owners[rail.SourceId] = id;
                members.Add(new(p, id, RailwayVoxelKind.Traffic, new(new RailComponent(Pattern(pattern).Reference, pattern))));
                var ground = terrain.Cells[Index(column)].Ground;
                var pair = column with { Z = @base.Z + 1 - i / 2 };
                var kind = i < 2 ? RailwayVoxelKind.SlopeFiller : underground ? RailwayVoxelKind.SlopeWall : RailwayVoxelKind.SlopeSupport;
                var support = i < 2 ? null : Binding(b => b.Handler == (underground ? RailwayHandler.SlopeWall : RailwayHandler.SlopeSupport) && b.Variant == climb.Index + i - 2, "slope support");
                members.Add(new(pair, id, kind, Definition: support?.Reference, Sprite: i < 2 ? 0 : climb.Index + i - 2,
                    DrawGroundBelow: !(i < 2 && ground >= pair.Z), DrawGroundAbove: !(i >= 2 && ground >= pair.Z + 1)));
            }
            part.Entities.Add(new(id, 0, profile.SlopeOwner, @base,
                new(members.Select(v => new VoxelMember(new(v.Position.X - @base.X, v.Position.Y - @base.Y, v.Position.Z - @base.Z), true))), true, false, 0));
            foreach (var m in members)
                if (!part.Voxels.TryAdd(m.Position, m)) throw new ArgumentException($"slope {entity} overlaps {m.Position}");
            part.Slopes.Add(new(id, climb));
            _ = pierBinding;
        }

        private int Index(Location p) { var s = space.ToStorage(p); return s.V * w.Size.X + s.H; }

        // BridgePierVoxel: under a slope column the slope's pier, under a bridge the bridge's pier art
        // (top piece directly below the rail), otherwise the default pier (ElevatedRailwayConstruction,
        // SlopeRailwayConstruction and NormalRailwayConstruction elect the same styles).
        private void Pier(LegacyDerivedVoxel d, TerrainPart terrain, RailwayPart part)
        {
            var p = L(d.Location);
            if (!Identities.TryGetValue(d.OwnerId, out var owner)) throw new ArgumentException($"pier {d.SourceId} supports nothing in the world");
            var supported = part.Voxels.Values.Where(v => v.OwnerId == owner && v.Traffic?.Rail is not null && v.Position.X == p.X && v.Position.Y == p.Y && v.Position.Z > p.Z)
                .OrderBy(v => v.Position.Z).FirstOrDefault() ?? throw new ArgumentException($"pier {d.SourceId} at {d.Location} has no rail above it");
            RailwayBinding binding;
            if (part.Slopes.FirstOrDefault(s => s.EntityId == owner) is { } slope)
                binding = Binding(b => b.Handler == RailwayHandler.Pier && b.Variant == (slope.Climb.Index is 0 or 2 ? 0 : 1), "slope pier");
            else if (profile.Resolve(supported.Traffic!.Rail!.Definition).Handler == RailwayHandler.Bridge)
            {
                var axis = NormalRailPatterns.Ports[supported.Traffic.Rail.Pattern].A is 2 or 6 ? 0 : 2;
                var n = p.Z == supported.Position.Z - 1 ? axis : axis + 1;
                binding = Binding(b => b.Handler == RailwayHandler.Pier && b.Reference.ContributionId == $"system:bridge-pier/{n}", "bridge pier");
            }
            else binding = Binding(b => b.Handler == RailwayHandler.Pier && b.Reference.ContributionId == "system:pier", "pier");
            var id = Allocate(d.SourceId);
            part.Entities.Add(new(id, 0, binding.Reference, p, Transparent, true, false, 0));
            if (!part.Voxels.TryAdd(p, new(p, id, RailwayVoxelKind.Pier, Definition: binding.Reference, Sprite: binding.Variant, SupportedOwnerId: owner)))
                throw new ArgumentException($"pier {d.SourceId} overlaps {d.Location}");
        }
    }
}
