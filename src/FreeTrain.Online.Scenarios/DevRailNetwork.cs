using System.Collections.Immutable;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Scenarios;

// One branch line: its diverging and merging junctions, its stations (the
// terminal first) and the timetable controller that sends its trains into it.
public sealed record DevBranch(Location Diverge, Location Merge, IReadOnlyList<Location> Stations, long ControllerId);

public sealed record DevNetwork(MixedSessionState Session, IReadOnlyList<Location> StationCells,
    IReadOnlyList<DevBranch> Branches, int Trains, int MainTrains, int TrainLength, int RailCells);

// The developer worlds' railway, laid out after the ExAV sample world
// (データ０１.ftgd by ホリタケ, 2009): a double-track main line zigzagging
// across the map with a station at every jog, and branch loops that leave and
// rejoin it at junctions, each with a terminal station.
// Every track is one-way, so trains never meet head-on: the main line is one
// closed loop (top track eastbound on screen, bottom track westbound, joined by
// a hairpin at each end) and every branch is a loop that rejoins its own track
// downstream. Main-line trains run under the Simple controller, which keeps
// straight at every junction; each branch line's trains run under a timetable
// controller whose only setting curves them into the branch.
// Platforms are as long as the trains, so every train stops at every platform.
public static class DevRailNetwork
{
    // Branch geometry: BranchLead cells east from the turnout, then for each
    // rise that many diagonal cells up and a cardinal segment east, BranchAcross
    // cells across, and the same back down with the segments southward. The top
    // eastbound segment holds the terminal; every lower pair holds a stop on each
    // leg. A branch spans BranchLead + rises × segment + BranchAcross cells of its
    // main-line run.
    const int BranchLead = 1, BranchAcross = 2;

    // Runs: the main line's diagonal runs between stops; Branches: the runs that
    // carry a branch (odd runs, which lie on the line's upper level).
    sealed record Layout(int Size, int Levels, int TrainLength, int StartH, int StartV, int[] Runs,
        int[] Branches, int[] BranchRises, int MainTrains, int TrainsPerBranch);

    static Layout For(string mode) => mode switch
    {
        "small" => new(64, 16, 4, 5, 30, [6, 12, 6, 12, 6], [1, 3], [6], 4, 2),
        "medium" => new(128, 32, 8, 9, 62, [6, 16, 10, 16, 10, 16, 6], [1, 3, 5], [16], 6, 2),
        "large" => new(256, 32, 8, 9, 190, [6, 26, 10, 26, 10, 26, 10, 26, 10, 26, 6], [1, 3, 5, 7, 9], [30, 30], 12, 4),
        _ => throw new ArgumentException("Unknown developer network.", nameof(mode))
    };

    static readonly Heading N = Heading.North, NE = Heading.NorthEast, E = Heading.East, SE = Heading.SouthEast,
        S = Heading.South, SW = Heading.SouthWest, W = Heading.West;

    static Location Step(Location p, Heading d, int n) => new(p.X + d.Offset.X * n, p.Y + d.Offset.Y * n, p.Z);
    // The bottom track is the top track moved two cells south-west (screen down).
    static Location Down(Location p) => new(p.X - 2, p.Y + 2, p.Z);

    static List<Location> Vertices(Location start, IEnumerable<(Heading D, int N)> moves)
    {
        var result = new List<Location> { start };
        foreach (var (d, n) in moves) result.Add(Step(result[^1], d, n));
        return result;
    }

    // Travel-order cells of a polyline, each vertex once.
    static List<Location> Cells(IReadOnlyList<Location> vertices)
    {
        var cells = new List<Location> { vertices[0] };
        for (int i = 1; i < vertices.Count; i++) cells.AddRange(RailwayTopology.Route(vertices[i - 1], vertices[i]).Skip(1));
        return cells;
    }

