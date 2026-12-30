using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

public static class CityWire
{
    public const int Format = 1;
    private static PositionRead P(Location p) => new(p.X,p.Y,p.Z);
    private static Location P(PositionRead p) => new(p.X,p.Y,p.Z);
    private static DefinitionRead D(DefinitionReference d) => new(d.PackId,d.ContributionId,d.RecipeId);
    private static DefinitionReference D(DefinitionRead d) => new(d.PackId,d.ContributionId,d.RecipeId);
    private static MixedActionRead? T(ScheduledAction? t) => t == null ? null : new(t.Registration,t.Order,t.DueMinute,t.HandlerId,t.Interval);
    private static ScheduledAction? T(MixedActionRead? t) => t == null ? null : new(t.Registration,t.Order,t.DueMinute,t.HandlerId,t.Interval);
    private static ConstructionCellRead C(ConstructionCell c) => new(c.State,c.Ground,c.NeedsDoor);
    private static ConstructionCell C(ConstructionCellRead c) => new(c.State,c.Ground,c.NeedsDoor);
    private static string Tag<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
    private static T Value<T>(string value) where T : struct, Enum => Enum.GetValues<T>().Single(v=>Tag(v)==value);
    private static CityPropertyRead M(CityProperty v) => new(v.Id, v.Revision, P(v.Location));
    private static CityProperty M(CityPropertyRead v) => new(v.Id, v.Revision, P(v.Location));
    private static CityFenceHostRead M(CityFenceHost v) => new(v.Id, v.Revision, P(v.Location));
    private static CityFenceHost M(CityFenceHostRead v) => new(v.Id, v.Revision, P(v.Location));
    private static CityGroundRead M(CityGround v) => new(v.Id, v.Revision, D(v.Definition), P(v.Location), v.Owned, v.Variant);
    private static CityGround M(CityGroundRead v) => new(v.Id, v.Revision, D(v.Definition), P(v.Location), v.Owned, v.Variant);
    private static CityHalfRead M(CityHalf v) => new(D(v.Definition), Tag(v.Side), v.Direction, v.Color);
    private static CityHalf M(CityHalfRead v) => new(D(v.Definition), Value<HalfSide>(v.Side), v.Direction, v.Color);
    private static CitySubsidiaryRead M(CitySubsidiary v) => new(v.MarketPrice, v.TotalLandValue, T(v.Callback));
    private static CitySubsidiary M(CitySubsidiaryRead v) => new(v.MarketPrice, v.TotalLandValue, T(v.Callback));
    private static CityConstructionVoxelRead M(CityConstructionVoxel v) => new(P(v.Offset), C(v.Cell), T(v.Callback));
    private static CityConstructionVoxel M(CityConstructionVoxelRead v) => new(P(v.Offset), C(v.Cell), T(v.Callback));
    private static CityStructureRead M(CityStructure v) => new(v.Id, v.Revision, D(v.Definition), P(v.Location), v.Height, v.Owned, v.Subsidiary == null ? null : M(v.Subsidiary), v.Halves.Select(M).ToArray(), v.Construction.Select(M).ToArray(), Tag(v.Caller));
    private static CityStructure M(CityStructureRead v) => new(v.Id, v.Revision, D(v.Definition), P(v.Location), v.Height, v.Owned, v.Subsidiary == null ? null : M(v.Subsidiary), v.Halves.Select(M).ToImmutableArray(), v.Construction.Select(M).ToImmutableArray(), Value<CityConstructionCaller>(v.Caller));
    private static CityProducerRead M(CityProducer v) => new(v.OwnerId, D(v.InitialDefinition), v.InitialHeight);
    private static CityProducer M(CityProducerRead v) => new(v.OwnerId, D(v.InitialDefinition), v.InitialHeight);
    private static CityFenceRead M(CityFence v) => new(v.HostOwnerId, P(v.Location), v.Side, D(v.Definition));
    private static CityFence M(CityFenceRead v) => new(v.HostOwnerId, P(v.Location), v.Side, D(v.Definition));
    private static CitySelectedPlanRead M(CitySelectedPlan v) => new(D(v.Definition), P(v.Site), v.SizeX, v.SizeY, v.Height, v.Value, v.FinalPrice);
    private static CitySelectedPlan M(CitySelectedPlanRead v) => new(D(v.Definition), P(v.Site), v.SizeX, v.SizeY, v.Height, v.Value, v.FinalPrice);
    private static CitySearchPlanRead M(CitySearchPlan v) => new(v.StationId, Tag(v.Phase), v.Strength, v.Budget, v.Work.ToArray(), v.Scanning == null ? null : P(v.Scanning.Value), v.Selected == null ? null : M(v.Selected));
    private static CitySearchPlan M(CitySearchPlanRead v) => new(v.StationId, Value<CitySearchPhase>(v.Phase), v.Strength, v.Budget, v.Work.ToImmutableArray(), v.Scanning == null ? null : P(v.Scanning), v.Selected == null ? null : M(v.Selected));
    private static CityLandCacheRead M(CityLandCache v) => new(P(v.Corner), v.SizeX, v.SizeY, v.LandValue, v.EntityValue);
    private static CityLandCache M(CityLandCacheRead v) => new(P(v.Corner), v.SizeX, v.SizeY, v.LandValue, v.EntityValue);
    // Weak keys retain no simulation history; immutable buffers are safe to share with wire readers.
    private static readonly ConditionalWeakTable<CityHeatState, CityHeatRead> heat = new();
    private static CityHeatRead M(CityHeatState v) => heat.GetValue(v, h => new(h.HorizontalSize, h.VerticalSize, h.Q, h.Back, h.Rho));
    private static CityHeatState M(CityHeatRead v) => new(v.HorizontalSize, v.VerticalSize, v.Q.ToImmutableArray(), v.Back.ToImmutableArray(), v.Rho.ToImmutableArray());
    // GrowthEnabled is written only when false; absent (older saves) reads as enabled.
    // CityRoads and BalancedGrowth are written only when true; absent (older saves) reads as off.
    private static CitySettingsRead M(CityDevelopmentSettings v) => new(v.StrengthDiffusion, v.PopulationPower, v.PopulationBase, v.PopulationScale, v.LandPriceScale, v.ReplacementFactor, v.MaximumPricePower, v.Alpha, v.Diffusion, v.UpdateFrequencyHours, v.LandValuePower, v.BareConductivity, v.GrowthEnabled ? null : false, v.CityRoads ? true : null, v.BalancedGrowth ? true : null);
    private static CityDevelopmentSettings M(CitySettingsRead v) => new(v.StrengthDiffusion, v.PopulationPower, v.PopulationBase, v.PopulationScale, v.LandPriceScale, v.ReplacementFactor, v.MaximumPricePower, v.Alpha, v.Diffusion, v.UpdateFrequencyHours, v.LandValuePower, v.BareConductivity, v.GrowthEnabled ?? true, v.CityRoads ?? false, v.BalancedGrowth ?? false);
    private static readonly SharedRows<CityProperty, CityPropertyRead> properties = new(M);
    private static readonly SharedRows<CityStructure, CityStructureRead> structures = new(M);
    private static readonly SharedRows<CityGround, CityGroundRead> ground = new(M);
    private static readonly SharedRows<CityProducer, CityProducerRead> producers = new(M);
    private static readonly SharedRows<CityFence, CityFenceRead> fences = new(M);
    private static readonly SharedRows<CitySearchPlan, CitySearchPlanRead> plans = new(M);
    private static readonly SharedRows<CityLandCache, CityLandCacheRead> landCache = new(M);
    private static readonly SharedRows<CityFenceHost, CityFenceHostRead> fenceHosts = new(M);
    public static CityRead? Read(CityGraph? graph) => Read(graph, share: false);
    internal static CityRead? Read(CityGraph? graph, bool share)
    {
        if (graph == null) return null;
        var s=graph.State;
        var data=new CityRead(Format,s.Properties.Select(v => properties.Read(v,share)).ToArray(), s.Structures.Select(v => structures.Read(v,share)).ToArray(),
            s.Ground.Select(v => ground.Read(v,share)).ToArray(), s.Producers.Select(v => producers.Read(v,share)).ToArray(), s.Fences.Select(v => fences.Read(v,share)).ToArray(),
            M(s.Heat), M(s.Settings), s.Plans.Select(v => plans.Read(v,share)).ToArray(), s.LandCache.Select(v => landCache.Read(v,share)).ToArray(),
            s.FenceHosts.Select(v => fenceHosts.Read(v,share)).ToArray(), T(s.HeatCallback), T(s.DevelopmentCallback));
        ValidateLimits(data);
        return data;
    }
    public static CityGraph? Restore(CityRead? data, CityProfile? profile)
    {
        if(data == null) return null;
        if(profile == null) throw new InvalidDataException("incompatibleSave");
        ValidateLimits(data);
        return new(profile,new(data.Properties.Select(M).ToImmutableArray(), data.Structures.Select(RestoreStructure).ToImmutableArray(),
            data.Ground.Select(M).ToImmutableArray(), data.Producers.Select(RestoreProducer).ToImmutableArray(),
            data.Fences.Select(M).ToImmutableArray(), M(data.Heat), M(data.Settings), data.Plans.Select(RestorePlan).ToImmutableArray(),
            data.LandCache.Select(M).ToImmutableArray(), data.FenceHosts.Select(M).ToImmutableArray(), T(data.HeatCallback), T(data.DevelopmentCallback)));

        DefinitionReference RestoreDefinition(DefinitionReference saved)
        {
            var bundled = profile.PropertyDefinition.PackId;
            if ((saved.PackId != bundled && saved.PackId != "exav-additional-v2-nonfree") || profile.HasStructure(saved))
                return saved;
            return StructureContributionAliases.InstalledChild(saved, [bundled], profile.HasStructure) ?? saved;
        }

        CityStructure RestoreStructure(CityStructureRead row)
        {
            var structure = M(row);
            return structure with { Definition = RestoreDefinition(structure.Definition) };
        }

        CityProducer RestoreProducer(CityProducerRead row)
        {
            var producer = M(row);
            return producer with { InitialDefinition = RestoreDefinition(producer.InitialDefinition) };
        }

        CitySearchPlan RestorePlan(CitySearchPlanRead row)
        {
            var plan = M(row);
            if (plan.Selected is not { } selected) return plan;
            var definition = RestoreDefinition(selected.Definition);
            // A pending development plan must agree with the installed building's
            // price, which a plugin update may have changed since the save.
            if (definition == selected.Definition) return plan with { Selected = Reprice(selected) };
            if (selected.Value < 0 || selected.Value != selected.FinalPrice)
                throw new ArgumentException("Invalid city structure plan price.");
            var price = profile.Structure(definition).Price(selected.Height);
            return plan with { Selected = selected with { Definition = definition, Value = price, FinalPrice = price } };
        }

        // Only a plan that is consistent at some other price is updated; the city
        // graph rejects everything else.
        CitySelectedPlan Reprice(CitySelectedPlan selected)
        {
            if (selected.Value < 0) return selected;
            if (profile.HasStructure(selected.Definition))
            {
                var d = profile.Structure(selected.Definition);
                if (selected.Value != selected.FinalPrice || selected.Height < d.MinimumHeight || selected.Height > d.MaximumHeight) return selected;
                var price = d.Price(selected.Height);
                return selected with { Value = price, FinalPrice = price };
            }
            // LandPlan: the value is four cells' price, the final price covers the field.
            if (profile.Ground.FirstOrDefault(g => g.Reference == selected.Definition) is not { } ground || selected.Value % 4 != 0 ||
                (Int128)(selected.Value / 4) * selected.SizeX * selected.SizeY != selected.FinalPrice) return selected;
            return selected with { Value = checked(ground.Price * 4), FinalPrice = checked(ground.Price * selected.SizeX * selected.SizeY) };
        }
    }
    /// <summary>Gives the spatial entities of the buildings <see cref="Restore"/> rebound their new definition and
    /// its value, and those whose value is the plugin's price the installed price. An entity that did not match its
    /// saved building is left for the world validation to reject.</summary>
    internal static SpatialEntityRead[] RebindEntities(SpatialEntityRead[] entities, CityRead? data, CityGraph? city)
    {
        if (data == null || city == null) return entities;
        // Other buildings are worth their saved market price, which follows at the next repricing.
        var priced = city.State.Structures.Where(s => s.Construction.IsEmpty && city.Profile.Structure(s.Definition).Kind is CityStructureKind.Variable or CityStructureKind.Stadium)
            .Select(s => s.Id).Concat(city.State.Ground.Select(g => g.Id)).ToHashSet();
        if (priced.Count > 0)
            entities = entities.Select(e => priced.Contains(e.Id) && city.SpatialOwner(e.Id) is var owner && e.Value >= 0 && e.Value != owner.Value &&
                e.Definition == D(owner.Definition) ? e with { Value = owner.Value } : e).ToArray();
        var rebound = data.Structures.Where(s => D(city.Structure(s.Id).Definition) != s.Definition).ToDictionary(s => s.Id, s => s.Definition);
        return rebound.Count == 0 ? entities : entities.Select(e => rebound.TryGetValue(e.Id, out var saved) && e.Definition == saved &&
            city.SpatialOwner(e.Id) is var owner ? e with { Definition = D(owner.Definition), Value = owner.Value } : e).ToArray();
    }
    /// <summary>The producers <see cref="Restore"/> rebound. Their station listeners take the installed building's population.</summary>
    internal static IReadOnlySet<long> ReboundProducers(CityRead? data, CityGraph? city)
    {
        if (data == null || city == null) return new HashSet<long>();
        var installed = city.State.Producers.ToDictionary(p => p.OwnerId, p => D(p.InitialDefinition));
        return data.Producers.Where(p => installed[p.OwnerId] != p.InitialDefinition).Select(p => p.OwnerId).ToHashSet();
    }
    public static IEnumerable<MixedActionRead> Timers(CityRead? c) => c == null ? [] :
        c.Structures.SelectMany(s=>s.Construction.Select(v=>v.Callback).Append(s.Subsidiary?.Callback))
            .Concat(new[]{c.HeatCallback,c.DevelopmentCallback}).OfType<MixedActionRead>();
    public static void ValidateLimits(CityRead c)
    {
        const int max=ProtocolIdentity.MaximumWorldObjects;
        if(c.Format!=Format || c.Properties.Length+(long)c.Structures.Length+c.Ground.Length+c.FenceHosts.Length>max ||
            c.Producers.Length>max || c.Fences.Length>4L*max || c.Plans.Length>max || c.LandCache.Length>CityDevelopment.MaximumCachedSurfaces ||
            c.Structures.Any(s=>s.Halves.Length>2 || s.Construction.Length>max) ||
            c.Structures.Sum(s=>(long)s.Construction.Length)>max || c.Plans.Any(p=>p.Work.Length!=4) ||
            c.Heat.HorizontalSize<1 || c.Heat.VerticalSize<1 || c.Heat.HorizontalSize>WorldCreationProfile.MaxSide || c.Heat.VerticalSize>WorldCreationProfile.MaxSide ||
            c.Heat.Q.Length!=(long)(c.Heat.HorizontalSize+2)*(c.Heat.VerticalSize+2) ||
            c.Heat.Back.Length!=c.Heat.Q.Length || c.Heat.Rho.Length!=c.Heat.Q.Length)
            throw new ArgumentException("City wire limit/format.");
    }
}
