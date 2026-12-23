using System.Collections.Immutable;
using System.Runtime.InteropServices;
using FreeTrain.Online.Contracts;

namespace FreeTrain.Online.Persistence;

// Shared by admission and the live publisher; the bytes admitted are the bytes sent.
public static class StateDifference
{
    private static TrainMotionRead? Motion(SnapshotMessage before, SnapshotMessage after)
    {
        if (after.TrainMotion is not {} motion) return null;
        var sequence = before.TrainMotion?.Sequence ?? 0;
        var steps = motion.Steps.Where(s => s.Sequence > sequence).ToArray();
        var reset = before.WorldEpoch != after.WorldEpoch || sequence > motion.Sequence ||
            (sequence < motion.Sequence && (steps.Length == 0 || steps[0].Sequence != sequence + 1));
        return new(motion.Sequence, reset, reset ? [] : steps);
    }
    public static DeltaMessage Between(SnapshotMessage previous, SnapshotMessage next)
    {
        if (TerrainWire.TryDifference(previous,next,out var terrainDelta)) return terrainDelta with { PlaybackRate = next.PlaybackRate, TrainMotion = Motion(previous, next), HaltReason = next.HaltReason };
        if (previous.WorldEpoch != next.WorldEpoch || previous.Map != next.Map || previous.Ruleset != next.Ruleset ||
            previous.ContentVersion != next.ContentVersion || !previous.RequiredPacks.OrderBy(p => p.Id).SequenceEqual(next.RequiredPacks.OrderBy(p => p.Id)) ||
            previous.Terrain?.Name != next.Terrain?.Name || previous.Terrain?.Provenance != next.Terrain?.Provenance)
            throw new ArgumentException("World replacement requires a snapshot.");
        static bool Same<T>(T a, T b) => ReferenceEquals(a, b) || WireEquality.Equal(a, b);
        static T[] Changed<T, TKey>(T[] before, T[] after, Func<T, TKey> key) where TKey : notnull
        {
            if (ReferenceEquals(before, after)) return [];
            if (Aligned(before, after, key))
            {
                var changed = new List<T>();
                for (var i = 0; i < after.Length; i++) if (!Same(before[i], after[i])) changed.Add(after[i]);
                return changed.ToArray();
            }
            var old = before.ToDictionary(key);
            return after.Where(x => !old.TryGetValue(key(x), out var value) ||
                !Same(value,x)).ToArray();
        }
        // Live publications share unchanged rows, which keep their index. Then no
        // row is removed or added, and each row compares with its predecessor alone.
        static bool Aligned<T, TKey>(T[] before, T[] after, Func<T, TKey> key) where TKey : notnull
        {
            if (before.Length != after.Length) return false;
            for (var i = 0; i < after.Length; i++)
                if (!ReferenceEquals(before[i], after[i]) && !EqualityComparer<TKey>.Default.Equals(key(before[i]), key(after[i]))) return false;
            return true;
        }
        static TKey[] Removed<T, TKey>(T[] before, T[] after, Func<T, TKey> key) where TKey : notnull =>
            ReferenceEquals(before, after) || Aligned(before, after, key) ? [] : before.Select(key).Except(after.Select(key)).ToArray();
        if ((previous.LiveMixed == null) != (next.LiveMixed == null))
            throw new ArgumentException("Live projection replacement requires a snapshot.");
        var mixedPatch = previous.LiveMixed is {} live
            ? LiveMixedDifference.Between(live, next.LiveMixed!) : null;
        var mixed = next.Mixed;
        long? heatBase = null;
        if (previous.Mixed?.City?.Heat is {} oldHeat && mixed?.City is {} city && SameHeat(oldHeat, city.Heat))
        {
            // Delta-only reference. Snapshots and saves always keep
            // complete buffers. Bind reuse to this peer's exact predecessor.
            mixed = mixed with { City = city with { Heat = new(city.Heat.HorizontalSize, city.Heat.VerticalSize, [], [], []) } };
            heatBase = previous.Revision;
        }
        var entities = next.Entities == null ? null : Changed(previous.Entities ?? [], next.Entities, e => e.Id);
        EntityRevisionsRead? entityRevisions = null;
        if (mixedPatch != null && entities is { Length: > 0 }) (entities, entityRevisions) = Revised(previous.Entities ?? [], entities);
        return new(next.WorldEpoch, previous.Revision, next.Revision, next.Tick, next.Paused, next.Cash,
            Changed(previous.Trains, next.Trains, x => x.Id), Changed(previous.Stations, next.Stations, x => x.Id),
            Changed(previous.Buildings, next.Buildings, x => x.Id), Changed(previous.Tracks, next.Tracks, x => x.Position),
            new(previous.Trains.Select(x => x.Id).Except(next.Trains.Select(x => x.Id)).ToArray(),
                previous.Stations.Select(x => x.Id).Except(next.Stations.Select(x => x.Id)).ToArray(),
                previous.Buildings.Select(x => x.Id).Except(next.Buildings.Select(x => x.Id)).ToArray(),
                previous.Tracks.Select(x => x.Position).Except(next.Tracks.Select(x => x.Position)).ToArray(),
                next.Entities == null ? null : Removed(previous.Entities ?? [], next.Entities, e => e.Id)),
            next.Ruleset, next.ContentVersion, next.RequiredPacks,
            entities,
            next.Terrain is not {} terrain ? null : new(terrain.WaterLevel, terrain.ConstructionMode, terrain.GeometryRevision,
                terrain.NextEntityId, ReferenceEquals(previous.Terrain?.Cells, terrain.Cells) ? [] : terrain.Cells.Select((c, i) => (c, i))
                    .Where(row => previous.Terrain == null || previous.Terrain.Cells[row.i] != row.c)
                    .Select(row => new TerrainCellChangeRead(row.i, row.c.Ground, row.c.Surface)).ToArray(),
                Changed(previous.Terrain?.Occupants ?? [], terrain.Occupants, o => o.EntityId)), mixed, next.PlaybackRate, Motion(previous, next), heatBase, mixedPatch, next.HaltReason, entityRevisions);
    }
    // Every car that enters or leaves a rail revises its owner. Splits those rows from
    // the entities that changed in any other way.
    private static (SpatialEntityRead[] Entities, EntityRevisionsRead? Revisions) Revised(SpatialEntityRead[] before, SpatialEntityRead[] changed)
    {
        var ids = changed.Select(e => e.Id).ToHashSet();
        var old = before.Where(e => ids.Contains(e.Id)).ToDictionary(e => e.Id);
        var full = new List<SpatialEntityRead>(); var revised = new List<SpatialEntityRead>();
        foreach (var entity in changed)
            (old.TryGetValue(entity.Id, out var prior) && entity.Revision > prior.Revision &&
                WireEquality.Equal(prior with { Revision = entity.Revision }, entity) ? revised : full).Add(entity);
        return revised.Count == 0 ? (changed, null) :
            (full.ToArray(), new(revised.Select(e => e.Id).ToArray(), revised.Select(e => e.Revision).ToArray()));
    }
    private static bool SameHeat(CityHeatRead a, CityHeatRead b) => ReferenceEquals(a,b) ||
        a.HorizontalSize == b.HorizontalSize && a.VerticalSize == b.VerticalSize &&
        SameBuffer(a.Q,b.Q) && SameBuffer(a.Back,b.Back) && SameBuffer(a.Rho,b.Rho);
    // Compare exact Single bits, including signed zero, rather than JSON or
    // numeric equality. Unchanged copied buffers remain cheap to recognize.
    private static bool SameBuffer(ImmutableArray<float> a, ImmutableArray<float> b) => a == b ||
        MemoryMarshal.AsBytes(a.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.AsSpan()));
}
