// Not in ExAV, where development never looks at roads: the owner-requested
// "Let the city build roads" rule (CityDevelopmentSettings.CityRoads). The street
// layout (station avenue, parallel main street, spacing, joining) follows ExAV's
// unused experiments/RoadSimulator (RoadExtender.cs, World.cs). Its growth loop,
// which paves the whole map, is replaced by demand from selected buildings, and
// the U and E shaped station streets are the owner's additions.
// Original authors, LGPL-2.1-or-later.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public sealed record CityRoadLeg(Location From, Location To, DefinitionReference Road);

// The layouts of a station's first streets, seen with the station below.
public enum CityStationStreets { T, U, E }

public static class CityRoads
{
    // Cells along each axis that a selected building may move to reach a road.
    public const int Reach = 6;
    // One extension, the spacing of parallel streets, and the vacant cells kept
    // clear ahead of a street that ends.
    public const int Block = 6;
    // Along a street, every this many cells stay clear for a side street, or
    // buildings would close the frontage and the network could never branch.
    public const int SideStreet = 12;
    // A station with no street this close on its side of the track gets its own.
    public const int StationRange = 8;
    public const int MainStreetArm = 6, MinimumMainStreet = 5;
    // The side streets of a U or E are one block long, or at least this.
    public const int MinimumSideStreet = 4;
    // Streets farther than this from a building are not extended towards it.
    public const int ExtensionRange = 40;
    // The search reaches a selected building again after three hours at the
    // earliest, so laying only in the first three allows one road a day.
    public const int LayingHours = 3;
    // Roads share the world's voxel limit with track. The city stops at a quarter
    // of it, and earlier once a quarter is all that is left for the player.
    public const int MaximumRoads = MixedWorld.MaximumObjects / 4;
    public const int MaximumVoxels = MixedWorld.MaximumObjects - MaximumRoads;
    private const int MaximumAttempts = 8, MaximumTracks = 2;
    // Bundled streets with sprites for every junction (road.dh and road.syosei).
    private const string TwoLane = "{7254CD19-38B1-42DB-84E3-88F9A5C88E42}", OneLane = "{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}";
    private static readonly ImmutableArray<Heading> Headings = [Heading.North, Heading.East, Heading.South, Heading.West];

    // ---- Siting ------------------------------------------------------------------
    // The nearest accepted position beside a street, by Manhattan distance and
    // then X and Y, or null. It draws no random number.
    public static Location? Beside(MixedWorld world, CitySelectedPlan plan)
    {
        var open = Kept(world, plan);
        var positions = from dx in Enumerable.Range(-Reach, 2 * Reach + 1)
                        from dy in Enumerable.Range(-Reach, 2 * Reach + 1)
                        orderby Math.Abs(dx) + Math.Abs(dy), dx, dy
                        select plan.Site with { X = plan.Site.X + dx, Y = plan.Site.Y + dy };
        foreach (var site in positions)
        {
            var moved = plan with { Site = site };
            if (!FacesStreet(world, moved) || Covers(moved, open)) continue;
            if (CityDevelopmentSearch.OutsideWorld(world.Terrain.Space, new(site, plan.SizeX, plan.SizeY, plan.Height))) continue;
            if (CityDevelopmentSearch.Fit(world, moved, CityHeat.Value(world, site)) == CityFit.Accepted) return site;
        }
        return null;
    }
    // Where no road can be laid the building keeps its own position, so the city
    // still grows there, unless it would close a street end.
    public static Location? Unserved(MixedWorld world, CitySelectedPlan plan) =>
        Covers(plan, Kept(world, plan)) ? null : plan.Site;

    // An orthogonal neighbour of the footprint, at its level, carries a street.
    public static bool FacesStreet(MixedWorld world, CitySelectedPlan plan)
    {
        var (x, y, z) = (plan.Site.X, plan.Site.Y, plan.Site.Z);
        for (var i = 0; i < plan.SizeX; i++)
            if (StreetAt(world, new(x + i, y - 1, z)) || StreetAt(world, new(x + i, y + plan.SizeY, z))) return true;
        for (var i = 0; i < plan.SizeY; i++)
            if (StreetAt(world, new(x - 1, y + i, z)) || StreetAt(world, new(x + plan.SizeX, y + i, z))) return true;
        return false;
    }

