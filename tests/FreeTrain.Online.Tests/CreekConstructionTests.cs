using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class CreekConstructionTests
{
    static readonly Location P = new(14,12,2);
    static readonly CityGroundDefinition Creek = RailwayProfiles.Bundled.City!.Ground.Single(d=>d.Handler=="creek");
    static readonly CityGroundDefinition[] Vinyl = RailwayProfiles.Bundled.City!.Ground.Where(d=>d.Handler=="vinyl").ToArray();

    static CityCandidate Capture(MixedSessionState s) => new(s.Construction,s.Clock.Capture(),s.Random.Capture());
    static LandTradePlan Plan(MixedSessionState s, Location start, Location end) => CreekConstruction.Preview(Capture(s),start,end,Creek.Reference);
    static MixedSessionState Apply(MixedSessionState s, LandTradePlan plan)
    {
        var after=LandTrading.Commit(s,plan);
        MixedWire.ValidateTransition(s,after);
        return after;
    }
    static MixedSessionState Reopen(MixedSessionState s)
    {
        var saved=SaveCodec.Write(s);
        var reopened=SaveCodec.ReadWorld(saved,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(saved,SaveCodec.Write(reopened));
        return reopened;
    }
    static MixedSessionState WithStation()
    {
        var s=LandTradingTests.Empty();
        return StationBuildingConstruction.Commit(s,StationBuildingConstruction.Preview(s.World,new(12,12,2),StationStateTests.Definition.Reference));
    }

    [Fact]
    public void Owned_wrapper_normalizes_both_axes_and_preserves_rng_ground_water_and_exact_reopen()
    {
        var s=LandTradingTests.Empty(4);
        var end=new Location(16,14,2);
        var forward=Plan(s,P,end);
        var crossed=Plan(s,new(16,12,2),new(14,14,2));
        var reversed=Plan(s,end,P);
        Assert.Equal(3_600_000,forward.Amount);
        Assert.Equal(forward.Cells.ToArray(),crossed.Cells.ToArray());
        Assert.Equal(forward.Cells.ToArray(),reversed.Cells.ToArray());
        // Seed 3842 gives diagonal draws 1, 0, 0 on the source Random.
        Assert.Equal(new[]{(14,12,2),(14,13,12),(15,13,5),(16,13,3),(16,14,8)},
            forward.Cells.Select(c=>(c.Position.X,c.Position.Y,c.CreekConnections!.Value)));
        var after=Reopen(Apply(s,reversed));
        Assert.True(s.World.Terrain.Cells.SequenceEqual(after.World.Terrain.Cells));
        Assert.Equal(4,after.World.Terrain.WaterLevel);
        Assert.Equal(JsonSerializer.Serialize(s.Random.Capture()),JsonSerializer.Serialize(after.Random.Capture()));
        Assert.All(after.World.Spatial.Entities,e=>{Assert.True(e.Owned);Assert.True(e.SilentlyReclaimable);Assert.Equal(0,e.Value);});
        Assert.Empty(after.World.City!.State.Producers);
        var receipt=Assert.Single(after.Construction.Accounts.Transactions);
        Assert.Equal((AccountGenre.Subsidiaries,3_600_000L),(receipt.Genre,receipt.Expenditure));
    }

    [Fact]
    public void Junction_replaces_only_route_cells_and_removal_keeps_source_neighbor_bits()
    {
        var s=LandTradingTests.Empty();
        var west=P with {X=13};var east=P with {X=15};var north=P with {Y=11};var south=P with {Y=13};
        s=Apply(s,Plan(s,west,east));
        var old=s.World.Spatial.At(P).Entity!.Id;
        var westEntity=s.World.Spatial.At(west).Entity!;
        var cross=Plan(s,north,south);
        Assert.Equal(new int?[]{2,15,8},cross.Cells.Select(c=>c.CreekConnections));
        Assert.Equal(old,Assert.Single(cross.Reclaimed).Owner.Id);
        s=Reopen(Apply(s,cross));
        Assert.NotEqual(old,s.World.Spatial.At(P).Entity!.Id);
        var retained=s.World.Spatial.At(west).Entity!;
        Assert.Equal((westEntity.Id,westEntity.Revision,westEntity.Definition,westEntity.Owned),
            (retained.Id,retained.Revision,retained.Definition,retained.Owned));
        var reopened=Reopen(s);
        var without=StaticGroundConstruction.Preview(Capture(s),P,P,"removeCover",null);
        Assert.Equal(0,without.Amount);
        s=Apply(s,without);
        Assert.Equal(SaveCodec.Write(s),SaveCodec.Write(Apply(reopened,StaticGroundConstruction.Preview(Capture(reopened),P,P,"removeCover",null))));
        Assert.Null(s.World.Terrain.OccupantAt(P));
        Assert.Equal(new[]{4,1,2,8},new[]{west,east,north,south}.Select(p=>s.World.Terrain.OccupantAt(p)!.CreekConnections));
        var (removed,kind,reason)=ObjectRemoval.Mixed(s.World,south);
        Assert.Null(reason);Assert.Equal("creek",kind);Assert.Null(removed!.Terrain.OccupantAt(south));
    }

    [Fact]
    public void Blocks_station_skips_uneven_ground_and_still_books_the_full_rectangle()
    {
        var s=WithStation();var start=new Location(11,12,2);var end=new Location(13,12,2);
        var plan=Plan(s,start,end);
        Assert.Equal(new[]{"placeable","protected","placeable"},plan.Cells.Select(c=>c.Status));
        Assert.Equal(new int?[]{4,null,1},plan.Cells.Select(c=>c.CreekConnections));
        Assert.Equal(1_200_000,plan.Amount);
        var allBlocked=Plan(s,new(12,12,2),new(12,12,2));
        Assert.Equal(400_000,allBlocked.Amount);
        var noPlacement=Apply(s,allBlocked);
        Assert.Same(s.World.Terrain,noPlacement.World.Terrain);
        Assert.Equal(s.World.Spatial.NextEntityId,noPlacement.World.Spatial.NextEntityId);
        Assert.Equal(400_000,noPlacement.Construction.Accounts.Transactions.Last().Expenditure);
        Assert.Throws<ArgumentException>(()=>Plan(s,P,new(16,12,3)));
        Assert.Throws<ArgumentException>(()=>Plan(s,P,new(-100,12,2)));
        Assert.Throws<ArgumentException>(()=>AuthoringTerrain.CreekRoute(P,P with {X=P.X+64}));
        var t=s.World.Terrain;var hv=t.Space.ToStorage(P with {X=15});
        var uneven=new TerrainWorld(t.Profile,t.Name,new(40,32,16),0,t.Cells.SetItem(hv.V*40+hv.H,new(3,TerrainSurface.Cut)),t.Spatial.Capture(),t.Occupants);
        s=LandTradingTests.With(s,s.World.City!.State,uneven);
        Assert.Equal(new[]{"placeable","uneven","placeable"},Plan(s,P,P with {X=16}).Cells.Select(c=>c.Status));
    }

    [Fact]
    public void Both_greenhouses_keep_source_caps_and_listeners_through_creek_reuse_and_paid_bulldozing()
    {
        foreach(var (definition,axis) in Vinyl.Select((d,i)=>(d,i)))
        {
            var s=WithStation();
            var end = axis==0 ? P with {X=16} : P with {Y=14};
            var greenhouse=StaticGroundConstruction.Preview(Capture(s),end,P,"cover",definition.Reference);
            Assert.Equal(1_200_000,greenhouse.Amount);
            Assert.Equal(2,Assert.Single(StaticGroundConstruction.Preview(Capture(s),P,P,"cover",definition.Reference)
                .Candidate.Construction.World.City!.State.Ground).Variant);
            s=Reopen(Apply(s,greenhouse));
            Assert.Equal(axis==0?new[]{2,1,0}:new[]{0,1,2},s.World.City!.State.Ground.Select(g=>g.Variant));
            Assert.Equal(3,s.World.Stations!.ListenerMemberships[0].Providers.Length);
            s=Apply(s,Plan(s,P,P));
            Assert.Equal(0,s.World.Terrain.OccupantAt(P)!.CreekConnections);
            Assert.Equal(2,s.World.Stations!.ListenerMemberships[0].Providers.Length);
            var demolition=StaticGroundConstruction.Preview(Capture(s),end,P,"bulldoze",null);
            Assert.Equal(15_000_000,demolition.Amount);
            Assert.All(demolition.Cells,c=>Assert.Equal(5_000_000,c.Value));
            s=Reopen(Apply(s,demolition));
            Assert.Empty(s.World.City!.State.Ground);
            Assert.Empty(s.World.Stations!.ListenerMemberships[0].Providers);
            Assert.Empty(s.World.Terrain.Occupants);
            Assert.Equal(new long[]{5_000_000,5_000_000,5_000_000},s.Construction.Accounts.Transactions.TakeLast(3).Select(t=>t.Expenditure));
        }
    }

    [Fact]
    public async Task Unowned_authoring_reclaims_owned_greenhouse_and_keeps_the_local_seed_branch()
    {
        var s=WithStation();
        s=Apply(s,StaticGroundConstruction.Preview(Capture(s),P,P,"cover",Vinyl[0].Reference));
        using var host=new SessionHost(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
        async Task<WireMessage> Send(CommandPayload payload)
        {
            var task=host.Enqueue(new("owner"),new(Guid.NewGuid().ToString(),host.WorldEpoch,payload));
            host.Pump(0);return await task;
        }
        var snapshot=host.Snapshot();
        Assert.IsType<AcceptedMessage>(await Send(new SetAuthoringModeCommand(snapshot.Mixed!.GeometryRevision,true)));
        snapshot=host.Snapshot();
        var q=new CornerTerrainQuery(snapshot.WorldEpoch,snapshot.Mixed!.GeometryRevision,new(16,12,2),"placeCreek",Rectangle:new(new(14,12,2)));
        var review=host.PreviewCorner(q);
        Assert.Equal(new[]{1,5,4},review.Decorations!.Select(c=>c.CreekConnections));
        Assert.IsType<AcceptedMessage>(await Send(new EditCornerCommand(q)));
        var save=host.CaptureSave();host.Pump(0);
        var result=Reopen(SaveCodec.ReadWorld(await save,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!);
        Assert.Empty(result.World.City!.State.Ground);
        Assert.Empty(result.World.Stations!.ListenerMemberships[0].Providers);
        Assert.All(result.World.Terrain.Spatial.Entities,e=>Assert.False(e.Owned));
        Assert.Equal(JsonSerializer.Serialize(s.Construction.Accounts),JsonSerializer.Serialize(result.Construction.Accounts));
    }
}
