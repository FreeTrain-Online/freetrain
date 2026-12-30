using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        /// <summary>The terrain: ground cells, terrain occupants (mountains, terraces, creeks, forests)
        /// and the voxels' fence slots, collected for the city.</summary>
        private sealed class TerrainPart
        {
            public required ImmutableArray<TerrainCell> Cells;
            public required List<SpatialEntity> Entities;
            public required List<TerrainOccupant> Occupants;
            public required Dictionary<Location, long> Owners;
            public TerrainWorld World = null!;
        }

        // ExAV World.groundLevels is byte[H, V] indexed by isometric (h, v): index h * V + v. The port's
        // cells are row-major by V: index v * H + h. MountainVoxel, TerraceVoxel (terrace plugin),
        // CreekVoxel and ForestVoxel become the port's terrain occupants (they were ported as such). ExAV's
        // forests are trees on a MountainVoxel, as in the port; nothing creates ForestVoxel. Otherwise
        // their corner/connection/tree encodings are the same (corners NE, SE, SW, NW; creek bits
        // N=8 E=4 S=2 W=1; trees (dx, dy, sprite)).
        private TerrainPart Terrain(string name)
        {
            int h = w.Size.X, v = w.Size.Y;
            if (w.GroundLevels.Count != h * v) throw new ArgumentException("ground levels do not fit the world");
            var ground = new int[h * v];
            for (var i = 0; i < h; i++)
                for (var j = 0; j < v; j++)
                {
                    var level = w.GroundLevels[i * v + j];
                    if (level >= w.Size.Z) throw new ArgumentException($"ground level {level} at ({i},{j}) is above the world");
                    ground[j * h + i] = level;
                }
            var terrain = profile.Terrain;
            var mountain = terrain.Definitions.Single(d => d.Kind == TerrainOccupantKind.Mountain && d.TreeSpriteCount == 0).Reference;
            var terraceDefinition = terrain.Definitions.Where(d => d.Kind == TerrainOccupantKind.Terrace).Select(d => d.Reference).FirstOrDefault();
            var entities = new List<SpatialEntity>();
            var occupants = new List<TerrainOccupant>();
            var owners = new Dictionary<Location, long>();
            var terraces = new HashSet<int>();

            void Add(int sourceId, Location p, DefinitionReference definition, TerrainOccupant occupant, bool owned, bool reclaimable, long value, bool transparent)
            {
                var id = occupant.EntityId;
                entities.Add(new(id, 0, definition, p, new([new(new(0, 0, 0), transparent)]), owned, reclaimable, value));
                occupants.Add(occupant);
                owners[p] = id;
            }
            static ImmutableArray<TerrainTree> Trees(IReadOnlyList<byte> b) =>
                [.. Enumerable.Range(0, b.Count / 3).Select(i => new TerrainTree(b[3 * i], b[3 * i + 1], b[3 * i + 2]))];
            int Ground(Location p) { var s = space.ToStorage(p); return ground[s.V * h + s.H]; }

            bool Buried(LegacyTerraceVoxel t) => Ground(L(t.Location)) > t.Location.Z + 1;
            foreach (var m in w.Mountains)
            {
                var p = L(m.Location);
                if (Ground(p) != p.Z)
                {
                    // Terrain tools could stack slopes above the ground; the port has one ground per tile.
                    Note(LegacyPortNoteKind.UnrepresentedState, m.SourceId, m.Location, $"mountain voxel off ground level {Ground(p)}: left out");
                    continue;
                }
                var corners = new QuarterCorners(m.NorthEast, m.SouthEast, m.SouthWest, m.NorthWest);
                var id = Allocate(m.SourceId);
                var forest = m.Trees is null ? null : definitions.Forest(m.Trees.Contribution!) ?? throw new ArgumentException($"forest {m.Trees.Contribution} has no port binding");
                var decoration = forest is null ? null : new ForestDecoration(forest.Reference, Trees(m.Trees!.Patterns));
                Add(m.SourceId, p, mountain, new(id, TerrainOccupantKind.Mountain, corners, decoration), m.Owned, false, forest?.Price ?? 0, corners.Flat);
            }
            foreach (var t in w.Terraces)
            {
                // TerraceVoxel.create raises the ground; the voxel stays at the old level (ground - 1).
                var p = L(t.Location);
                if (terraceDefinition is null) throw new ArgumentException("the profile binds no terrace");
                if (Buried(t))
                {
                    // A terrace on a hill built on another terrace: the port keeps the top one of a tile.
                    Note(LegacyPortNoteKind.UnrepresentedState, t.SourceId, t.Location, $"terrace buried under ground {Ground(p)}: plain ground");
                    continue;
                }
                if (Ground(p) != p.Z + 1)
                {
                    Note(LegacyPortNoteKind.UnrepresentedState, t.SourceId, t.Location, $"terrace off ground level {Ground(p)}: left out");
                    continue;
                }
                var hs = t.Heights;
                var id = Allocate(t.SourceId);
                // TerraceVoxel.isOwned is false.
                Add(t.SourceId, p, terraceDefinition, new(id, TerrainOccupantKind.Terrace, new(hs[0], hs[1], hs[2], hs[3])), false, false, 0, false);
                var s = space.ToStorage(p);
                terraces.Add(s.V * h + s.H);
            }
            foreach (var land in w.Land.Where(l => l.Kind is LegacyLandKind.Creek or LegacyLandKind.Forest))
            {
                var p = L(land.Location);
                if (Ground(p) != p.Z) throw new ArgumentException($"{land.Kind} {land.SourceId} at {land.Location} is not at ground level");
                var r = Resolve(land.Contribution!);
                var d = definitions.Ground(r) ?? throw new ArgumentException($"{land.Kind} {land.Contribution} has no port binding");
                var td = terrain.Resolve(d.Reference);
                var id = Allocate(land.SourceId);
                if (land.Kind == LegacyLandKind.Creek)
                {
                    // CreekVoxel.entityValue is 0; the port's creek is silently reclaimable (CreekBuilder replaces it).
                    var connections = land.CreekDirection ?? throw new ArgumentException($"creek {land.SourceId} has no direction");
                    Add(land.SourceId, p, d.Reference, new(id, TerrainOccupantKind.Creek, default, null, connections), land.Owned, true, 0, true);
                }
                else
                {
                    var bytes = land.ForestPatterns ?? [];
                    if (bytes.Count % 3 != 0) throw new ArgumentException($"forest {land.SourceId} patterns are not (dx, dy, sprite) triples");
                    // ForestVoxel.entityValue is the builder's price; the port's forest is a flat Mountain occupant.
                    Add(land.SourceId, p, mountain, new(id, TerrainOccupantKind.Mountain, default, new(d.Reference, Trees(bytes))), land.Owned, false, td.Price, true);
                }
            }

            // ExAV draws any corner mismatch as a cliff; the port records the discontinuity explicitly as a
            // cut surface (TerrainSurface.Cut), so every column taking part in a mismatched corner is cut.
            var occupantByOwner = occupants.ToDictionary(o => o.EntityId);
            var tunnels = w.Traffic.Where(t => t.Rail?.TunnelHeights is { Count: 4 }).ToDictionary(t => L(t.Location), t => t.Rail!.TunnelHeights!);
            int Fine(Location p, int corner)
            {
                var g = Ground(p); var q = p with { Z = g };
                if (tunnels.TryGetValue(q, out var backup)) return 4 * g + backup[corner];
                return owners.TryGetValue(q, out var o) && occupantByOwner[o].Kind == TerrainOccupantKind.Mountain ? 4 * g + occupantByOwner[o].Corners[corner] : 4 * g;
            }
            var cut = new bool[h * v];
            var samples = new (Location P, int Corner)[4];
            for (var j = 0; j < v; j++)
                for (var i = 0; i < h; i++)
                {
                    if (terraces.Contains(j * h + i)) continue;
                    var p = space.ToLocation(new(i, j, ground[j * h + i]));
                    for (var corner = 0; corner < 4; corner++)
                    {
                        var d = new Heading(2 * corner + 1);
                        samples[0] = (p, corner); samples[1] = (p.Move(d), (corner + 2) % 4);
                        samples[2] = (p.Move(d.Left), (corner + 1) % 4); samples[3] = (p.Move(d.Right), (corner + 3) % 4);
                        int? first = null; var mismatch = false;
                        foreach (var (q, c) in samples)
                        {
                            if (!space.ContainsHorizontal(q)) continue;
                            var s = space.ToStorage(q);
                            if (terraces.Contains(s.V * h + s.H)) { mismatch = false; first = null; break; }
                            var height = Fine(q, c);
                            if (first is { } f && f != height) mismatch = true;
                            first = height;
                        }
                        if (!mismatch) continue;
                        foreach (var (q, _) in samples)
                            if (space.ContainsHorizontal(q)) { var s = space.ToStorage(q); if (!terraces.Contains(s.V * h + s.H)) cut[s.V * h + s.H] = true; }
                    }
                }
            var cuts = cut.Count(c => c);
            if (cuts > 0) Note(LegacyPortNoteKind.CutSurface, null, null, $"{cuts} columns whose corners do not meet their neighbours' are recorded as cut surfaces (ExAV draws them as cliffs)");
            var cells = new TerrainCell[h * v];
            var values = new Dictionary<(int, TerrainSurface), TerrainCell>();
            for (var k = 0; k < cells.Length; k++)
            {
                var surface = terraces.Contains(k) ? TerrainSurface.Terrace : cut[k] ? TerrainSurface.Cut : TerrainSurface.Natural;
                if (!values.TryGetValue((ground[k], surface), out var cell)) values.Add((ground[k], surface), cell = new(ground[k], surface));
                cells[k] = cell;
            }
            return new() { Cells = [.. cells], Entities = entities, Occupants = occupants, Owners = owners };
        }

        /// <summary>The terrain world, once every ID is allocated (its allocator is the world's).</summary>
        private TerrainWorld TerrainWorld(TerrainPart terrain, string name, IReadOnlyDictionary<Location, QuarterCorners> tunnels) =>
            terrain.World = new(profile.Terrain, name, new(w.Size.X, w.Size.Y, w.Size.Z), w.WaterLevel, terrain.Cells,
                new(nextId, [.. terrain.Entities.OrderBy(e => e.Id)]), terrain.Occupants, 0, tunnels);
    }
}