    // Track ballast is a road contribution in ExAV, but nobody can walk in from it.
    private static bool IsStreet(MixedWorld world, RoadComponent? road) =>
        road != null && world.City!.Profile.Road(road.Definition) is { Style: not "railballast" };
    private static bool StreetAt(MixedWorld world, Location p) => IsStreet(world, world.At(p)?.Traffic?.Road);

    private static bool Covers(CitySelectedPlan plan, HashSet<Location> cells) => cells.Any(c =>
        c.X >= plan.Site.X && c.X < plan.Site.X + plan.SizeX && c.Y >= plan.Site.Y && c.Y < plan.Site.Y + plan.SizeY);

    // The vacant, level cells kept for the network in range: one block ahead of
    // every street end and to both sides of it, beyond every corner, and beside a
    // straight street at every SideStreet-th column or row of the map.
    private static HashSet<Location> Kept(MixedWorld world, CitySelectedPlan plan)
    {
        const int margin = Reach + Block;
        var cells = new HashSet<Location>();
        for (var x = plan.Site.X - margin; x < plan.Site.X + plan.SizeX + margin; x++)
            for (var y = plan.Site.Y - margin; y < plan.Site.Y + plan.SizeY + margin; y++)
            {
                var end = new Location(x, y, plan.Site.Z);
                if (!StreetAt(world, end)) continue;
                // Road edges are heading bits (0, 2, 4, 6); an end has exactly one.
                var edges = world.At(end)!.Traffic!.Road!.Edges;
                // The corners of a U or E station street can go on in the same way,
                // which is how the streets of two stations meet.
                // The corners of a diagonal road end nothing: keeping six cells beyond
                // each of them would leave no frontage along it (STRETCH-DIAGONAL-ROADS).
                if (int.IsPow2(edges) || IsCorner(edges) && !IsStair(world, end, edges))
                    foreach (var way in Headings) if ((edges & Bit(way)) == 0) Keep(end, way);
                foreach (var side in new[] { Heading.North, Heading.East })
                {
                    if (edges != (Bit(side.Left90) | Bit(side.Right90)) || (side.Offset.X == 0 ? x : y) % SideStreet != 0) continue;
                    Keep(end, side); Keep(end, side.Opposite);
                }
            }
        return cells;

        void Keep(Location street, Heading heading)
        {
            for (var i = 1; i <= Block; i++)
            {
                var p = Step(street, heading, i);
                if (IsOpen(world, p)) cells.Add(p);
                else if (!IsTrack(world, p, heading)) break;
            }
        }
    }

    private static Location Step(Location p, Heading heading, int cells) =>
        p with { X = p.X + heading.Offset.X * cells, Y = p.Y + heading.Offset.Y * cells };
    private static int Bit(Heading heading) => 1 << heading.Index;
    private static bool IsCorner(int edges) => int.PopCount(edges) == 2 &&
        edges != (Bit(Heading.North) | Bit(Heading.South)) && edges != (Bit(Heading.East) | Bit(Heading.West));
    // One of a diagonal road's staircase of corners: a street it leads to turns
    // straight back the other way.
    private static bool IsStair(MixedWorld world, Location p, int edges) => Headings.Any(way =>
        (edges & Bit(way)) != 0 && world.At(Step(p, way, 1))?.Traffic?.Road is {} next && next.Edges == (0x55 & ~edges));
    private static bool IsLevel(MixedWorld world, Location p)
    {
        if (!world.Terrain.Space.ContainsVoxel(p) || p.Z < world.Terrain.WaterLevel) return false;
        var storage = world.Terrain.Space.ToStorage(p);
        return world.Terrain.Cell(storage.H, storage.V).Ground == p.Z;
    }
    private static bool IsOpen(MixedWorld world, Location p) => IsLevel(world, p) && world.Spatial.At(p).Entity == null;
    // Straight, bare track that a road along `heading` crosses at a right angle.
    private static bool IsTrack(MixedWorld world, Location p, Heading heading) => IsLevel(world, p) &&
        world.At(p)?.Traffic is { Rail: not null, Road: null, Accessory: null, Car: null, Platform: null } traffic &&
        TrafficLifecycle.HasCrossing(traffic with { Road = new(traffic.Rail.Definition, Bit(heading) | Bit(heading.Opposite)) });

