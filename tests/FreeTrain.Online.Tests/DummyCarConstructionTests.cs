using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// STRETCH-ROAD-CARS: ExAV DummyCars with the owner-approved adaptations of 16 December 2026.
public class DummyCarConstructionTests
{
    private static readonly Location Start = new(14, 12, 2);
    private static RailwayProfile Profile => RailwayProfiles.Bundled;
    private static GameTime Now => new(1980);
    private static RailwayBinding[] Cars => Profile.Bindings.Where(b => b.Handler == RailwayHandler.DummyCar).ToArray();
    private static string Sedan => Cars[0].Reference.ContributionId;

    private static MixedConstructionState Road(MixedConstructionState s, Location from, Location to)
    {
        var plan = RoadConstruction.Preview(s, from, to, Profile.City!.Roads[0].Reference, false, Now);
        Assert.True(plan.Legal, plan.Reason);
        return RoadConstruction.Apply(s, plan);
    }

    private static MixedConstructionState Place(MixedConstructionState s, Location p, string? type = null, int color = 0)
    {
        var plan = DummyCarConstruction.Preview(s.World, p, type ?? Sedan, color);
        Assert.True(plan.Legal, plan.Reason);
        Assert.Empty(plan.Booking.Charges);
        return DummyCarConstruction.Apply(s, plan, Now);
    }

    private static MixedConstructionState Rail(MixedConstructionState s, Location from, Location to)
    {
        var quote = NormalRailwayConstruction.PreviewBuild(s.World, from, to);
        Assert.True(quote.Legal, quote.Reason);
        return NormalRailwayConstruction.Apply(s, quote, Now);
    }

    [Fact]
    public void The_bundled_profile_binds_every_original_car_with_its_colours_and_catalog_entry()
    {
        Assert.Equal(28, Cars.Length);
        Assert.All(Cars, b => Assert.Equal(8, b.Colors));
        var listed = Profile.City!.RoadExtensions.Single(e => e.SourceType == "DummyCar").Definitions;
        Assert.Equal(Cars.Select(b => b.Reference).ToHashSet(), listed.ToHashSet());
        Assert.Empty(Profile.City.RoadExtensions.Single(e => e.SourceType == "roadAccessory").Definitions);
        var colourless = Profile.Bindings.Select(b => b == Cars[0] ? b with { Colors = 0 } : b);
        Assert.Throws<ArgumentException>(() => new RailwayProfile(Profile.Terrain, colourless));
        var unbound = Profile.Bindings.Where(b => b != Cars[0]);
        Assert.Throws<ArgumentException>(() => new RailwayProfile(Profile.Terrain, unbound, Profile.FleetProfile, Profile.Stations, Profile.City));
    }

    [Theory]
    [InlineData(1, 0)] [InlineData(16, 0)] [InlineData(17, 0)] [InlineData(4, 1)] [InlineData(64, 1)] [InlineData(68, 1)]
    [InlineData(1 | 4 | 64, 0)] [InlineData(4 | 16 | 64, 1)] [InlineData(85, 0)] [InlineData(1 | 4, 0)] [InlineData(16 | 4, 1)]
    public void Axis_follows_the_source_north_bit_except_for_straight_roads_and_dead_ends(int edges, int axis) =>
        Assert.Equal(axis, DummyCarConstruction.Axis(edges));

    [Fact]
    public void Cars_stand_on_roads_for_free_and_replace_only_cars()
    {
        var empty = LandTradingTests.Empty().Construction;
        Assert.Equal("carTarget", DummyCarConstruction.Preview(empty.World, Start, Sedan, 0).Reason);
        var road = Road(empty, Start, Start with { X = 17 });
        var p = Start with { X = 15 };
        var placed = Place(road, p, color: 3);
        var car = placed.World.At(p)!.Traffic!.Accessory!;
        Assert.Equal((Sedan, 1, 3), (car.Definition.ContributionId, car.Direction, car.Color));
        Assert.Equal(road.Accounts, placed.Accounts);
        Assert.Equal(road.World.At(p)!.OwnerId, placed.World.At(p)!.OwnerId);

        var other = Cars[^1].Reference.ContributionId;
        var replace = DummyCarConstruction.Preview(placed.World, p, other, 7);
        Assert.True(replace.Legal, replace.Reason);
        Assert.Equal(car, Assert.Single(replace.ComponentLosses).Accessory);
        Assert.Equal((other, 7), DummyCarConstruction.Apply(placed, replace, Now).World.At(p)!.Traffic!.Accessory! is var a ? (a.Definition.ContributionId, a.Color) : default);

        Assert.Equal("invalidInput", DummyCarConstruction.Preview(placed.World, p, Sedan, 8).Reason);
        Assert.Equal("invalidInput", DummyCarConstruction.Preview(placed.World, p, Sedan, -1).Reason);
        Assert.Equal("invalidInput", DummyCarConstruction.Preview(placed.World, p, null, 0).Reason);
        Assert.Equal("unavailableRoadBinding", DummyCarConstruction.Preview(placed.World, p, PoleRailwayConstruction.Double1, 0).Reason);
        Assert.Equal("invalidInput", DummyCarConstruction.Preview(placed.World, p, Sedan, 0, true).Reason);
    }