    // seed seeds the session's random streams, as the capacity scenes' does.
    public static DevNetwork Build(string mode, int seed = CapacityCityScene.Seed, CancellationToken cancel = default)
    {
        var layout = For(mode);
        int h = layout.Size, v = layout.Size, length = layout.TrainLength, segment = length + 2;
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Developer network " + mode, new(h, v, layout.Levels), 0);
        var space = new WorldSpace(h, v, layout.Levels);
        var terrain = new TerrainWorld(TerrainProfiles.Bundled, request.Name, request.Dimensions, 0,
            Enumerable.Repeat(new TerrainCell(2, TerrainSurface.Cut), h * v).ToImmutableArray(), new(1, []), []);
        var state = new MixedConstructionState(MixedWorld.FromTerrain(RailwayProfiles.Bundled, terrain), new());
        void Rail(Location from, Location to)
        {
            cancel.ThrowIfCancellationRequested();
            var plan = NormalRailwayConstruction.PreviewBuild(state.World, from, to);
            if (!plan.Legal) throw new InvalidOperationException($"Developer network rail {from} {to}: {plan.Reason}");
            state = NormalRailwayConstruction.Apply(state, plan, new(0));
        }
        void Polyline(IReadOnlyList<Location> vertices) { for (int i = 1; i < vertices.Count; i++) Rail(vertices[i - 1], vertices[i]); }

        // ---- Main line: zigzag top track, hairpin, its copy back, hairpin ----------
        // Stops alternate E and S segments so the line climbs and returns.
        var top = new List<(Heading D, int N)>();
        var runStarts = new List<int>();
        var stopMoves = new List<int>();
        for (int r = 0; r < layout.Runs.Length; r++)
        {
            if (r > 0) { stopMoves.Add(top.Count); top.Add((r % 2 == 1 ? E : S, segment)); }
            runStarts.Add(top.Count); top.Add((SE, layout.Runs[r]));
        }
        var start = space.ToLocation(new(layout.StartH, layout.StartV, 2));
        var topVertices = Vertices(start, top);
        var bottomMoves = top.AsEnumerable().Reverse().Select(m => (m.D.Opposite, m.N));
        var loop = Vertices(start, top.Concat([(S, 1), (SW, 1), (W, 1)]).Concat(bottomMoves).Concat([(N, 1), (NE, 1), (E, 1)]));
        if (loop[^1] != start) throw new InvalidOperationException("Developer main line does not close.");
        Polyline(loop);
        var mainCells = Cells(loop); mainCells.RemoveAt(mainCells.Count - 1);

        // ---- Branch loops: diverge at J1, rejoin downstream at J2 --------------------
        // Each rises from the top track (eastbound, screen up) and turns clockwise:
        // the map's rows below the main line are past the train border.
        var rises = layout.BranchRises;
        int across = BranchLead + rises.Length * segment + BranchAcross;
        // Each branch's stops, the terminal first: a platform and its station
        // inside the loop (right of travel).
        var branchSites = new List<(Location J1, Location J2, List<(Location Platform, Heading Direction, Location Station)> Stops)>();
        foreach (var run in layout.Branches)
        {
            if (layout.Runs[run] < across + 2) throw new InvalidOperationException("Developer branch run too short.");
            var j1 = Step(topVertices[runStarts[run]], SE, (layout.Runs[run] - across) / 2);
            var moves = new List<(Heading D, int N)> { (E, BranchLead) };
            foreach (var rise in rises) { moves.Add((NE, rise)); moves.Add((E, segment)); }
            moves.Add((SE, BranchAcross));
            foreach (var rise in rises.Reverse()) { moves.Add((S, segment)); moves.Add((SW, rise)); }
            moves.Add((S, BranchLead));
            var vertices = Vertices(j1, moves);
            var j2 = vertices[^1];
            if (j2 != Step(j1, SE, across)) throw new InvalidOperationException("Developer branch does not rejoin.");
            Polyline(vertices);
            var stops = new List<(Location Platform, Heading Direction, Location Station)>();
            void Stop(int move)
            {
                var d = moves[move].D; var first = Step(vertices[move], d, 1);
                stops.Add((first, d, Step(Step(first, d, length / 2), d.Right90, 2)));
            }
            // The top eastbound segment is the terminal, its southbound partner bare.
            Stop(2 * rises.Length);
            for (int m = 0; m < moves.Count; m++)
                if (moves[m].D.IsCardinal && moves[m].N == segment && m != 2 * rises.Length && m != 2 * rises.Length + 2) Stop(m);
            branchSites.Add((j1, j2, stops));
        }
        var rails = state.World.Voxels.Count(x => x.Traffic?.Rail != null);
        ValidateGraph(state.World);
        // Trains leave the map at its train border (low storage rows at each level)
        // and come back reversed, which a one-way network cannot take.
        if (state.World.Voxels.Any(x => x.Traffic?.Rail != null && state.World.Terrain.IsTrainBorder(x.Position)))
            throw new InvalidOperationException("Developer network reaches the train border.");

        // Reopen through the save so the world binds the server's active profile
        // (the composed profile when optional packs are enabled), as the capacity
        // scenes do; stations, the fleet and the city are built on the opened world.
        var built = new MixedSessionState(state, TerrainProvenance.From(request), revision: state.World.Revision);
        var opened = SaveCodec.ReadWorld(SaveCodec.Write(built), TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        var world = opened.World.EnableFleet(opened.World.Profile.FleetProfile!);
        var s = new MixedSessionState(new(world, opened.Construction.Accounts), opened.Provenance,
            clock: new(CapacityCityScene.BuildMinute, 0, []), random: new RandomStreams(seed).Capture(), revision: world.Revision);

        // ---- Stations: one per main-line stop (both tracks) and per branch stop --------
        // Each site: the 1x1 cell two cells from its track, and its platforms.
        var sites = new List<(Location At, (Location Position, Heading Direction)[] Platforms)>();
        foreach (var move in stopMoves)
        {
            var d = top[move].D;
            var first = Step(topVertices[move], d, 1);
            // Outside the loop (left of travel), two cells from the top track.
            sites.Add((Step(Step(first, d, length / 2), d.Left90, 2), [(first, d), (Down(first), d)]));
        }
        // Each branch's sites, its terminal first.
        var branchSiteIndices = branchSites.Select(_ => new List<int>()).ToArray();
        for (int b = 0; b < branchSites.Count; b++) { branchSiteIndices[b].Add(sites.Count); sites.Add((branchSites[b].Stops[0].Station, [(branchSites[b].Stops[0].Platform, E)])); }
        for (int b = 0; b < branchSites.Count; b++)
            foreach (var stop in branchSites[b].Stops.Skip(1)) { branchSiteIndices[b].Add(sites.Count); sites.Add((stop.Station, [(stop.Platform, stop.Direction)])); }
        // A platform takes the lowest-numbered station within StationHostConnections.Range
        // (X/Y) of it, so a building reaches only its own site's platforms.
        (int X0, int Y0, int X1, int Y1) Reach((Location Position, Heading Direction) p)
        {
            var end = Step(p.Position, p.Direction, length);
            const int r = StationHostConnections.Range;
            return (Math.Min(p.Position.X, end.X) - r, Math.Min(p.Position.Y, end.Y) - r, Math.Max(p.Position.X, end.X) + r, Math.Max(p.Position.Y, end.Y) + r);
        }
        var reach = sites.Select(x => x.Platforms.Select(Reach).ToArray()).ToArray();
        static bool In((int X0, int Y0, int X1, int Y1) r, Location c) => c.X >= r.X0 && c.X <= r.X1 && c.Y >= r.Y0 && c.Y <= r.Y1;
        // Station families (one name, its orientations) in a seeded order, one per site.
        var catalog = s.World.Profile.Stations!.Definitions;
        var order = new Random(seed);
        var families = catalog.GroupBy(d => d.Name, StringComparer.Ordinal).Select(g => g.ToArray()).OrderBy(_ => order.Next()).ToArray();
        var fallback = catalog.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1);
        StationBuildingPlan? Fit(int site, StationDefinition d)
        {
            var (at, _) = sites[site];
            // Anchors nearest the site cell first, by the footprint's centre.
            var anchors = new List<(int Distance, Location Anchor)>();
            int r = Math.Max(d.SizeX, d.SizeY) + 2;
            for (int x = at.X - r; x <= at.X + r; x++) for (int y = at.Y - r; y <= at.Y + r; y++)
            {
                int cx = 2 * x + d.SizeX - 1 - 2 * at.X, cy = 2 * y + d.SizeY - 1 - 2 * at.Y;
                anchors.Add((cx * cx + cy * cy, new(x, y, 2)));
            }
            foreach (var (_, a) in anchors.OrderBy(c => c.Distance).ThenBy(c => c.Anchor.Y).ThenBy(c => c.Anchor.X))
            {
                var cells = new List<Location>();
                for (int x = 0; x < d.SizeX; x++) for (int y = 0; y < d.SizeY; y++) cells.Add(new(a.X + x, a.Y + y, 2));
                if (!reach[site].Any(q => cells.Any(c => In(q, c)))) continue;
                if (reach.Where((_, other) => other != site).Any(o => o.Any(q => cells.Any(c => In(q, c))))) continue;
                // A clear cell round the building: no track, station or other object touches it.
                bool clear = true;
                for (int x = -1; x <= d.SizeX && clear; x++) for (int y = -1; y <= d.SizeY && clear; y++)
                {
                    var c = new Location(a.X + x, a.Y + y, 2);
                    clear = space.ContainsHorizontal(c) && s.World.Spatial.At(c).Entity == null && s.World.At(c) == null;
                }
                if (!clear) continue;
                var plan = StationBuildingConstruction.Preview(s.World, a, d.Reference);
                if (plan.Legal) return plan;
            }
            return null;
        }
        var stationCells = new List<Location>();
        for (int site = 0; site < sites.Count; site++)
        {
            cancel.ThrowIfCancellationRequested();
            StationBuildingPlan? plan = null;
            for (int f = 0; f < families.Length && plan == null; f++)
                foreach (var d in families[(site + f) % families.Length])
                    if ((plan = Fit(site, d)) != null) break;
            plan ??= Fit(site, fallback) ?? throw new InvalidOperationException($"No room for developer station {sites[site].At}.");
            s = StationBuildingConstruction.Commit(s, plan);
            var id = s.World.Stations!.Buildings[^1].Id;
            stationCells.Add(s.World.Stations.Buildings[^1].Location);
            foreach (var (p, d) in sites[site].Platforms)
            {
                var platform = ThinPlatformConstruction.Preview(s.World, p, d, length, true);
                if (!platform.Legal) throw new InvalidOperationException($"Developer platform {p}: {platform.Reason}");
                s = ThinPlatformConstruction.Commit(s, platform);
                if (s.World.Stations!.Platforms[^1].HostId != id) throw new InvalidOperationException($"Developer platform {p} has another host.");
            }
        }

        // ---- Fleet: main-line and branch-line trains spread around the loop --------------
        var provider = s.Fleet!.Profile.Providers.First(p => p.Kind == FleetControllerKind.Timetable).Binding;
        var branches = new List<DevBranch>();
        {
            var f = s.Fleet; var next = s.World.Spatial.NextEntityId; var controllers = f.Controllers;
            for (int b = 0; b < branchSites.Count; b++)
            {
                var site = branchSites[b];
                controllers = controllers.Add(new(next, 0, $"Branch {b + 1}", FleetControllerKind.Timetable, provider,
                    [], [new(site.J1, FleetJunctionRoute.Curve)]));
                branches.Add(new(site.J1, site.J2, branchSiteIndices[b].Select(i => stationCells[i]).ToArray(), next));
                next = checked(next + 1);
            }
            s = Publish(s, new(f.Profile, f.RootGroupId, f.Trains, f.Groups, controllers, f.ColorTest), next);
        }
        int total = layout.MainTrains + branches.Count * layout.TrainsPerBranch;
        for (int bought = 0; bought < total;)
        {
            int quantity = Math.Min(StockAdmission.MaximumQuantity, total - bought);
            s = FleetTrading.Commit(s, FleetTrading.QuotePurchase(s, CapacityCityScene.Stock.Binding, length, quantity)); bought += quantity;
        }
        {
            // Main-line trains first, then each branch line's, interleaved round the loop.
            var f = s.Fleet!; var trains = f.Trains;
            for (int n = layout.MainTrains; n < total; n++)
            {
                var t = trains[n]; var controller = branches[(n - layout.MainTrains) % branches.Count].ControllerId;
                trains = trains.SetItem(n, t with { ControllerId = controller, Revision = checked(t.Revision + 1) });
            }
            s = Publish(s, new(f.Profile, f.RootGroupId, trains, f.Groups, f.Controllers, f.ColorTest), s.World.Spatial.NextEntityId);
        }
        s = Deploy(s, mainCells, total, length, cancel);
        return new(s, stationCells, branches, total, layout.MainTrains, length, rails);
    }