    // ---- Laying ------------------------------------------------------------------
    public static bool CanLay(MixedWorld world, long stationId, CitySelectedPlan plan) => !Routes(world, stationId, plan).IsEmpty;

    // One street or one extension for a building that found no place beside a
    // street, as a private successor world, or null. The city pays: the player
    // is not charged. Like every road it is the player's to remove.
    public static MixedWorld? Lay(MixedWorld world, long stationId, CitySelectedPlan plan)
    {
        foreach (var route in Routes(world, stationId, plan).Take(MaximumAttempts))
        {
            var next = world;
            foreach (var leg in route)
            {
                var preview = RoadConstruction.Preview(new(next), leg.From, leg.To, leg.Road, false, default, charged: false);
                next = preview.Candidate?.World;
                if (next == null) break;
            }
            if (next != null) return next;
        }
        return null;
    }

    public static ImmutableArray<ImmutableArray<CityRoadLeg>> Routes(MixedWorld world, long stationId, CitySelectedPlan plan)
    {
        if (world.Voxels.Length >= MaximumVoxels || world.Voxels.Count(v => v.Traffic?.Road != null) >= MaximumRoads) return [];
        var roads = world.City!.Profile.Roads;
        var narrow = roads.FirstOrDefault(r => r.Reference.ContributionId == OneLane)?.Reference;
        var wide = roads.FirstOrDefault(r => r.Reference.ContributionId == TwoLane)?.Reference ?? narrow;
        narrow ??= wide;
        if (wide == null) return [];
        var station = world.Stations!.Building(stationId);
        var extensions = Extensions(world, plan.Site, narrow!);
        return Served(world, station) ? extensions : [..StationStreets(world, station, plan.Site, wide), ..extensions];
    }

    // Whether a street within StationRange of the station can be reached from it
    // without crossing track, other than on a street. One behind the platforms
    // does not count: it can seldom be extended across them, and this side of the
    // station would never get a street. Track above or below is not in the way.
    private static bool Served(MixedWorld world, StationBuilding station)
    {
        var size = world.Stations!.Profile.Resolve(station.Definition);
        var corner = station.Location;
        bool InRange(Location p) => p.X >= corner.X - StationRange && p.X < corner.X + size.SizeX + StationRange &&
            p.Y >= corner.Y - StationRange && p.Y < corner.Y + size.SizeY + StationRange;
        var streets = world.Voxels.Where(v => InRange(v.Position) && IsStreet(world, v.Traffic?.Road))
            .Select(v => v.Position with { Z = corner.Z }).ToHashSet();
        if (streets.Count == 0) return false;
        var seen = new HashSet<Location>();
        var open = new Queue<Location>(Fronts(world, station).Select(f => f.Start).Where(p => InRange(p) && seen.Add(p)));
        while (open.TryDequeue(out var p))
        {
            if (streets.Contains(p)) return true;
            if (world.At(p)?.Traffic?.Rail != null) continue;
            foreach (var way in Headings)
                if (Step(p, way, 1) is var next && InRange(next) && seen.Add(next)) open.Enqueue(next);
        }
        return false;
    }

    // The first streets of a station are shaped like a T, a U or an E. The T
    // stands on the station; the U and the E have their back along its front and
    // open away from it. The station's position picks the shape, so no random
    // number is drawn and nothing is saved; the others follow where it does not fit.
    private static IEnumerable<ImmutableArray<CityRoadLeg>> StationStreets(MixedWorld world, StationBuilding station, Location target, DefinitionReference road)
    {
        var shapes = Enum.GetValues<CityStationStreets>();
        var first = (int)Shape(station.Location);
        return Enumerable.Range(0, shapes.Length).SelectMany(i => shapes[(first + i) % shapes.Length] switch
        {
            CityStationStreets.T => Avenues(world, station, target, road),
            CityStationStreets.U => Combs(world, station, target, road, [-Block / 2, Block / 2]),
            _ => Combs(world, station, target, road, [-Block, 0, Block])
        });
    }

