using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>P10-06: the world invariant validator. Checks that a cascaded legacy world
/// (<see cref="LegacyImportPlan.World"/>) is closed and placeable: the world fits the port's limits,
/// every voxel is unique and in bounds, every reference between objects names a kept object of the
/// right kind, no kept object is detached, and every clock entry and handle names a kept timer or
/// target. A mapped model before the cascade can fail it (detached objects, omitted holders); a
/// valid import never does. See doc/parity/parity-legacy-import-cascade.md.</summary>
public static class LegacyWorldValidator
{
    public static IReadOnlyList<LegacyInvariantViolation> Validate(LegacyWorldModel w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var v = new List<LegacyInvariantViolation>();
        void Fail(string code, int? id, string detail) => v.Add(new(code, id, detail));

        // World: the port's limits (WorldCreationProfile; ExAV size.x and .y are the isometric H and V).
        if (w.Size.X is < 1 or > WorldCreationProfile.MaxSide || w.Size.Y is < 1 or > WorldCreationProfile.MaxSide ||
            w.Size.Z is < 1 or > WorldCreationProfile.MaxLevels || (long)w.Size.X * w.Size.Y > WorldCreationProfile.MaxCells)
            Fail("worldTooLarge", null, $"{w.Size} exceeds {WorldCreationProfile.MaxSide}×{WorldCreationProfile.MaxSide}×{WorldCreationProfile.MaxLevels}, {WorldCreationProfile.MaxCells} cells");
        if (w.GroundLevels.Count != w.Size.X * w.Size.Y) Fail("groundLevels", null, $"{w.GroundLevels.Count} for {w.Size}");

        // Voxels: unique by ID and location, in bounds, and each typed record has its index entry.
        var index = new Dictionary<int, LegacyVoxelEntry>();
        var at = new HashSet<LegacyLocation>();
        foreach (var e in w.Voxels)
        {
            if (!index.TryAdd(e.SourceId, e)) Fail("duplicateVoxel", e.SourceId, "voxel listed twice");
            if (!at.Add(e.Location)) Fail("duplicateVoxel", e.SourceId, $"second voxel at {e.Location}");
            if (e.Location.X < 0 || e.Location.Y < 0 || e.Location.Z < 0 || e.Location.Z >= w.Size.Z) Fail("voxelOutOfBounds", e.SourceId, e.Location.ToString());
            if (e.Kind == LegacyVoxelKind.Unknown) Fail("unknownVoxel", e.SourceId, e.TypeName);
        }
        void Indexed(int id, LegacyVoxelKind kind)
        {
            if (!index.TryGetValue(id, out var e) || e.Kind != kind) Fail("unindexedVoxel", id, $"{kind} not in the voxel index");
        }
        foreach (var m in w.Mountains) Indexed(m.SourceId, LegacyVoxelKind.Mountain);
        foreach (var t in w.Terraces) Indexed(t.SourceId, LegacyVoxelKind.Terrace);
        foreach (var t in w.Traffic) Indexed(t.SourceId, LegacyVoxelKind.Traffic);
        foreach (var l in w.Land) Indexed(l.SourceId, LegacyVoxelKind.Land);
        foreach (var p in w.LandProperty) Indexed(p.SourceId, LegacyVoxelKind.LandProperty);
        foreach (var d in w.DerivedVoxels) Indexed(d.SourceId, d.Kind);
        var typed = w.Mountains.Select(m => m.SourceId).Concat(w.Terraces.Select(t => t.SourceId)).Concat(w.Traffic.Select(t => t.SourceId))
            .Concat(w.Land.Select(l => l.SourceId)).Concat(w.LandProperty.Select(p => p.SourceId)).Concat(w.DerivedVoxels.Select(d => d.SourceId)).ToHashSet();
        foreach (var e in w.Voxels)
            if (e.Kind is LegacyVoxelKind.Mountain or LegacyVoxelKind.Terrace or LegacyVoxelKind.Traffic or LegacyVoxelKind.Land or LegacyVoxelKind.LandProperty
                    or LegacyVoxelKind.BridgePier or LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport && !typed.Contains(e.SourceId))
                Fail("untypedVoxel", e.SourceId, $"{e.Kind} without its record");
        foreach (var h in w.FenceHosts)
        {
            if (!at.Add(h.Location)) Fail("duplicateVoxel", h.SourceId, $"fence host on an occupied voxel {h.Location}");
            if (!h.Fences.Any) Fail("emptyFenceHost", h.SourceId, h.Location.ToString());
        }
        foreach (var t in w.Traffic)
            if (t.Rail is null && t.Road is null && t.Accessory is null) Fail("emptyTrafficVoxel", t.SourceId, t.Location.ToString());

        // Owners: every owned voxel names a kept owner of its kind; every kept owner is placed.
        var stations = w.Stations.ToDictionary(s => s.SourceId);
        var platforms = w.Platforms.ToDictionary(p => p.SourceId);
        var structures = w.Structures.ToDictionary(s => s.SourceId);
        var sites = w.ConstructionSites.ToDictionary(s => s.SourceId);
        var rails = w.Traffic.Where(t => t.Rail is not null).ToDictionary(t => t.Rail!.SourceId, t => t.Rail!);
        var railVoxels = w.Traffic.Where(t => t.Rail is not null).Select(t => t.SourceId).ToHashSet();
        var slopeEntities = rails.Values.Where(r => r.SlopeEntityId is not null).Select(r => r.SlopeEntityId!.Value).ToHashSet();
        foreach (var e in w.Voxels)
        {
            var ok = e.Kind switch
            {
                LegacyVoxelKind.Structure => e.OwnerId is int o && (stations.ContainsKey(o) || structures.ContainsKey(o)),
                LegacyVoxelKind.HalfVoxel => e.OwnerId is int o && structures.TryGetValue(o, out var s) && s.Kind == LegacyStructureKind.HalfVoxel,
                LegacyVoxelKind.FatPlatform => e.OwnerId is int o && platforms.ContainsKey(o),
                LegacyVoxelKind.ConstructionSite => e.OwnerId is int o && sites.ContainsKey(o),
                LegacyVoxelKind.BridgePier => e.OwnerId is int o && (railVoxels.Contains(o) || slopeEntities.Contains(o)),
                LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport => e.OwnerId is int o && slopeEntities.Contains(o),
                _ => true,
            };
            if (!ok) Fail("danglingOwner", e.SourceId, $"{e.Kind} owner {e.OwnerId}");
        }
        var owned = w.Voxels.Where(e => e.OwnerId is not null).ToLookup(e => e.OwnerId!.Value, e => e.SourceId);
        foreach (var s in w.Stations)
            if (s.Detached || !owned[s.SourceId].Any()) Fail("detachedObject", s.SourceId, "station without voxels");
        foreach (var s in w.Structures)
            if (s.Detached || s.VoxelIds.Any(id => !index.TryGetValue(id, out var e) || e.OwnerId != s.SourceId)) Fail("detachedObject", s.SourceId, "structure voxels");
        foreach (var s in w.ConstructionSites)
        {
            if (s.Detached || s.VoxelIds.Any(id => !index.TryGetValue(id, out var e) || e.OwnerId != s.SourceId)) Fail("detachedObject", s.SourceId, "site voxels");
            if (s.Completion is null) Fail("siteWithoutCompletion", s.SourceId, "MODEL-F05");
        }
        foreach (var p in w.Platforms)
        {
            if (p.Detached || p.LaneRailIds.Count == 0 && p.PlatformVoxelIds.Count == 0) Fail("detachedObject", p.SourceId, "platform without lanes or voxels");
            foreach (var lane in p.LaneRailIds)
                if (!rails.TryGetValue(lane, out var r) || r.Kind != LegacyRailKind.PlatformLane || r.PlatformId != p.SourceId)
                    Fail("danglingReference", p.SourceId, $"lane {lane}");
            foreach (var voxel in p.PlatformVoxelIds)
                if (!index.TryGetValue(voxel, out var e) || e.OwnerId != p.SourceId) Fail("danglingReference", p.SourceId, $"platform voxel {voxel}");
            if (p.HostId is int host && !stations.ContainsKey(host) && !platforms.ContainsKey(host)) Fail("danglingReference", p.SourceId, $"host {host}");
        }
        // A host chain ends at a station (ExAV sets a host only when value.hostStation != null).
        foreach (var p in w.Platforms)
        {
            var host = p.HostId;
            for (var depth = 0; host is int h && platforms.TryGetValue(h, out var next) && depth <= platforms.Count; depth++) host = next.HostId;
            if (p.HostId is not null && (host is not int root || !stations.ContainsKey(root))) Fail("hostChain", p.SourceId, $"host {p.HostId} does not reach a station");
        }
        foreach (var r in rails.Values)
        {
            if (r.Kind == LegacyRailKind.PlatformLane && (r.PlatformId is not int pid || !platforms.ContainsKey(pid))) Fail("danglingReference", r.SourceId, $"lane platform {r.PlatformId}");
            if (r.Kind == LegacyRailKind.Signal && r.SignalContribution is null) Fail("danglingReference", r.SourceId, "signal without contribution");
        }

        // Listeners and their stations, holders and populations.
        var listeners = w.Listeners.ToDictionary(l => l.SourceId);
        var land = w.Land.ToDictionary(l => l.SourceId);
        foreach (var l in w.Listeners)
        {
            foreach (var s in l.StationIds)
                if (!stations.ContainsKey(s)) Fail("danglingReference", l.SourceId, $"listener station {s}");
            if (l.HolderId is int h && !land.ContainsKey(h) && !structures.ContainsKey(h)) Fail("danglingReference", l.SourceId, $"listener holder {h}");
            if (l.Reach != LegacyListenerReach.AsWritten && l.XYSize < 1) Fail("listenerReach", l.SourceId, "0.4 reach not taken (MODEL-F01)");
        }
        foreach (var s in w.Stations)
            foreach (var l in s.ListenerIds.Concat(s.SpecialListenerIds ?? []))
                if (!listeners.ContainsKey(l)) Fail("danglingReference", s.SourceId, $"station listener {l}");
        foreach (var l in w.Land)
            if (l.ListenerId is int id && !listeners.ContainsKey(id)) Fail("danglingReference", l.SourceId, $"land listener {id}");
        foreach (var s in w.Structures)
        {
            if (s.ListenerId is int id && !listeners.ContainsKey(id)) Fail("danglingReference", s.SourceId, $"structure listener {id}");
            if (s.Stadium?.SpecialListenerId is int sl && !listeners.ContainsKey(sl)) Fail("danglingReference", s.SourceId, $"stadium listener {sl}");
        }

        // Subsidiaries and their markets.
        var subsidiaries = w.Subsidiaries.ToDictionary(s => s.SourceId);
        foreach (var s in w.Subsidiaries)
            if (s.OwnerId is int o && !structures.ContainsKey(o)) Fail("danglingReference", s.SourceId, $"subsidiary owner {o}");
        foreach (var s in w.Structures)
            if (s.SubsidiaryId is int id && !subsidiaries.ContainsKey(id)) Fail("danglingReference", s.SourceId, $"structure subsidiary {id}");
        foreach (var m in w.SubsidiaryMarkets)
            foreach (var id in m.OnSaleIds)
                if (!subsidiaries.ContainsKey(id)) Fail("danglingReference", m.SourceId, $"subsidiary on sale {id}");

        // Fleet: groups, controllers.
        var trains = w.Trains.ToDictionary(t => t.SourceId);
        var groups = w.TrainGroups.ToDictionary(g => g.SourceId);
        var controllers = w.TrainControllers.ToDictionary(c => c.SourceId);
        if (!groups.ContainsKey(w.RootTrainGroupId)) Fail("danglingReference", w.RootTrainGroupId, "root train group");
        void Controller(int holder, LegacyControllerRef? c)
        {
            if (c is null) return;
            if (c.Kind == LegacyControllerKind.Unknown || c.Kind is LegacyControllerKind.Tat or LegacyControllerKind.Manual && (c.ControllerId is not int id || !controllers.ContainsKey(id)))
                Fail("danglingReference", holder, $"controller {c.Kind} {c.ControllerId}");
        }
        foreach (var t in w.Trains)
        {
            if (t.GroupId is int g && !groups.ContainsKey(g)) Fail("danglingReference", t.SourceId, $"train group {g}");
            if (t.Cars.Count == 0) Fail("emptyTrain", t.SourceId, "no cars");
            Controller(t.SourceId, t.Controller);
        }
        foreach (var g in w.TrainGroups)
        {
            foreach (var i in g.ItemIds)
                if (!trains.ContainsKey(i) && !groups.ContainsKey(i)) Fail("danglingReference", g.SourceId, $"group item {i}");
            if (g.ParentId is int p && !groups.ContainsKey(p)) Fail("danglingReference", g.SourceId, $"parent group {p}");
            Controller(g.SourceId, g.Controller);
        }

        // Development.
        foreach (var p in w.Development.StationPlans)
            if (p.StationId is int s && !stations.ContainsKey(s)) Fail("danglingReference", p.SourceId, $"search plan station {s}");

        // Clock: entries name kept timers; handles name kept timers; reviewed one-shots name kept targets.
        var timers = w.Clock.RepeatedTimers.ToDictionary(t => t.SourceId);
        var siteVoxels = w.Voxels.Where(e => e.Kind == LegacyVoxelKind.ConstructionSite).Select(e => e.SourceId).ToHashSet();
        for (var i = 1; i < w.Clock.Entries.Count; i++)
            if ((w.Clock.Entries[i - 1].Due.Minutes, w.Clock.Entries[i - 1].InsertionId).CompareTo((w.Clock.Entries[i].Due.Minutes, w.Clock.Entries[i].InsertionId)) >= 0)
                Fail("clockOrder", w.Clock.Entries[i].SourceId, $"queue out of order at {i}");
        foreach (var e in w.Clock.Entries)
        {
            if (e.Kind == LegacyClockHandlerKind.Repeated && (e.RepeatedTimerId is not int t || !timers.ContainsKey(t)))
                Fail("clockTarget", e.SourceId, $"repeated timer {e.RepeatedTimerId}");
            if (e.Kind == LegacyClockHandlerKind.OneShot && e.Handler.TargetId is int target && !(e.Handler.DeclaringType switch
                {
                    "freetrain.world.rail.Train" => trains.ContainsKey(target),
                    "freetrain.world.structs.ConstructionSite+VoxelImpl" => siteVoxels.Contains(target),
                    "freetrain.world.subsidiaries.SubsidiaryCompany" => subsidiaries.ContainsKey(target),
                    _ => true,
                }))
                Fail("clockTarget", e.SourceId, $"{e.Handler.DeclaringType}.{e.Handler.Method} target {target}");
        }
        foreach (var t in w.Clock.RepeatedTimers)
            if (t.Handler.TargetId is int target && t.Handler.DeclaringType switch
                {
                    "freetrain.world.rail.Station" => !stations.ContainsKey(target),
                    "freetrain.world.rail.Platform" => !platforms.ContainsKey(target),
                    _ => false,
                })
                Fail("clockTarget", t.SourceId, $"{t.Handler.DeclaringType}.{t.Handler.Method} target {target}");
        void Handle(int holder, LegacyTimerHandle? h, string what)
        {
            if (h is not null && !timers.ContainsKey(h.RepeatedTimerId)) Fail("clockTarget", holder, $"{what} handle {h.RepeatedTimerId}");
        }
        foreach (var s in w.Stations)
        {
            Handle(s.SourceId, s.HourHandle, "hour"); Handle(s.SourceId, s.DayHandle, "day");
            Handle(s.SourceId, s.HourJustHandle, "hourJust"); Handle(s.SourceId, s.DayJustHandle, "dayJust");
        }
        foreach (var p in w.Platforms) Handle(p.SourceId, p.RepeatHandle, "platform");
        foreach (var s in w.Structures) Handle(s.SourceId, s.Stadium?.RepeatHandle, "stadium");
        if (w.StockMarket is { } stock) { Handle(stock.SourceId, stock.MajorHandle, "major"); Handle(stock.SourceId, stock.MinorHandle, "minor"); }
        if (w.Bank is { } b)
            foreach (var i in b.Loans.Concat(b.Deposits)) Handle(i.SourceId, i.RepeatHandle, "instrument");

        // Contribution references name kept holders: the omissions are gone.
        if (w.Omissions.Count > 0) Fail("omissionsLeft", w.Omissions[0].SourceId, $"{w.Omissions.Count} omitted objects left in the world");
        return v;
    }
}