    // Each train takes `length` free cells of plain normal rail, facing the travel
    // direction, at an even spacing round the main loop.
    static MixedSessionState Deploy(MixedSessionState s, IReadOnlyList<Location> loop, int count, int length, CancellationToken cancel)
    {
        bool Plain(Location p) => s.World.At(p)?.Traffic is { Rail: {} r, Platform: null, Car: null } &&
            s.World.Profile.Resolve(r.Definition).Handler == RailwayHandler.Normal;
        for (int n = 0; n < count; n++)
        {
            cancel.ThrowIfCancellationRequested();
            var id = s.Fleet!.Trains[n].Id;
            FleetDeploymentPlan? chosen = null;
            for (int i = n * loop.Count / count, tried = 0; chosen == null && tried < loop.Count; i++, tried++)
            {
                var cells = Enumerable.Range(0, length).Select(k => loop[(i + k) % loop.Count]).ToArray();
                if (!cells.All(Plain)) continue;
                var travel = cells[^1].DirectionTo(loop[(i + length) % loop.Count]);
                foreach (var tail in new[] { cells[0], cells[^1] })
                foreach (var reverse in new[] { false, true })
                {
                    FleetDeploymentPlan plan;
                    try { plan = FleetDeployment.PreviewPlacement(s, id, tail, reverse); }
                    catch (Exception e) when (e is InvalidOperationException or ArgumentException) { continue; }
                    if (chosen == null && plan.Train.Head.State is FleetCarState.Inside head && head.Location == cells[^1] && head.Heading == travel &&
                        plan.Train.Cars.Select(c => ((FleetCarState.Inside)c.State).Location).ToHashSet().SetEquals(cells))
                        chosen = plan;
                }
            }
            if (chosen == null) throw new InvalidOperationException("No room to deploy a developer train.");
            s = FleetDeployment.Commit(s, chosen);
        }
        return s;
    }