    // Mixes the coordinates, so that stations along one line differ.
    public static CityStationStreets Shape(Location station)
    {
        var hash = unchecked((uint)station.X * 73856093u ^ (uint)station.Y * 19349663u);
        return (CityStationStreets)((hash ^ hash >> 16) % 3);
    }

    // Every cell in front of a side of the station, with the way out from it.
    private static IEnumerable<(Heading Heading, Location Start)> Fronts(MixedWorld world, StationBuilding station)
    {
        var size = world.Stations!.Profile.Resolve(station.Definition);
        foreach (var heading in Headings)
        {
            var (dx, dy) = heading.Offset;
            for (var i = 0; i < (dx != 0 ? size.SizeY : size.SizeX); i++)
                yield return (heading, station.Location with
                {
                    X = station.Location.X + (dx > 0 ? size.SizeX : dx < 0 ? -1 : i),
                    Y = station.Location.Y + (dy > 0 ? size.SizeY : dy < 0 ? -1 : i)
                });
        }
    }

    // World.setStation: an avenue leaves the station and a main street crosses
    // its far end, normally four cells out. The longest main street wins, then
    // the usual distance, then the one nearest the building.
    private static IEnumerable<ImmutableArray<CityRoadLeg>> Avenues(MixedWorld world, StationBuilding station, Location target, DefinitionReference road)
    {
        var found = new List<(int Length, int Depth, int Distance, ImmutableArray<CityRoadLeg> Legs)>();
        int[] depths = [4, 3, 5, 2];
        foreach (var (heading, start) in Fronts(world, station))
        {
            var clear = 0;
            while (clear < depths.Max() && IsOpen(world, Step(start, heading, clear))) clear++;
            for (var d = 0; d < depths.Length; d++)
            {
                if (clear < depths[d]) continue;
                var corner = Step(start, heading, depths[d] - 1);
                Heading right = heading.Right90, left = heading.Left90;
                int a = 0, b = 0;
                while (a < MainStreetArm && IsOpen(world, Step(corner, right, a + 1))) a++;
                while (b < MainStreetArm && IsOpen(world, Step(corner, left, b + 1))) b++;
                if (a + b + 1 < MinimumMainStreet) continue;
                found.Add((a + b + 1, d, Distance(corner, target),
                    [new(start, corner, road), new(Step(corner, left, b), Step(corner, right, a), road)]));
            }
        }
        // LINQ ordering is stable, so equal streets keep heading and side order.
        return found.OrderByDescending(f => f.Length).ThenBy(f => f.Depth).ThenBy(f => f.Distance).Select(f => f.Legs);
    }

    // The U and the E: a street along the front of the station and side streets
    // of one length leaving it, `offsets` cells to the right of the station. They
    // are a block apart, like all parallel streets. The longest side streets win,
    // then the ones nearest the building.
    private static IEnumerable<ImmutableArray<CityRoadLeg>> Combs(MixedWorld world, StationBuilding station, Location target,
        DefinitionReference road, int[] offsets)
    {
        var found = new List<(int Length, int Distance, ImmutableArray<CityRoadLeg> Legs)>();
        foreach (var (heading, start) in Fronts(world, station))
        {
            var right = heading.Right90;
            if (!Enumerable.Range(offsets[0], offsets[^1] - offsets[0] + 1).All(i => IsOpen(world, Step(start, right, i)))) continue;
            var length = 0;
            while (length < Block && offsets.All(o => IsOpen(world, Step(Step(start, right, o), heading, length + 1)))) length++;
            if (length < MinimumSideStreet) continue;
            found.Add((length, Distance(Step(start, heading, length), target),
                [new(Ahead(Step(start, right, offsets[0]), heading.Left90), Ahead(Step(start, right, offsets[^1]), right), road),
                 ..offsets.Select(o => Step(start, right, o)).Select(p => new CityRoadLeg(p, Step(p, heading, length), road))]));
        }
        return found.OrderByDescending(f => f.Length).ThenBy(f => f.Distance).Select(f => f.Legs);

        // The back runs on to a street straight ahead within two blocks, usually
        // that of the next station on the line.
        Location Ahead(Location corner, Heading way)
        {
            for (var i = 1; i <= 2 * Block; i++)
            {
                var p = Step(corner, way, i);
                if (StreetAt(world, p)) return world.At(p)!.Traffic!.Rail == null ? p : corner;
                if (!IsOpen(world, p)) break;
            }
            return corner;
        }
    }