    [Fact]
    public void Removal_takes_only_cars_and_a_crossing_or_pole_refuses_placement()
    {
        var empty = LandTradingTests.Empty().Construction;
        var p = Start with { X = 15 };
        var road = Road(empty, Start, Start with { X = 17 });
        Assert.Equal("carNotFound", DummyCarConstruction.Preview(road.World, p, null, null, true).Reason);
        var crossed = Rail(road, p.Move(Heading.North).Move(Heading.North), p.Move(Heading.South).Move(Heading.South));
        Assert.Equal(RailwayHandler.Crossing, Profile.Resolve(crossed.World.At(p)!.Traffic!.Accessory!.Definition).Handler);
        Assert.Equal("accessoryOccupied", DummyCarConstruction.Preview(crossed.World, p, Sedan, 0).Reason);
        Assert.Equal("carNotFound", DummyCarConstruction.Preview(crossed.World, p, null, null, true).Reason);
        var pole = PoleRailwayConstruction.Apply(crossed, PoleRailwayConstruction.Preview(crossed.World, p, PoleRailwayConstruction.Double1), Now);
        Assert.Equal("accessoryOccupied", DummyCarConstruction.Preview(pole.World, p, Sedan, 0).Reason);
        Assert.Equal("carNotFound", DummyCarConstruction.Preview(pole.World, p, null, null, true).Reason);

        var q = Start with { X = 16 };
        var placed = Place(road, q, color: 5);
        var removal = DummyCarConstruction.Preview(placed.World, q, null, null, true);
        Assert.True(removal.Legal, removal.Reason);
        Assert.Single(removal.ComponentLosses);
        Assert.Equal(road.World.At(q)!.Traffic, DummyCarConstruction.Apply(placed, removal, Now).World.At(q)!.Traffic);
    }

    [Fact]
    public void Removing_the_road_removes_its_car_as_an_accessory_loss()
    {
        var empty = LandTradingTests.Empty().Construction;
        var p = Start with { X = 15 };
        var end = Start with { X = 17 };
        var placed = Place(Road(empty, Start, end), p);
        var removal = RoadConstruction.Preview(placed, Start, end, null, true, Now);
        Assert.True(removal.Legal, removal.Reason);
        Assert.Contains(removal.Losses, l => l.Kind == "accessory" && l.Position == p);
        Assert.Null(RoadConstruction.Apply(placed, removal).World.At(p));
    }

    [Fact]
    public void Track_or_road_that_would_cross_under_a_car_is_refused_and_a_car_survives_a_save()
    {
        var p = Start with { X = 15 };
        var session = LandTradingTests.Empty();
        MixedSessionState Step(MixedSessionState s, Func<MixedConstructionState, MixedConstructionState> f) =>
            s.Successor(s.Revision, f(s.Construction), s.ConstructionMode);
        session = Step(session, c => Road(c, Start, Start with { X = 17 }));
        session = Step(session, c => Place(c, p, Cars[5].Reference.ContributionId, 6));
        // Owner decision 16 Dec 2026: ExAV kept the car and drew no crossing.
        var across = NormalRailwayConstruction.PreviewBuild(session.World, p.Move(Heading.North).Move(Heading.North), p.Move(Heading.South).Move(Heading.South));
        Assert.Equal("roadCarCrossing", across.Reason);
        // Track along the road makes no crossing, so it may share the car's voxel.
        var along = NormalRailwayConstruction.PreviewBuild(session.World, Start, Start with { X = 17 });
        Assert.True(along.Legal, along.Reason);
        session = Step(session, c => NormalRailwayConstruction.Apply(c, along, Now));
        Assert.Equal(RailwayHandler.DummyCar, Profile.Resolve(session.World.At(p)!.Traffic!.Accessory!.Definition).Handler);
        // A crossing road leg over that track is refused too.
        var road = RoadConstruction.Preview(session.Construction, p.Move(Heading.North), p.Move(Heading.South), Profile.City!.Roads[0].Reference, false, Now);
        Assert.Equal("roadCarCrossing", road.Reason);
        var crossed = session.Construction;

        var bytes = SaveCodec.Write(session);
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.Equal(1, text.Split("\"color\":").Length - 1);
        Assert.Contains("\"color\":6", text);
        var restored = SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(crossed.World.At(p)!.Traffic, restored.World.At(p)!.Traffic);
        Assert.Equal(bytes, SaveCodec.Write(restored));
        var tampered = text.Replace("\"color\":6", "\"color\":8");
        Assert.ThrowsAny<Exception>(() => SaveCodec.ReadWorld(System.Text.Encoding.UTF8.GetBytes(tampered), TerrainProfiles.Resolve, RailwayProfiles.Resolve));
    }
}
