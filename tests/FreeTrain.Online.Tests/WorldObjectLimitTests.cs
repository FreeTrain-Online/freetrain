using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using static FreeTrain.Online.Tests.CityDevelopmentBuildTests;

namespace FreeTrain.Online.Tests;

// A save holds at most 65,536 objects. City development stops well before that,
// and no world with more may be saved, since it could not be opened again.
public class WorldObjectLimitTests
{
    const int Limit = ProtocolIdentity.MaximumWorldObjects, Width = 256, Rows = 288;
    static readonly CityGroundDefinition Field = Profile.Ground.First(g => g.Handler == "land-0d");
    static readonly WorldSpace Space = new(Width, Rows, 16);
    // The top rows are the player's land; the station and its new buildings are below them.
    static Location At(int h, int v) => Space.ToLocation(new(h, v, 2));
    static readonly Location Station = At(60, 277), Site = At(70, 277);

    static MixedSessionState World(int objects)
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Objects", new(Width, Rows, 16), 0);
        var terrain = new TerrainWorld(Rail.Terrain, request.Name, new(Width, Rows, 16), 0,
            Enumerable.Repeat(new TerrainCell(2), Width * Rows), new(1, []), []);
        var city = CityGraph.Empty(Profile, terrain.Space);
        city = new(Profile, city.State with { Heat = city.State.Heat with { Q = [..city.State.Heat.Q.Select(_ => 11f)] } });
        var s = new MixedSessionState(new(new MixedWorld(Rail, terrain, new(1, []), [], [], city: city)), TerrainProvenance.From(request),
            clock: new(1979, 0, []), random: new RandomStreams(7).Capture());
        var plan = StationBuildingConstruction.Preview(s.World, Station, Rail.Stations!.Definitions.First(d => d.SizeX == 1 && d.SizeY == 1 && d.Height == 1).Reference);
        Assert.True(plan.Legal, plan.Reason);
        return Fill(StationBuildingConstruction.Commit(s, plan), objects);
    }
    static MixedSessionState Fill(MixedSessionState s, int objects)
    {
        var w = s.World; var first = w.Spatial.NextEntityId; var count = objects - w.ObjectCount;
        var land = Enumerable.Range(0, count).Select(i => new CityProperty(first + i, 0, At(i % Width, i / Width))).ToArray();
        var city = new CityGraph(Profile, w.City!.State with { Properties = [..w.City.State.Properties, ..land] });
        var spatial = new SpatialState(first + count, [..w.Spatial.Entities, ..land.Select(p => city.SpatialOwner(p.Id))]);
        s = Reopen(s, new MixedWorld(w.Profile, w.Terrain, spatial, w.Voxels, w.Slopes, w.Revision, w.SpeedLimits, w.Fleet, w.Stations, city, w.Economy));
        Assert.Equal(objects, s.World.ObjectCount);
        return s;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void City_development_stops_when_the_world_is_nearly_full(bool ownRules)
    {
        var settings = new CityDevelopmentSettings { BalancedGrowth = ownRules, CityRoads = ownRules };
        MixedSessionState Ready(int objects)
        {
            var s = World(objects);
            return Arm(s, 1980, settings, Fitting(Id(s), Selected(Fixed(1, 1), Site)));
        }
        var room = Ready(CityDevelopmentSearch.MaximumObjects - 1); room.AdvanceOneMinute();
        Assert.Single(room.World.City!.State.Structures);

        var full = Ready(CityDevelopmentSearch.MaximumObjects); var plan = PlanOf(full, Id(full));
        var draws = System.Text.Json.JsonSerializer.Serialize(full.Random.Capture().Streams.Single(r => r.Id == CityDevelopment.RandomStream));
        full.AdvanceOneMinute();
        Assert.Empty(full.World.City!.State.Structures);
        Assert.Equal(CityDevelopmentSearch.MaximumObjects, full.World.ObjectCount);
        // The search waits unchanged, and the timer runs on.
        Assert.Equal(plan.Phase, PlanOf(full, plan.StationId).Phase); Assert.Equal(plan.Budget, PlanOf(full, plan.StationId).Budget);
        Assert.Equal(draws, System.Text.Json.JsonSerializer.Serialize(full.Random.Capture().Streams.Single(r => r.Id == CityDevelopment.RandomStream)));
        Assert.Equal(2040, full.World.City.State.DevelopmentCallback!.DueMinute);
    }

    [Fact]
    public async Task A_full_world_reopens_and_refuses_one_object_more()
    {
        var s = World(Limit);
        Assert.Equal(Limit, MixedWire.RailwayEntities(s.World).Length);
        Exact(s);

        var over = World(Limit + 1);
        var refused = Assert.Throws<InvalidDataException>(() => SaveCodec.Write(over));
        Assert.Equal("saveTooLarge", refused.Message);
        // An import that ends here says so, rather than calling the file invalid.
        Assert.Equal(("worldObjectLimit", null), ImportJobWorker.Failure(new LegacyConversionException("admission: " + refused.Message, refused)));
        Assert.Equal("invalidSave", ImportJobWorker.Failure(new LegacyConversionException("admission: saveTooLarge", new InvalidDataException("saveTooLarge"))).Code);

        // The player may fill the last place, then gets a reason and loses nothing.
        using var h = new SessionHost(World(Limit - 1), "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var last = h.PreviewLand(Query(h, Site)); Assert.True(last.Legal);
        Assert.IsType<AcceptedMessage>(await Send(h, last, "a"));
        var cash = h.Snapshot().Cash;
        var next = h.PreviewLand(Query(h, Site with { X = Site.X + 1 }));
        Assert.False(next.Legal); Assert.Equal("worldObjectLimit", next.Reason);
        Assert.Equal("worldObjectLimit", Assert.IsType<RejectedMessage>(await Send(h, next with { Amount = last.Amount }, "b")).Code);
        Assert.Equal(cash, h.Snapshot().Cash);
        var saving = h.CaptureSave(); h.Pump(0); Assert.Equal(Limit, Open(await saving).World.ObjectCount);
        // Removing something makes room again.
        var removal = h.PreviewLand(Query(h, Site) with { Action = "removeCover", Definition = null }); Assert.True(removal.Legal);
        Assert.IsType<AcceptedMessage>(await Send(h, removal, "c"));
        Assert.True(h.PreviewLand(Query(h, Site with { X = Site.X + 1 })).Legal);
    }
    static LandQuery Query(SessionHost h, Location at)
    {
        var s = h.Snapshot(); var p = new PositionRead(at.X, at.Y, at.Z);
        return new(s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick, s.ContentVersion, "cover", p, p,
            new(Field.Reference.PackId, Field.Reference.ContributionId, Field.Reference.RecipeId));
    }
    static async Task<WireMessage> Send(SessionHost h, LandPreviewRead p, string id)
    {
        var task = h.Enqueue(new("owner"), new(id, h.WorldEpoch, new TradeLandCommand(p.Query, p.Amount)));
        h.Pump(0); return await task;
    }
}
