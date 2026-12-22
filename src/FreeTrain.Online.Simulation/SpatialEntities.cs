// Source contracts: ExAV 2.1.1.12, 883cf7d/trunk/core/world/{Cube,Entity,Voxel,EmptyVoxel,World}.cs.
// Original copyright Kohsuke Kawaguchi et al., LGPL-2.1-or-later.
using System.Collections.Immutable;
using System.Collections.Frozen;
using System.Runtime.InteropServices;

namespace FreeTrain.Online.Simulation;

// XYZ extent, independent of H/V storage. Upper endpoints are exclusive.
public readonly record struct Cube
{
    public Location Corner { get; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }
    public Location End { get; }
    public int Volume { get; }
    public Cube(Location corner, int sizeX, int sizeY, int sizeZ)
    {
        if (sizeX < 0 || sizeY < 0 || sizeZ < 0) throw new ArgumentOutOfRangeException(nameof(sizeX));
        Corner = corner; SizeX = sizeX; SizeY = sizeY; SizeZ = sizeZ;
        End = new(checked(corner.X + sizeX), checked(corner.Y + sizeY), checked(corner.Z + sizeZ));
        Volume = checked(sizeX * sizeY * sizeZ);
    }
    // Source reverse-exclusive intervals include the first endpoint, exclude the second.
    public static Cube Exclusive(Location first, Location second) => new(
        new(first.X <= second.X ? first.X : checked(second.X + 1),
            first.Y <= second.Y ? first.Y : checked(second.Y + 1),
            first.Z <= second.Z ? first.Z : checked(second.Z + 1)),
        Math.Abs(checked(second.X - first.X)), Math.Abs(checked(second.Y - first.Y)), Math.Abs(checked(second.Z - first.Z)));
    public static Cube Inclusive(Location first, Location second) => new(
        new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Min(first.Z, second.Z)),
        checked(Math.Abs(checked(second.X - first.X)) + 1), checked(Math.Abs(checked(second.Y - first.Y)) + 1),
        checked(Math.Abs(checked(second.Z - first.Z)) + 1));
    public bool Contains(Location point) => point.X >= Corner.X && point.X < End.X &&
        point.Y >= Corner.Y && point.Y < End.Y && point.Z >= Corner.Z && point.Z < End.Z;
    // Source Cube.voxels order is X, then Y, then Z (Z changes fastest).
    public IEnumerable<Location> Locations()
    {
        for (var x = Corner.X; x < End.X; x++)
            for (var y = Corner.Y; y < End.Y; y++)
                for (var z = Corner.Z; z < End.Z; z++) yield return new(x, y, z);
    }
}

public sealed record DefinitionReference(string PackId, string ContributionId, string RecipeId)
{
    public void Validate()
    {
        foreach (var value in new[] { PackId, ContributionId, RecipeId })
            if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || value.Any(char.IsControl))
                throw new ArgumentException("Invalid definition identity.");
    }
}

// Invisible/transparent members still occupy a whole voxel. Half-voxel art does
// not imply half a storage cell. Irregular footprints list only their actual cells.
public sealed record VoxelMember(Location Offset, bool Transparent);
public sealed class Footprint
{
    public const int MaximumCells = 65536;
    public ImmutableArray<VoxelMember> Members { get; }
    public Footprint(IEnumerable<VoxelMember> members)
    {
        Members = members.Take(MaximumCells + 1).ToImmutableArray();
        if (Members.Length is < 1 or > MaximumCells || Members.Any(m => m == null) ||
            Members.Select(m => m.Offset).Distinct().Count() != Members.Length)
            throw new ArgumentException("Invalid voxel footprint.");
    }
    public static Footprint Box(Cube offsets, bool transparent = false)
    {
        if (offsets.Volume is < 1 or > MaximumCells) throw new ArgumentException("Invalid footprint volume.");
        return new(offsets.Locations().Select(p => new VoxelMember(p, transparent)));
    }
    public IEnumerable<(Location Position, bool Transparent)> At(Location anchor) => Members.Select(m =>
        (new Location(checked(anchor.X + m.Offset.X), checked(anchor.Y + m.Offset.Y), checked(anchor.Z + m.Offset.Z)), m.Transparent));
}

// IDs are world-local positive Int64 values, never positions, array indices or CLR references.
// Value, ownership and silent reclamation are separate source concepts.
public sealed record SpatialEntity(long Id, long Revision, DefinitionReference Definition, Location Anchor,
    Footprint Footprint, bool Owned, bool SilentlyReclaimable, long Value);
public sealed record SpatialState(long NextEntityId, ImmutableArray<SpatialEntity> Entities);
public enum VoxelStatus { Outside, Vacant, Occupied }
public readonly record struct VoxelOccupancy(VoxelStatus Status, SpatialEntity? Entity, bool Transparent)
{
    public bool Reusable => Status == VoxelStatus.Vacant || Status == VoxelStatus.Occupied && Entity!.SilentlyReclaimable;
}