    // The fleet-graph publication the controller commands make (SessionHost.PublishControllers).
    static MixedSessionState Publish(MixedSessionState s, FleetGraph graph, long nextId)
    {
        var w = s.World;
        var world = w.Replace(w.Revision, w.Terrain, new(nextId, w.Spatial.Entities), w.Voxels, w.Slopes, w.SpeedLimits, graph);
        var next = s.Successor(s.Revision, new(world, s.Construction.Accounts), s.ConstructionMode);
        MixedWire.ValidateTransition(s, next);
        return next;
    }

    // One component, every port reciprocal and connected: no dead end anywhere.
    static void ValidateGraph(MixedWorld world)
    {
        var rails = world.Voxels.Where(x => x.Traffic?.Rail != null).ToDictionary(x => x.Position);
        var seen = new HashSet<Location>(); var queue = new Queue<Location>();
        var first = rails.Keys.First(); seen.Add(first); queue.Enqueue(first);
        while (queue.TryDequeue(out var p))
            foreach (var d in RailwayTopology.Ports(rails[p].Traffic!.Rail!.Pattern))
            {
                var q = p.Move(new(d));
                if (!rails.TryGetValue(q, out var other) || !RailwayTopology.HasPort(other.Traffic!.Rail!.Pattern, new((d + 4) % 8)))
                    throw new InvalidOperationException($"Developer network open port at {p}.");
                if (seen.Add(q)) queue.Enqueue(q);
            }
        if (seen.Count != rails.Count) throw new InvalidOperationException("Developer network is not connected.");
    }
}
