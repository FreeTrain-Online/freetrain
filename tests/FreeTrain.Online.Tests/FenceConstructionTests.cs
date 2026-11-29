using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class FenceConstructionTests
{
    private static readonly Location Start = new(14, 12, 2);
    private static readonly CityProfile Profile = RailwayProfiles.Bundled.City!;
    private static readonly CityGroundDefinition[] Definitions = Profile.Ground.Where(d => d.Handler == "fence").ToArray();
    private static readonly DefinitionReference Remover = Definitions.Single(d => d.Reference.ContributionId == "{1CEA6341-70DA-4C06-C477-D67403CBD03E}").Reference;
    private static readonly DefinitionReference Worksite = Style("0");
    private static readonly DefinitionReference Hedge = Style("4");
    private static DefinitionReference Style(string suffix) =>
        Definitions.Single(d => d.Reference.ContributionId == "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-" + suffix).Reference;

    private static CityCandidate Capture(MixedSessionState state) =>
        new(state.Construction, state.Clock.Capture(), state.Random.Capture());
    private static LandTradePlan Plan(MixedSessionState state, Location anchor, Location end,
        int? side = null, DefinitionReference? style = null) =>
        FenceConstruction.Preview(Capture(state), anchor, end, style ?? Worksite, side);
    private static MixedSessionState Apply(MixedSessionState state, LandTradePlan plan)
    {
        var result = LandTrading.Commit(state, plan);
        MixedWire.ValidateTransition(state, result);
        return result;
    }
    private static MixedSessionState Reopen(MixedSessionState state)
    {
        var bytes = SaveCodec.Write(state);
        var reopened = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes, SaveCodec.Write(reopened));
        return reopened;
    }

    [Fact]
    public void Reversed_rectangle_allocates_in_source_first_touch_order_and_books_the_interior_once()
    {
        var state = LandTradingTests.Empty(water: 3);
        var original = SaveCodec.Write(state);
        var plan = Plan(state, new(16, 14, 2), Start);
        var expected = new (int X, int Y, int[] Sides)[] {
            (14,12,[0,3]), (14,14,[2,3]), (15,12,[0]), (15,14,[2]),
            (16,12,[0,1]), (16,14,[2,1]), (14,13,[3]), (16,13,[1])
        };
        Assert.Equal(9, plan.Amount);
        for (var i = 0; i < expected.Length; i++)
        {
            var row = expected[i];
            Assert.Equal(new(row.X,row.Y,2), plan.Cells[i].Position);
            Assert.Equal(row.Sides, plan.Cells[i].FenceEdges.Select(e => e.Side));
        }
        Assert.Equal(original, SaveCodec.Write(state));
        var after = Reopen(Apply(state, plan));
        Assert.Equal(12, after.World.City!.State.Fences.Length);
        Assert.Equal(expected.Select(e => (e.X,e.Y)), after.World.City.State.FenceHosts.Select(e => (e.Location.X,e.Location.Y)));
        Assert.All(after.World.Spatial.Entities, e =>
        {
            Assert.True(e.Owned);
            Assert.True(e.SilentlyReclaimable);
            Assert.True(e.Footprint.Members.Single().Transparent);
            Assert.Equal(0, e.Value);
        });
        Assert.Equal(3, after.World.Terrain.WaterLevel);
        var charge = Assert.Single(after.Construction.Accounts.Transactions);
        Assert.Equal((AccountGenre.Subsidiaries, 9L), (charge.Genre, charge.Expenditure));
        Assert.Equal(JsonSerializer.Serialize(state.Random.Capture()), JsonSerializer.Serialize(after.Random.Capture()));
        Assert.Equal(state.Clock.Time, after.Clock.Time);
    }

    [Fact]
    public void All_registered_styles_replace_the_same_slot_and_opposite_voxel_sides_are_independent()
    {
        Assert.Equal(17, Definitions.Length);
        var state = LandTradingTests.Empty();
        var across = Start with { Y = 11 };
        // An X/Y tie aligns to X in the source, and north and south slots
        // belonging to neighboring voxels may occupy the same geometric edge.
        var plan = Plan(state, Start, new(16, 14, 2), 0);
        Assert.Equal([Start, new(15,12,2), new(16,12,2)], plan.Cells.Select(c => c.Position));
        Assert.Equal(0, plan.Amount);
        state = Apply(state, plan);
        state = Apply(state, Plan(state, across, across, 2, Hedge));
        var before = state.World.Spatial.At(Start).Entity!;
        foreach (var style in Definitions.Where(d => d.Reference != Remover))
        {
            var quote = Plan(state, Start, Start, 0, style.Reference);
            Assert.NotNull(Assert.Single(Assert.Single(quote.Cells).FenceEdges).Previous);
            state = Apply(state, quote);
            Assert.Equal(style.Reference, state.World.City!.State.Fences.Single(f => f.Location == Start).Definition);
            Assert.Equal(before.Id, state.World.Spatial.At(Start).Entity!.Id);
        }
        state = Reopen(Apply(state, Plan(state, Start, Start, 0, Remover)));
        Assert.Null(state.World.City!.State.Fences.SingleOrDefault(f => f.Location == Start));
        Assert.Equal(Hedge, state.World.City.State.Fences.Single(f => f.Location == across).Definition);
        // FenceRemover clears the slot. The original zero-value DummyVoxel stays
        // available for silent reclamation by the next construction.
        Assert.Equal(before.Id, state.World.Spatial.At(Start).Entity!.Id);
        Assert.Empty(state.Construction.Accounts.Transactions);
        Assert.Equal(1, Plan(state, Start, Start, style: Remover).Amount);
        Assert.Throws<ArgumentException>(() => Plan(state, Start, new(16, 14, 2), 1));
        Assert.Throws<ArgumentException>(() => Plan(state, Start, Start with { Z = 3 }, 0));
    }

    [Fact]
    public void Rail_reclaims_dummy_then_retains_decorations_until_traffic_is_removed()
    {
        var state = LandTradingTests.Empty();
        var end = Start with { X = 16 };
        state = Apply(state, Plan(state, Start, end, 2));
        var before = state.World.Spatial.At(Start).Entity!;
        var track = NormalRailwayConstruction.PreviewBuild(state.World, Start, end);
        Assert.True(track.Legal, track.Reason);
        Assert.Equal(3, track.Reclaimed.Length);
        var built = NormalRailwayConstruction.Apply(state.Construction, track, state.Clock.Time);
        state = state.Successor(state.Revision, built, state.ConstructionMode);
        Assert.Empty(state.World.City!.State.Fences);
        Assert.Empty(state.World.City.State.FenceHosts);
        var rail = state.World.At(Start)!;
        Assert.NotEqual(before.Id, rail.OwnerId);
        state = Reopen(Apply(state, Plan(state, Start, end, 0)));
        Assert.Equal(rail, state.World.At(Start));
        Assert.Equal(1, state.World.Spatial.At(Start).Entity!.Revision);
        var removal = NormalRailwayConstruction.PreviewRemoval(state.World, Start, end);
        Assert.True(removal.Legal, removal.Reason);
        var removed = NormalRailwayConstruction.Apply(state.Construction, removal, state.Clock.Time);
        Assert.Empty(removed.World.City!.State.Fences);
        Assert.Empty(removed.World.City.State.FenceHosts);
    }

    [Fact]
    public void Terrain_road_station_and_half_voxel_keep_the_same_host_and_payload()
    {
        var state = LandTradingTests.Empty();
        var terrain = CornerTerrain.Apply(state.World.Terrain, CornerTerrain.Preview(state.World.Terrain, Start, "raise"));
        var terrainPlacement = MixedTerrain.Replace(state.Construction, terrain, state.Clock.Time);
        state = state.Successor(state.Revision, terrainPlacement, state.ConstructionMode);
        var mountain = state.World.Terrain.OccupantAt(Start)!;
        var stationAt = Start with { X = 16 };
        state = StationBuildingConstruction.Commit(state,StationBuildingConstruction.Preview(state.World,stationAt,StationStateTests.Definition.Reference));
        var halfAt = Start with { X = 22 };
        var half = Profile.Structures.First(d => d.Kind == CityStructureKind.Half);
        var variant = half.HalfVariants[0];
        state = FixedCityConstruction.Commit(state, HalfCityConstruction.Preview(Capture(state),halfAt,new(half.Reference,(HalfSide)variant.Side,variant.Direction,variant.Color)));
        var roadAt = Start with { X = 24 };
        var world = state.World;
        var road = new RoadComponent(Profile.Roads[0].Reference, 1);
        var id = world.Spatial.NextEntityId;
        var roadOwner = new SpatialEntity(id, 0, world.Profile.TrafficOwner, roadAt,
            new([new(new(0,0,0),true)]), true, false, 0);
        var withRoad = world.Replace(world.Revision, world.Terrain, new(id+1,world.Spatial.Entities.Add(roadOwner)),
            [new(roadAt,id,RailwayVoxelKind.Traffic,new(Road:road))], []);
        state = state.Successor(state.Revision, new(withRoad,state.Construction.Accounts), state.ConstructionMode);
        var hosts = new[] { Start, stationAt, halfAt, roadAt }.Select(p => state.World.Spatial.At(p).Entity!).ToArray();
        state = Reopen(Apply(state, Plan(state, Start, roadAt, 0, Hedge)));
        foreach (var host in hosts)
        {
            var revised = state.World.Spatial.At(host.Anchor).Entity!;
            Assert.Equal(host.Id,revised.Id);
            Assert.Equal(host.Revision+1,revised.Revision);
            Assert.Equal(host.Definition,revised.Definition);
        }
        Assert.Equal(mountain,state.World.Terrain.OccupantAt(Start));
        Assert.Equal(road,state.World.At(roadAt)!.Traffic!.Road);
        var ownerId = state.World.Spatial.At(halfAt).Entity!.Id;
        var building = state.World.City!.Structure(ownerId);
        state = FixedCityConstruction.Commit(state, HalfCityConstruction.PreviewRemoval(Capture(state),halfAt,ownerId,building.Revision));
        Assert.DoesNotContain(state.World.City!.State.Fences, f => f.Location == halfAt);
        Assert.Contains(state.World.City.State.Fences, f => f.Location == roadAt);
    }

    [Fact]
    public async Task Quote_survives_clock_and_other_sides_but_rejects_changed_edges_and_observers()
    {
        using var host = new SessionHost(LandTradingTests.Empty(), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var observer = new ParticipantContext("viewer",ParticipantRole.Observer);
        host.RegisterParticipant(observer);
        async Task<WireMessage> Send(CommandPayload payload, ParticipantContext? sender = null)
        {
            var command = host.Enqueue(sender ?? new("owner"),new(Guid.NewGuid().ToString(),host.WorldEpoch,payload));
            host.Pump(0);
            return await command;
        }
        LandPreviewRead Quote(DefinitionReference definition,int? side)
        {
            var now = host.Snapshot();
            return host.PreviewLand(new(now.WorldEpoch,now.Mixed!.GeometryRevision,now.Tick,now.ContentVersion,"fence",
                new(Start.X,Start.Y,Start.Z),new(Start.X,Start.Y,Start.Z),
                new(definition.PackId,definition.ContributionId,definition.RecipeId),side));
        }
        TradeLandCommand Confirm(LandPreviewRead quote) => new(quote.Query,quote.Amount);
        var rectangle = Quote(Worksite,null);
        Assert.Equal(1,rectangle.Amount);
        Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Send(Confirm(rectangle),observer)).Code);
        Assert.IsType<AcceptedMessage>(await Send(new StepCommand()));
        Assert.IsType<AcceptedMessage>(await Send(Confirm(rectangle)));
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(Confirm(rectangle))).Code);
        var removal = Quote(Remover,0);
        Assert.IsType<AcceptedMessage>(await Send(Confirm(Quote(Hedge,2))));
        Assert.IsType<AcceptedMessage>(await Send(Confirm(removal)));
        var replacement = Quote(Hedge,1);
        Assert.IsType<AcceptedMessage>(await Send(Confirm(Quote(Remover,1))));
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Send(Confirm(replacement))).Code);
        var saved = host.CaptureSave();host.Pump(0);
        var result = SaveCodec.ReadWorld(await saved,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(1,Assert.Single(result.Construction.Accounts.Transactions).Expenditure);
        Assert.Equal([2,3],result.World.City!.State.Fences.Select(f=>f.Side).Order());
    }
}