// Immutable graph: a failed add/replace never partially changes occupancy or the allocator.
// Commands, financial effects and gameplay-specific removal callbacks belong to later slices.
public sealed class SpatialIndex
{
    public const int MaximumOccupiedCells = 2 * WorldCreationProfile.MaxCells;
    public WorldSpace Space { get; }
    public long NextEntityId { get; }
    public ImmutableArray<SpatialEntity> Entities { get; }
    private readonly FrozenDictionary<Location, (SpatialEntity Entity, bool Transparent)> cells;
    // Persistent edits share the initial frozen index without retaining earlier worlds.
    private readonly ImmutableDictionary<Location, (SpatialEntity Entity, bool Transparent)?> edits =
        ImmutableDictionary<Location, (SpatialEntity, bool)?>.Empty;
    public SpatialIndex(WorldSpace space, long nextEntityId, IEnumerable<SpatialEntity> entities)
    {
        Space = space; NextEntityId = nextEntityId;
        Entities = entities.Take(MaximumOccupiedCells + 1).OrderBy(e => e?.Id).ToImmutableArray()!;
        if (nextEntityId < 1 || Entities.Length > MaximumOccupiedCells || Entities.Any(e => e == null || e.Id < 1 || e.Id >= nextEntityId || e.Revision < 0 || e.Definition == null || e.Footprint == null) ||
            Entities.Select(e => e.Id).Distinct().Count() != Entities.Length)
            throw new ArgumentException("Invalid entity graph.");
        var builder = new Dictionary<Location, (SpatialEntity, bool)>();
        var checkedDefinitions = new HashSet<DefinitionReference>();
        foreach (var entity in Entities)
        {
            if (checkedDefinitions.Add(entity.Definition)) entity.Definition.Validate();
            foreach (var cell in entity.Footprint.At(entity.Anchor))
                if (!space.ContainsVoxel(cell.Position) || !builder.TryAdd(cell.Position, (entity, cell.Transparent)) || builder.Count > MaximumOccupiedCells)
                    throw new ArgumentException("Outside or overlapping footprint.");
        }
        cells = builder.ToFrozenDictionary();
    }
    internal SpatialIndex(SpatialIndex original, long nextEntityId, ImmutableArray<SpatialEntity> entities,
        IReadOnlyDictionary<Location, (SpatialEntity Entity, TerrainOccupant Occupant)?> changes)
    {
        Space = original.Space; NextEntityId = nextEntityId; Entities = entities; cells = original.cells;
        var builder = original.edits.ToBuilder();
        foreach (var (position, pair) in changes)
            builder[position] = pair is {} p ? (p.Entity, p.Entity.Footprint.Members[0].Transparent) : null;
        edits = builder.ToImmutable();
    }
    private SpatialIndex(SpatialIndex original, long nextEntityId, ImmutableArray<SpatialEntity> entities,
        ImmutableDictionary<Location, (SpatialEntity Entity, bool Transparent)?> edits)
    {
        Space = original.Space; NextEntityId = nextEntityId; Entities = entities;
        cells = original.cells; this.edits = edits;
        // Bound the overlay independently of the number of replacements. Neither
        // the overlay nor its frozen base references a predecessor index/world.
        if (edits.Count > 4096)
        {
            var builder = cells.ToDictionary();
            foreach (var (position, value) in edits)
                if (value is {} cell) builder[position] = cell;
                else builder.Remove(position);
            cells = builder.ToFrozenDictionary();
            this.edits = ImmutableDictionary<Location, (SpatialEntity, bool)?>.Empty;
        }
    }
    // Reuse checked occupancy only when ALL owner geometry is identical. Loads,
    // reordered owners, assignments/removals and geometry edits take the complete
    // constructor path, preserving its overlap, bounds and occupied-cell checks.
    internal SpatialIndex WithState(SpatialState state)
    {
        var next = state.Entities;
        if (state.NextEntityId < 1 || next.IsDefault || next.Length != Entities.Length)
            return new(Space, state.NextEntityId, next);
        if (next == Entities && state.NextEntityId == NextEntityId) return this;
        for (var i = 0; i < next.Length; i++)
        {
            var entity = next[i]; var previous = Entities[i];
            if (entity == null || entity.Id != previous.Id || entity.Id >= state.NextEntityId ||
                entity.Revision < 0 || entity.Definition == null || entity.Footprint == null ||
                entity.Anchor != previous.Anchor ||
                !ReferenceEquals(entity.Footprint, previous.Footprint) &&
                !entity.Footprint.Members.AsSpan().SequenceEqual(previous.Footprint.Members.AsSpan()))
                return new(Space, state.NextEntityId, next);
        }
        ImmutableDictionary<Location, (SpatialEntity Entity, bool Transparent)?>.Builder? builder = null;
        for (var i = 0; i < next.Length; i++)
        {
            var entity = next[i];
            if (ReferenceEquals(entity, Entities[i])) continue;
            entity.Definition.Validate();
            builder ??= edits.ToBuilder();
            foreach (var (position, transparent) in entity.Footprint.At(entity.Anchor))
                builder[position] = (entity, transparent);
        }
        if (builder == null && state.NextEntityId == NextEntityId) return this;
        return new(this, state.NextEntityId, next, builder?.ToImmutable() ?? edits);
    }
    internal int FindEntityIndex(long id)
    {
        int low = 0, high = Entities.Length - 1;
        while (low <= high)
        {
            var mid = low + ((high - low) >> 1);
            var at = Entities[mid].Id;
            if (at == id) return mid;
            if (at < id) low = mid + 1; else high = mid - 1;
        }
        return -1;
    }
    // One entity with unchanged id, anchor and footprint (a new revision): the
    // overlay entries of its cells now point at it, as WithState would set them.
    internal SpatialIndex WithEntity(int index, SpatialEntity entity)
    {
        var previous = Entities[index];
        if (entity.Id != previous.Id || entity.Anchor != previous.Anchor || !ReferenceEquals(entity.Footprint, previous.Footprint) ||
            entity.Revision < 0 || entity.Definition == null)
            throw new ArgumentException("Invalid entity graph.");
        if (!ReferenceEquals(entity.Definition, previous.Definition)) entity.Definition.Validate();
        var builder = edits.ToBuilder();
        foreach (var (position, transparent) in entity.Footprint.At(entity.Anchor))
            builder[position] = (entity, transparent);
        return new(this, NextEntityId, Entities.SetItem(index, entity), builder.ToImmutable());
    }
    // Batch revision updates for entities with unchanged id, anchor and footprint.
    // Copies the entity array once and updates only the touched overlay cells.
    internal SpatialIndex WithEntities(ReadOnlySpan<(int Index, SpatialEntity Entity)> updates)
    {
        if (updates.Length == 0) return this;
        if (updates.Length == 1) return WithEntity(updates[0].Index, updates[0].Entity);
        var copy = new SpatialEntity[Entities.Length];
        Entities.CopyTo(copy);
        var builder = edits.ToBuilder();
        for (var i = 0; i < updates.Length; i++)
        {
            var (index, entity) = updates[i];
            var previous = Entities[index];
            if (entity.Id != previous.Id || entity.Anchor != previous.Anchor || !ReferenceEquals(entity.Footprint, previous.Footprint) ||
                entity.Revision < 0 || entity.Definition == null)
                throw new ArgumentException("Invalid entity graph.");
            if (!ReferenceEquals(entity.Definition, previous.Definition)) entity.Definition.Validate();
            copy[index] = entity;
            foreach (var (position, transparent) in entity.Footprint.At(entity.Anchor))
                builder[position] = (entity, transparent);
        }
        return new(this, NextEntityId, ImmutableCollectionsMarshal.AsImmutableArray(copy), builder.ToImmutable());
    }
    public VoxelOccupancy At(Location position)
    {
        if (!Space.ContainsVoxel(position)) return new(VoxelStatus.Outside, null, true);
        if (edits.TryGetValue(position, out var edited)) return edited is {} e
            ? new(VoxelStatus.Occupied, e.Entity, e.Transparent) : new(VoxelStatus.Vacant, null, true);
        return cells.TryGetValue(position, out var cell) ? new(VoxelStatus.Occupied, cell.Entity, cell.Transparent) : new(VoxelStatus.Vacant, null, true);
    }
    public SpatialState Capture() => new(NextEntityId, Entities);
    public SpatialIndex Add(DefinitionReference definition, Location anchor, Footprint footprint, bool owned, bool silentlyReclaimable, long value) =>
        new(Space, checked(NextEntityId + 1), Entities.Add(new(NextEntityId, 0, definition, anchor, footprint, owned, silentlyReclaimable, value)));
    public SpatialIndex Replace(SpatialEntity entity, long expectedRevision)
    {
        var previous = Entities.SingleOrDefault(e => e.Id == entity.Id) ?? throw new ArgumentException("Unknown entity.");
        if (previous.Revision != expectedRevision || entity.Revision != checked(expectedRevision + 1)) throw new InvalidOperationException("staleRevision");
        return WithState(new(NextEntityId, Entities.Replace(previous, entity)));
    }
    public SpatialIndex Remove(long id, long expectedRevision)
    {
        var entity = Entities.SingleOrDefault(e => e.Id == id) ?? throw new ArgumentException("Unknown entity.");
        if (entity.Revision != expectedRevision) throw new InvalidOperationException("staleRevision");
        return new(Space, NextEntityId, Entities.Where(e => e.Id != id));
    }
    public ImmutableArray<SpatialEntity> Intersecting(Cube cube) => cube.Locations().Select(At)
        .Where(v => v.Entity != null).Select(v => v.Entity!).DistinctBy(e => e.Id).OrderBy(e => e.Id).ToImmutableArray();
}