    private static int Distance(Location a, Location b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    // One block from an existing street towards the building. Best first: how
    // near it gets, preferring to continue a street or to join another one, and
    // avoiding level crossings. Player roads take part like any other.
    private static ImmutableArray<ImmutableArray<CityRoadLeg>> Extensions(MixedWorld world, Location target, DefinitionReference branch)
    {
        var streets = world.Voxels.Where(v => v.Position.Z == target.Z && Distance(v.Position, target) <= ExtensionRange &&
                IsStreet(world, v.Traffic?.Road))
            .OrderBy(v => v.Position.X).ThenBy(v => v.Position.Y).ToDictionary(v => v.Position, v => v.Traffic!);
        if (streets.Count == 0) return [];
        var now = streets.Keys.Min(p => Distance(p, target));
        var found = new List<(int Score, CityRoadLeg Leg)>();
        foreach (var (origin, traffic) in streets.OrderBy(s => s.Key.X).ThenBy(s => s.Key.Y))
        {
            if (traffic.Rail != null) continue; // never turn on a level crossing
            var road = traffic.Road!;
            foreach (var heading in Headings)
            {
                if ((road.Edges & Bit(heading)) != 0) continue;
                // The nearest this ray can come, before walking it.
                var (dx, dy) = heading.Offset;
                var along = (target.X - origin.X) * dx + (target.Y - origin.Y) * dy;
                var beside = Math.Abs((target.X - origin.X) * dy) + Math.Abs((target.Y - origin.Y) * dx);
                if (beside + Math.Abs(along - Math.Clamp(along, 1, 2 * Block)) > now) continue;
                var (length, joins, crossings) = Walk(world, streets, origin, heading);
                if (length == 0) continue;
                var near = beside + Math.Abs(along - Math.Clamp(along, 1, length));
                if (near > now) continue;
                // Doubled, to keep the halves exact.
                var score = 2 * near - (road.Edges == Bit(heading.Opposite) ? 3 : 0) - (joins ? 2 : 0) + 6 * crossings;
                if (score >= 2 * (now - 1)) continue;
                var straight = (road.Edges & Bit(heading.Opposite)) != 0;
                found.Add((score, new(origin, Step(origin, heading, length), straight ? road.Definition : branch)));
            }
        }
        return [..found.OrderBy(f => f.Score).Select(f => ImmutableArray.Create(f.Leg))];
    }

    // How far a street can run from `origin`: one block, or up to two when that
    // joins the street ahead. It may cross one line of one or two tracks. Zero
    // when it would run closer than a block to a parallel street (RoadExtender's
    // min_length rule) or is too short to be worth building.
    private static (int Length, bool Joins, int Crossings) Walk(MixedWorld world, Dictionary<Location, TrafficComponents> streets,
        Location origin, Heading heading)
    {
        int length = 0, crossings = 0, tracks = 0, crossed = 0;
        for (var i = 1; i <= 2 * Block; i++)
        {
            var p = Step(origin, heading, i);
            if (streets.TryGetValue(p, out var ahead))
                return i > 1 && ahead.Rail == null ? (i, true, crossings) : (0, false, 0);
            var track = IsTrack(world, p, heading);
            if (!track && !IsOpen(world, p)) break;
            if (track)
            {
                if (tracks == 0 && ++crossings > 1 || ++tracks > MaximumTracks) break;
            }
            else tracks = 0;
            for (var k = 1; k < Block; k++)
                foreach (var side in new[] { heading.Left90, heading.Right90 })
                    if (streets.TryGetValue(Step(p, side, k), out var other) &&
                        (other.Road!.Edges & (Bit(heading) | Bit(heading.Opposite))) != 0) return (0, false, 0);
            if (track) continue;
            // Beyond one block only a join counts, or the far side of a track.
            if (length < Block) (length, crossed) = (i, crossings);
            if (length >= Block && !Enumerable.Range(1, Block).Any(j => streets.ContainsKey(Step(p, heading, j)))) break;
        }
        return length < 3 ? (0, false, 0) : (length, false, crossed);
    }
}
