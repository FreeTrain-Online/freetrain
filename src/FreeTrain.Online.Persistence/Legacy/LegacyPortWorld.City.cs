using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        private sealed class CityPart
        {
            public CityGraph? Graph;
            public readonly List<SpatialEntity> Entities = [];
        }

        // ExAV's city (land voxels, LandPropertyVoxel, structures, construction sites, fences, station
        // listeners, DevelopmentAlgorithm and LandValue) becomes the port's CityGraph, whose spatial owners
        // the graph derives itself. Rail-side structures (RailStationaryStructure) are railway stationary
        // owners in the port. A world always has ExAV's LandValue field, so the city graph always exists.
        private CityPart City(TerrainPart terrain, RailwayPart railway, StationPart stations)
        {
            var part = new CityPart();
            var city = profile.City;
            foreach (var s in w.Structures.Where(s => s.Kind == LegacyStructureKind.RailStationary)) RailSide(s, railway);
            if (city is null)
            {
                if (w.Land.Any(l => l.Kind is not (LegacyLandKind.Creek or LegacyLandKind.Forest)) || w.LandProperty.Count > 0 || w.Structures.Any(s => s.Kind != LegacyStructureKind.RailStationary) ||
                    w.ConstructionSites.Count > 0 || w.FenceHosts.Count > 0)
                    throw new ArgumentException("the profile binds no city");
                stations.Graph = Graph(stations, []);
                return part;
            }
            var properties = new List<CityProperty>();
            var ground = new List<CityGround>();
            var hosts = new List<CityFenceHost>();
            var structures = new List<CityStructure>();
            var producers = new List<CityProducer>();
            var fences = new List<CityFence>();
            var owners = new Dictionary<Location, long>(terrain.Owners);
            foreach (var v in railway.Voxels.Values) owners[v.Position] = v.OwnerId;

            foreach (var p in w.LandProperty)
            {
                var id = Allocate(p.SourceId);
                properties.Add(new(id, 0, L(p.Location)));
                owners[L(p.Location)] = id;
            }
            foreach (var f in w.FenceHosts)
            {
                var id = Allocate(f.SourceId);
                hosts.Add(new(id, 0, L(f.Location)));
                owners[L(f.Location)] = id;
            }
            foreach (var l in w.Land.Where(l => l.Kind is LegacyLandKind.Static or LegacyLandKind.RiceField or LegacyLandKind.VinylHouse))
            {
                var d = definitions.Ground(Resolve(l.Contribution!)) ?? throw new ArgumentException($"land {l.Contribution} has no port binding");
                var variant = l.Kind switch
                {
                    LegacyLandKind.RiceField => (l.RiceX ?? 0) * 3 + (l.RiceY ?? 0),
                    LegacyLandKind.VinylHouse => l.VinylHouseIndex ?? 0,
                    _ => 0,
                };
                var id = Allocate(l.SourceId);
                ground.Add(new(id, 0, d.Reference, L(l.Location), l.Owned, variant));
                if (d.Population is not null) producers.Add(new(id, d.Reference, 1));
                owners[L(l.Location)] = id;
            }
            var subsidiaries = w.Subsidiaries.ToDictionary(s => s.SourceId);
            var preYen = w.Profile.Id is LegacyProfileId.FreeTrain10 or LegacyProfileId.Exav04 or LegacyProfileId.Exav06;
            var repriced = 0;
            foreach (var s in w.Structures.Where(s => s.Kind != LegacyStructureKind.RailStationary))
            {
                var id = Allocate(s.SourceId);
                CityStructure structure;
                if (s.Kind == LegacyStructureKind.HalfVoxel)
                {
                    var halves = new[] { s.Fore, s.Back }.OfType<LegacyHalfVoxelPart>().Select(Half).ToImmutableArray();
                    // HVStructure's population is the half its listener names (the first one placed).
                    var listenerPopulation = w.Listeners.FirstOrDefault(l => l.HolderId == s.SourceId)?.Population;
                    var first = halves.FirstOrDefault(h => listenerPopulation is not null && Resolve(listenerPopulation).TargetId is { } t && h.Definition.ContributionId == t) ?? halves[0];
                    var d = city.Structure(first.Definition);
                    structure = new(id, 0, first.Definition, L(s.BaseLocation), d.MinimumHeight, true, Subsidiary(s, id, subsidiaries), [first, .. halves.Where(h => h != first)], [],
                        CityConstructionCaller.CatalogPlayer);
                    if (d.Population is not null) producers.Add(new(id, first.Definition, d.MinimumHeight));
                }
                else
                {
                    var d = definitions.Structure(Resolve(s.Contribution!)) ?? throw new ArgumentException($"structure {s.Contribution} has no port binding");
                    var height = d.Kind == CityStructureKind.Variable ? s.Height ?? d.MinimumHeight : d.MinimumHeight;
                    var stadium = d.Kind == CityStructureKind.Stadium;
                    var subsidiary = stadium ? null : Subsidiary(s, id, subsidiaries);
                    // SubsidiaryCompany.isOwned is the company's ownership; a stadium is always owned.
                    var owned = stadium || s.SubsidiaryId is { } sub && subsidiaries.TryGetValue(sub, out var company) && company.IsOwned;
                    structure = new(id, 0, d.Reference, L(s.BaseLocation), height, owned, subsidiary, [], [], CityConstructionCaller.LegacyPlayer);
                    if (d.Population is not null) producers.Add(new(id, d.Reference, height));
                }
                // Before ExAV 2.1.0.1 prices accumulated in ¥10,000 units. Scaling that
                // running sum would preserve the old accumulation bug (ECON-D010).
                // Use the resolved building's yen price and the last land-value sample,
                // exactly the inputs the market uses for the operating figures.
                if (preYen && structure.Subsidiary is { } saved)
                {
                    var value = CityValuation.Reprice(saved, city.StructurePrice(structure), saved.TotalLandValue);
                    structure = structure with { Subsidiary = value };
                    repriced++;
                }
                structures.Add(structure);
            }
            if (repriced > 0) Note(LegacyPortNoteKind.Recomputed, null, null,
                $"revalued {repriced} pre-yen subsidiaries at current building prices and saved land values");
            foreach (var site in w.ConstructionSites) structures.Add(Site(site, city));
            var structureIds = structures.ToDictionary(s => s.Id);
            foreach (var s in structures)
            {
                var d = city.Structure(s.Definition);
                foreach (var m in d.Footprint(s.Height).Members) owners[new(s.Location.X + m.Offset.X, s.Location.Y + m.Offset.Y, s.Location.Z + m.Offset.Z)] = s.Id;
            }

            // Fences (AbstractVoxelImpl.fence, slots N/E/S/W): a decoration of the voxel's owner.
            void Fences(int sourceId, LegacyLocation at, LegacyFences slots)
            {
                for (var side = 0; side < 4; side++)
                {
                    if (slots.Slots[side] is not { } id) continue;
                    var r = Resolve(id);
                    if (!definitions.Fence(r) || definitions.Ground(r) is not { } d) throw new ArgumentException($"fence {id} has no port binding");
                    var p = L(at);
                    if (!owners.TryGetValue(p, out var host)) throw new ArgumentException($"fence of {sourceId} at {at} has no voxel owner");
                    fences.Add(new(host, p, side, d.Reference));
                }
            }
            // A slope off the ground or a buried terrace (Terrain) is not in the world, nor are its fences.
            foreach (var m in w.Mountains.Where(m => owners.ContainsKey(L(m.Location)))) Fences(m.SourceId, m.Location, m.Fences);
            foreach (var t in w.Terraces.Where(t => owners.ContainsKey(L(t.Location)))) Fences(t.SourceId, t.Location, t.Fences);
            foreach (var t in w.Traffic) Fences(t.SourceId, t.Location, t.Fences);
            foreach (var d in w.DerivedVoxels) Fences(d.SourceId, d.Location, d.Fences);
            foreach (var l in w.Land) Fences(l.SourceId, l.Location, l.Fences);
            foreach (var p in w.LandProperty) Fences(p.SourceId, p.Location, p.Fences);
            foreach (var f in w.FenceHosts) Fences(f.SourceId, f.Location, f.Fences);

            // LandValue: three float[H + 2, V + 2] fields, H-major like the port's heat buffers.
            var lv = w.LandValue;
            if (lv.H != w.Size.X || lv.V != w.Size.Y || lv.Width != lv.H + 2 || lv.Height != lv.V + 2)
                throw new ArgumentException($"land value field {lv.Width}×{lv.Height} does not fit the world");
            var heat = new CityHeatState(lv.H, lv.V, [.. lv.Q], [.. lv.Back], [.. lv.Rho]);
            // ExAV's development values (never saved in its worlds) with the port's city
            // roads and building choice on, as in a new city (owner decision, 2026-12-28).
            var settings = CityDevelopmentSettings.NewCity;
            var heatTimer = TimersOf(lv.SourceId, "next").Select(t => RepeatedById(t.SourceId, CityHandlers.Heat, 60L * settings.UpdateFrequencyHours)).FirstOrDefault(a => a is not null)
                ?? Register(CityHandlers.Heat, now + 60L * settings.UpdateFrequencyHours, 60L * settings.UpdateFrequencyHours, lv.SourceId, "ExAV had no land value timer queued");
            var developmentTimer = TimersOf(w.Development.SourceId, "handleClock").Select(t => RepeatedById(t.SourceId, CityHandlers.Development, 60)).FirstOrDefault(a => a is not null);

            // Construction and subsidiary one-shots belong to their structures.
            var plans = Plans(stations);
            if (w.Development.Ulvs.Count > 0)
                Note(LegacyPortNoteKind.DerivedTimer, w.Development.SourceId, null,
                    $"{w.Development.Ulvs.Count} cached land values (DevelopmentAlgorithm.ULVs) are sampled again by the port's development");
            var state = new CityState([.. properties], [.. structures], [.. ground], [.. producers], [.. fences], heat, settings, [.. plans], [], [.. hosts], heatTimer, developmentTimer);
            var graph = new CityGraph(city, state);
            part.Graph = graph;
            foreach (var (id, _) in graph.Identities) part.Entities.Add(graph.SpatialOwner(id));
            stations.Graph = Graph(stations, Listeners(graph, stations, structureIds));
            return part;
        }

        private CityHalf Half(LegacyHalfVoxelPart h)
        {
            var d = definitions.Structure(Resolve(h.Contribution!)) ?? throw new ArgumentException($"half {h.Contribution} has no port binding");
            // hv.PlaceSide: fore = 0, back = 1.
            var side = h.PlaceSide == 0 ? HalfSide.Fore : HalfSide.Back;
            var direction = h.FrontFace.Index;
            var color = h.ColorIndex;
            if (!d.HalfVariants.Contains(new(direction, (int)side, color)))
            {
                // Some ExAV saves retain a palette index that the bundled artwork does not render.
                // Keep the building with the first rendered colour and disclose the visual adjustment.
                var available = d.HalfVariants.Where(v => v.Direction == direction && v.Side == (int)side)
                    .OrderBy(v => v.Color).FirstOrDefault();
                if (available is null) throw new ArgumentException($"half {h.Contribution} has no rendered variant for {direction}/{side}");
                color = available.Color;
                Note(LegacyPortNoteKind.UnrepresentedState, h.SourceId, null,
                    $"half {h.Contribution} colour {h.ColorIndex} uses rendered colour {color}");
            }
            return new(d.Reference, side, direction, color);
        }

        private CitySubsidiary Subsidiary(LegacyStructure s, long id, Dictionary<int, LegacySubsidiary> subsidiaries)
        {
            if (s.SubsidiaryId is not { } sub || !subsidiaries.TryGetValue(sub, out var company))
                throw new ArgumentException($"structure {s.SourceId} has no subsidiary company");
            // SubsidiaryCompany.clockHandler: the company's repricing one-shot.
            var handler = CityHandlers.Subsidiary(id);
            var callback = OneShot(sub, LegacyWorldMapper.Subsidiary, "clockHandler", handler)
                ?? Register(handler, checked(now + CityValuation.RepricingDelay(random)), 0, sub, "the subsidiary had no repricing timer queued");
            return new(company.Price, company.TotalLandValue, callback);
        }

        // ConstructionSite: each placed voxel's progress; the completion target names what it builds.
        private CityStructure Site(LegacyConstructionSite site, CityProfile city)
        {
            var c = site.Completion ?? throw new ArgumentException($"site {site.SourceId} has no completion");
            var d = definitions.Structure(Resolve(c.Contribution!)) ?? throw new ArgumentException($"site target {c.Contribution} has no port binding");
            var height = d.Kind == CityStructureKind.Variable ? c.Height ?? site.Size.Z : d.MinimumHeight;
            var id = Allocate(site.SourceId);
            var location = L(site.BaseLocation);
            var voxels = w.Voxels.Where(v => v.OwnerId == site.SourceId).ToDictionary(v => v.SourceId, v => L(v.Location));
            var cells = ImmutableArray.CreateBuilder<CityConstructionVoxel>();
            foreach (var cell in site.Cells)
            {
                var p = voxels[cell.VoxelId];
                var offset = new Location(p.X - location.X, p.Y - location.Y, p.Z - location.Z);
                if (cell.State is < 0 or > 4) throw new ArgumentException($"site voxel {cell.VoxelId} is abandoned (state {cell.State})");
                var callback = cell.State < 4
                    ? OneShot(cell.VoxelId, "freetrain.world.structs.ConstructionSite+VoxelImpl", "clockHandler", CityHandlers.Construction(id, offset))
                        ?? Register(CityHandlers.Construction(id, offset), now + 1, 0, cell.VoxelId, "the construction voxel had no progress timer queued")
                    : null;
                cells.Add(new(offset, new(cell.State, cell.Ground, cell.NeedsDoor), callback));
                Identities[cell.VoxelId] = id;
            }
            // The creator: a development plan (automated), ContribEx's selector (catalog) or a placement controller.
            var caller = c.TargetType.Contains("Plan", StringComparison.Ordinal) ? CityConstructionCaller.Automated
                : c.TargetType.Contains("MultiSelector", StringComparison.Ordinal) ? CityConstructionCaller.CatalogPlayer : CityConstructionCaller.LegacyPlayer;
            return new(id, 0, d.Reference, location, height, false, null, [], cells.ToImmutable(), caller);
        }

        // RailStationaryStructure (rail-side): a completed railway stationary owner.
        private void RailSide(LegacyStructure s, RailwayPart railway)
        {
            var binding = definitions.Rail(Resolve(s.Contribution!), RailwayHandler.Stationary) ?? throw new ArgumentException($"rail-side {s.Contribution} has no port binding");
            var type = binding.Stationary!;
            var id = Allocate(s.SourceId);
            var anchor = L(s.BaseLocation);
            var box = new Cube(anchor, type.SizeX, type.SizeY, type.Height);
            railway.Entities.Add(new(id, 0, binding.Reference, anchor, Footprint.Box(new(new(0, 0, 0), type.SizeX, type.SizeY, type.Height), type.SizeX == 1 && type.SizeY == 1), true, false, 0));
            foreach (var p in box.Locations())
                if (!railway.Voxels.TryAdd(p, new(p, id, RailwayVoxelKind.Stationary, Definition: binding.Reference)))
                    throw new ArgumentException($"rail-side {s.SourceId} overlaps {p}");
        }

        // SearchPlan per station (DevelopmentAlgorithm.stationPlans): strength, vie (the port's budget),
        // phase, work and scanning position. A selected plan is not carried over (its LandPlan size and
        // StructurePlan sampling are not saved in a form the port's validation can take); its search
        // starts again, as ExAV's own development does when a plan no longer fits.
        private List<CitySearchPlan> Plans(StationPart stations)
        {
            var result = new List<CitySearchPlan>();
            foreach (var p in w.Development.StationPlans)
            {
                if (p.StationId is not { } s || !stations.Buildings.TryGetValue(s, out var station)) continue;
                var phase = p.Phase is >= 0 and <= 5 ? (CitySearchPhase)p.Phase : CitySearchPhase.Start;
                if (p.Plan is not null || phase is CitySearchPhase.FitPlace or CitySearchPhase.Build)
                {
                    Note(LegacyPortNoteKind.UnrepresentedState, p.SourceId, p.Plan?.Location, "the station's selected development plan is searched again");
                    phase = CitySearchPhase.Start;
                }
                var work = p.Work.Count == 4 ? p.Work.Select(x => Math.Max(0, x)).ToImmutableArray() : [0, 0, 0, 0];
                // Location.UNPLACED (int.MinValue) or another pick outside the world: the search starts over.
                var scanning = L(p.Scanning);
                if (!space.ContainsVoxel(scanning)) (phase, scanning) = (CitySearchPhase.Start, CityDevelopmentSearch.InitialScanning);
                result.Add(new(station, phase, p.Strength, Math.Max(0, p.Vie), work, scanning, null));
            }
            return result;
        }

        // StationListenerImpl: the stations it serves (in order, at most four) and its population. The
        // station's own listener list is the reverse membership (asymmetric past four, STATION-D003).
        private List<StationListener> Listeners(CityGraph graph, StationPart stations, Dictionary<long, CityStructure> structures)
        {
            var result = new List<StationListener>();
            foreach (var l in w.Listeners)
            {
                if (l.HolderId is not { } holder || !Identities.TryGetValue(holder, out var owner) || !graph.IsSpatialOwner(owner)) continue;
                var served = l.StationIds.Where(stations.Buildings.ContainsKey).Select(s => stations.Buildings[s]).Distinct().Take(4).ToImmutableArray();
                StationProvider provider;
                if (graph.IsStadium(owner))
                {
                    var stadium = w.Structures.Single(s => s.SourceId == holder).Stadium!;
                    provider = CityGraph.StadiumProvider(stadium.Base, stadium.Entering);
                }
                else
                {
                    var anchor = graph.SpatialOwner(owner).Anchor;
                    var s = space.ToStorage(anchor);
                    provider = graph.Provider(owner, CityHeat.Value(graph.State.Heat, graph.State.Settings, s.H, s.V));
                }
                result.Add(new(owner, served, provider));
            }
            return result;
        }

        private StationGraph? Graph(StationPart part, List<StationListener> listeners)
        {
            if (part.BuildingRows.Count == 0 && part.PlatformRows.Count == 0 && part.Passages.Count == 0 && listeners.Count == 0) return null;
            var profile = this.profile.Stations ?? throw new ArgumentException("the profile binds no stations");
            var providers = listeners.Select(l => l.ProviderId).ToHashSet();
            var bySource = Identities.ToDictionary(p => p.Key, p => p.Value);
            var memberships = new List<StationListenerMembership>();
            foreach (var s in w.Stations)
            {
                if (!part.Buildings.TryGetValue(s.SourceId, out var station)) continue;
                var ids = s.ListenerIds.Select(l => w.Listeners.FirstOrDefault(x => x.SourceId == l)?.HolderId)
                    .Where(h => h is not null && bySource.ContainsKey(h.Value)).Select(h => bySource[h!.Value])
                    .Where(providers.Contains).Distinct()
                    // A bound listener lists its station locally (the port's reverse check).
                    .Where(p => listeners.Single(l => l.ProviderId == p).Stations.Contains(station)).ToImmutableArray();
                if (s.SpecialListenerIds is { } special)
                    ids = [.. ids, .. special.Select(l => w.Listeners.FirstOrDefault(x => x.SourceId == l)?.HolderId).Where(h => h is not null && bySource.ContainsKey(h.Value))
                        .Select(h => bySource[h!.Value]).Where(p => providers.Contains(p) && !ids.Contains(p) && listeners.Single(l => l.ProviderId == p).Stations.Contains(station))];
                if (!ids.IsEmpty) memberships.Add(new(station, ids));
            }
            return new(profile, part.BuildingRows, part.PlatformRows, part.Passages, part.NextStationName, part.NextPlatformName, listeners, memberships);
        }
    }
}
